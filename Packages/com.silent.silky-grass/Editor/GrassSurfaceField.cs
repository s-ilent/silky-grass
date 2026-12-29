using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Object=UnityEngine.Object;

namespace SilkyGrass.Editor
{
    // A single-valued landscape field. One texel describes a small surface plane,
    // not a blade. A camera-relative lattice reconstructs nested LOD roots in the shader.
    internal sealed class GrassSurfaceField
    {
        internal sealed class OverlappingSurfacesException:InvalidOperationException
        {internal OverlappingSurfacesException():base("Surface field encountered overlapping planting surfaces at different heights. Use automatic placement or the triangle benchmark backend."){} }
        internal sealed class FieldExtentException:InvalidOperationException
        {internal FieldExtentException(string message):base(message){} }
        internal sealed class EmptyFieldException:InvalidOperationException
        {internal EmptyFieldException():base("No occupied grass field samples. Check masks and filters, or use a finer field spacing."){} }
        internal const long MaxSamples=16L*1024*1024;
        // Production Auto prioritizes scene size and bake latency. The hard limit
        // still protects explicitly configured benchmark fields.
        internal const long AutoTargetSamples=2L*1024*1024;
        internal const long MaxSlots=4000000;
        internal const float DefaultResolution=.25f;
        internal static bool IsMaterial(Material m)=>m && m.shader && m.shader.name.StartsWith("Silky Grass/Opaque Surface Field",StringComparison.Ordinal);
        internal static float Resolution(GrassSettings s)=>s.fieldResolution==0?DefaultResolution:s.fieldResolution;
        internal static bool Requested(GrassSettings s,GrassSourceAnalysis a)=>s.placementStorage==GrassPlacementStorage.SurfaceField ||
            (s.placementStorage==GrassPlacementStorage.Auto && Unsupported(s)==null);
        internal static bool UsesSurfaceColor(GrassSettings s)=>s.inheritGroundColor || s.vertexColors==GrassVertexColorMode.AmbientOcclusionRGB ||
            s.vertexColors==GrassVertexColorMode.AmbientOcclusionAlpha || s.vertexColors==GrassVertexColorMode.AlbedoAndAmbientOcclusionAlpha;
        internal static string Unsupported(GrassSettings s)
        {
            if(s.backends!=GrassBackend.Camera)return "Surface fields require Rendering > Advanced > Rendering method: Camera (recommended).";
            if(s.aggregateLOD)return "Surface fields do not yet support distant canopy. Disable Rendering > Advanced > Enable canopy (experimental).";
            if(s.bakeWindExposure)return "Surface fields do not yet support baked wind shelter. Disable Wind > Shelter from obstacles.";
            if(!SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_UNorm,FormatUsage.Sample))return "Surface fields require RGBA16 UNorm texture sampling.";
            return null;
        }
        internal struct Window
        {
            public int x,z,width,height,lod;
            public bool direct;
            public long Slots=>(long)width*height;
        }
        // Production carriers are indexed ordinary meshes, not hardware instances.
        // Preserve the 16-bit comparison backends; larger meshes are used only by
        // procedural fields and triangle records on 32-bit index capable hardware.
        internal const int FieldRibbonVertexLimit=524288;
        internal const int FieldPlantVertexLimit=131072;
        internal const int TriangleVertexLimit=262144;
        internal static int ProductionVertexLimit(int requested)=>SystemInfo.supports32bitsIndexBuffer?requested:65535;
        internal static int CarrierDraws(long slots,int verticesPerRoot,int vertexLimit)
        {
            int capacity=vertexLimit/verticesPerRoot;
            if(capacity<1 || slots<1)throw new InvalidOperationException("Invalid procedural carrier range.");
            return checked((int)((slots+capacity-1)/capacity));
        }
        internal static int CarrierSlots(long slots,int verticesPerRoot,int vertexLimit)
        {
            int draws=CarrierDraws(slots,verticesPerRoot,vertexLimit);
            return checked((int)((slots+draws-1)/draws));
        }
        // Windows() emits either a single rectangle or the four disjoint strips
        // of a square ring in top/bottom/left/right order. Match that order in HLSL.
        internal static Vector2Int RingDimensions(Window[] ring)
        {
            if(ring.Length==1)return Vector2Int.zero;
            if(ring.Length!=4 || ring.Any(w=>w.direct))throw new InvalidOperationException("Unexpected surface field window layout.");
            int edge=ring[0].height,hole=ring[2].height,side=ring[0].width;
            if(edge<=0 || hole<=0 || side!=2*edge+hole ||
                ring[1].width!=side || ring[1].height!=edge || ring[2].width!=edge || ring[3].width!=edge || ring[3].height!=hole ||
                ring[1].x!=ring[0].x || ring[1].z!=ring[0].z+edge+hole ||
                ring[2].x!=ring[0].x || ring[2].z!=ring[0].z+edge ||
                ring[3].x!=ring[0].x+edge+hole || ring[3].z!=ring[2].z)
                throw new InvalidOperationException("Invalid surface field ring.");
            return new Vector2Int(edge,hole);
        }
        internal sealed class Plan
        {
            internal int width,height;
            internal float resolution,spacing,baseY,rangeY,gradient;
            internal Vector2 origin;
            internal Bounds bounds;
            internal bool likelyDense;
            internal Window[] windows;
            internal long Samples=>(long)width*height;
            internal long Slots=>windows.Sum(w=>w.Slots);
            internal long Bytes(GrassSettings s)=>Samples*(12+(UsesSurfaceColor(s)?4:0)+(ActiveCount(s)>1?4:0));
        }
        internal static int ActiveCount(GrassSettings s)=>(s.defaultSpeciesWeight>0?1:0)+(s.species??Array.Empty<GrassSpecies>()).Count(p=>p!=null && p.weight>0);
        internal static Plan MakePlan(GrassSettings s,GrassSourceAnalysis analysis)
        {
            string unsupported=Unsupported(s);if(unsupported!=null)throw new InvalidOperationException(unsupported);
            if(!analysis.hasBounds || !(analysis.area>0) || double.IsInfinity(analysis.area))throw new InvalidOperationException("No eligible planting surfaces.");
            float resolution=Resolution(s);
            if(!(resolution>=.125f && resolution<=2))throw new InvalidOperationException("Field resolution must be between 0.125 and 2 metres.");
            var b=analysis.bounds;var lo=b.min;var hi=b.max;
            // Fine edges for compact fields, without multiplying large-world storage.
            // Explicit benchmark resolutions remain fixed. A legacy Auto .25 is a default, not an override.
            if(s.placementStorage==GrassPlacementStorage.Auto && resolution==DefaultResolution)
            {
                const double fine=.125;
                double fw=Math.Max(1,Math.Ceiling(hi.x/fine)-Math.Floor(lo.x/fine));
                double fh=Math.Max(1,Math.Ceiling(hi.z/fine)-Math.Floor(lo.z/fine));
                if(fw*fh<=512*1024 && fw<=SystemInfo.maxTextureSize && fh<=SystemInfo.maxTextureSize)resolution=(float)fine;
            }
            // Align the field to world coordinates. Double precision for dimension checks.
            double x,z,w,h;
            while(true)
            {
                x=Math.Floor(lo.x/(double)resolution)*resolution;z=Math.Floor(lo.z/(double)resolution)*resolution;
                w=Math.Max(1,Math.Ceiling((hi.x-x)/resolution));h=Math.Max(1,Math.Ceiling((hi.z-z)/resolution));
                bool automaticDefault=s.placementStorage==GrassPlacementStorage.Auto && Resolution(s)==DefaultResolution;
                if(automaticDefault && w*h>AutoTargetSamples && resolution<2)
                {resolution=Mathf.Min(2,resolution*2);continue;}
                if(w<=SystemInfo.maxTextureSize && h<=SystemInfo.maxTextureSize && w*h<=MaxSamples)break;
                if(s.placementStorage!=GrassPlacementStorage.Auto || resolution>=2)
                    throw new FieldExtentException("Surface field exceeds its texture budget. Automatic placement can use triangle records for widely separated planting surfaces.");
                resolution=Mathf.Min(2,resolution*2);
            }
            float minUp=Mathf.Clamp(analysis.minUp,.017f,1);
            float spacing=Mathf.Sqrt(minUp/s.TotalDensity);
            if(!(spacing>0) || float.IsInfinity(spacing))throw new InvalidOperationException("Invalid field lattice spacing.");
            var p=new Plan{width=(int)w,height=(int)h,resolution=resolution,spacing=spacing,origin=new Vector2((float)x,(float)z),bounds=b,
                baseY=lo.y,rangeY=Mathf.Max(.01f,hi.y-lo.y),gradient=Mathf.Max(1,Mathf.Sqrt(Mathf.Max(0,1/(minUp*minUp)-1))+.001f)};
            p.likelyDense=analysis.area*minUp>=.85*w*h*resolution*resolution;
            p.windows=PlacementWindows(p,GrassSpeciesVisibility.Full(s),spacing);
            // This reference full-density lattice is not the actual mixed allocation.
            // Enforce the slot budget on the sum of species windows after field sampling.
            // Integer lattice positions and the texel address must remain well resolved in float.
            if(Math.Max(w,h)*resolution/spacing>8000000)throw new FieldExtentException("Surface field lattice exceeds its coordinate precision budget. Automatic placement can use triangle records.");
            return p;
        }
        internal static Window[] Windows(GrassSettings s,float spacing)=>Windows(GrassSpeciesVisibility.Full(s),spacing);
        internal static Window[] Windows(Vector3 visibility,float spacing)
        {
            var windows=new List<Window>();
            float[] distances={visibility.x,visibility.y,visibility.z};
            for(int lod=0;lod<3;lod++)
            {
                double step=spacing*(1<<lod);
                // A 4x4 permutation can shift a root by up to four fine lattice cells.
                double outer=Math.Ceiling((distances[lod]+4*spacing)/step)+1;
                if(double.IsNaN(outer) || outer>100000)throw new InvalidOperationException("Surface field camera lattice is too dense. Reduce density or LOD distances.");
                int r=(int)outer,side=2*r+1;
                // Omit only a square guaranteed to lie inside the previous distance ring,
                // for all camera snap residuals and all 4x4 permutations/jitter.
                int inner=lod==0?-1:(int)Math.Floor((distances[lod-1]/Math.Sqrt(2)-4*spacing)/step)-2;
                inner=Math.Min(inner,r-1);
                void Add(int ox,int oz,int nx,int nz){if(nx>0&&nz>0)windows.Add(new Window{x=ox,z=oz,width=nx,height=nz,lod=lod});}
                if(inner<0)Add(-r,-r,side,side);
                else
                {
                    int hole=2*inner+1,edge=r-inner;
                    Add(-r,-r,side,edge);Add(-r,inner+1,side,edge);
                    Add(-r,-inner,edge,hole);Add(inner+1,-inner,edge,hole);
                }
            }
            return windows.ToArray();
        }

        // For a small field, enumerate its complete aligned lattice instead of an
        // oversized camera window. XOR permutation stays inside each 4x4 group;
        // all LOD ranks and IDs are therefore identical to the moving lattice.
        internal static Window[] PlacementWindows(Plan p,Vector3 visibility,float spacing)
        {
            var camera=Windows(visibility,spacing);
            var result=new List<Window>();
            double nx=4*Math.Ceiling(p.width*(double)p.resolution/(4*spacing));
            double nz=4*Math.Ceiling(p.height*(double)p.resolution/(4*spacing));
            for(int lod=0;lod<3;lod++)
            {
                int step=1<<lod;
                var ring=camera.Where(w=>w.lod==lod).ToArray();
                long slots=ring.Sum(w=>w.Slots);
                if(nx/step*nz/step<=slots && nx/step<=int.MaxValue && nz/step<=int.MaxValue)
                    result.Add(new Window{x=0,z=0,width=(int)(nx/step),height=(int)(nz/step),lod=lod,direct=true});
                else result.AddRange(ring);
            }
            return result.ToArray();
        }

        readonly Plan plan;
        readonly GrassSettings settings;
        readonly GrassPlacementMask placement;
        readonly GrassSurfaceSampler sampler;
        readonly RasterStorage raster;
        readonly bool hasColors,hasMixtures;
        bool hasLightmap;
        GrassGroundLightmap.Affine affine;
        bool reuseLightmapNormals;
        internal long LightmapBytes=>!hasLightmap || affine.Valid?0:StorageSamples*(sampler.lightmaps.NeedsWide(reuseLightmapNormals)?8:4);
        internal void BindLightmap(Material material,Texture2D addresses)
        {
            if(affine.Valid)sampler.lightmaps.BindAffine(material,affine);
            else sampler.lightmaps.Bind(material,addresses);
        }
        readonly GrassSpecies[] profiles;
        sealed class PaintSamples
        {
            internal byte initial;
            internal bool any;
            internal readonly Dictionary<int,byte> changed=new Dictionary<int,byte>();
        }
        readonly Dictionary<int,PaintSamples> paintSamples=new Dictionary<int,PaintSamples>();
        internal readonly Dictionary<int,(Texture2D texture,Vector4 rect,float initial)> paintTextures=new Dictionary<int,(Texture2D,Vector4,float)>();
        readonly List<float[]> mixtures=new List<float[]>();
        readonly Dictionary<string,int> mixtureByMaterial=new Dictionary<string,int>(StringComparer.Ordinal);
        internal readonly float[] maxShare;
        readonly HashSet<int> usedMixtures=new HashSet<int>();
        // A single occupied mixture already has its exact density in each species
        // lattice (maxShare). Its conditional acceptance is identically one.
        internal bool Mixed=>hasMixtures && usedMixtures.Count>1;
        internal long BaseTextureBytes {get;private set;}
        internal bool Planar {get;private set;}
        internal bool UniformAttributes {get;private set;}
        internal bool UniformColor {get;private set;}
        Vector4 uniformAttr,uniformColor;
        Vector2 plane;
        Vector4 gradientRange; // world slope offset XY, scale ZW
        Vector2 attributePair;
        bool constantNormal,compressedNormal;
        static Vector4 Normalized(Color32 c)=>new Vector4(c.r/255f,c.g/255f,c.b/255f,c.a/255f);
        // Sparse storage changes addresses only. The original grid still owns
        // placement, paint, affine lightmaps and deterministic lattice IDs.
        internal const int SparseTile=16;
        internal sealed class SparseLayout
        {
            internal int mapWidth,mapHeight,width,height,columns;
            internal ushort[] map;
            internal static SparseLayout Choose(int width,int height,ushort[] geom,int limit)
            {
                int mw=(width+SparseTile-1)/SparseTile,mh=(height+SparseTile-1)/SparseTile;
                if(mw>limit || mh>limit || limit<SparseTile)return null;
                var map=new ushort[checked(mw*mh)];int count=0;
                for(int y=0;y<height;y++)for(int x=0;x<width;x++)
                {
                    if((geom[(y*width+x)*4+3]&255)==0)continue;
                    int i=(y/SparseTile)*mw+x/SparseTile;
                    if(map[i]!=0)continue;
                    if(count==ushort.MaxValue)return null;
                    map[i]=(ushort)++count;
                }
                return FromMap(width,height,limit,map,mw,mh,count);
            }
            internal static SparseLayout FromMap(int width,int height,int limit,ushort[] map,int mw,int mh,int count)
            {
                if(count==0 || count>ushort.MaxValue || mw>limit || mh>limit || limit<SparseTile)return null;
                // Pack whole 16x16 tiles so BC blocks never cross a tile boundary.
                int cap=limit/SparseTile;
                int cols=Mathf.NextPowerOfTwo(Mathf.CeilToInt(Mathf.Sqrt(count)));
                while(cols>cap)cols>>=1;
                int rows=(count+cols-1)/cols;
                if(rows>cap)return null;
                int w=cols*SparseTile,h=rows*SparseTile;
                // Demand >=50% saving even with a minimum four-byte geometry
                // texture. Avoid adding an indirection for largely dense fields.
                if((long)w*h*4+2L*map.Length>2L*width*height)return null;
                return new SparseLayout{mapWidth=mw,mapHeight=mh,width=w,height=h,columns=cols,map=map};
            }
            internal Func<int,int> LogicalIndex(int logicalWidth)
            {
                var inverse=new int[checked(columns*(height/SparseTile))];
                for(int i=0;i<map.Length;i++)if(map[i]!=0)inverse[map[i]-1]=i;
                return index=>{
                    int x=index%width,z=index/width;
                    int source=inverse[(z/SparseTile)*columns+x/SparseTile];
                    return (source/mapWidth*SparseTile+(z&(SparseTile-1)))*logicalWidth+source%mapWidth*SparseTile+(x&(SparseTile-1));
                };
            }
            internal T[] Pack<T>(T[] source,int sourceWidth,int sourceHeight,int stride)
            {
                if(source==null)return null;
                var packed=new T[checked(width*height*stride)];
                for(int i=0;i<map.Length;i++)
                {
                    if(map[i]==0)continue;
                    int tile=map[i]-1,sx=i%mapWidth*SparseTile,sy=i/mapWidth*SparseTile;
                    int dx=tile%columns*SparseTile,dy=tile/columns*SparseTile;
                    int w=Math.Min(SparseTile,sourceWidth-sx),h=Math.Min(SparseTile,sourceHeight-sy);
                    for(int y=0;y<h;y++)Array.Copy(source,((sy+y)*sourceWidth+sx)*stride,packed,((dy+y)*width+dx)*stride,w*stride);
                }
                return packed;
            }
        }
        // CPU staging has the same logical grid as the shader, but allocates
        // payload only on the first accepted sample in a tile. No sparse staging
        // for tiny fields or platforms without the exact tile-map format.
        // If even a perfectly packed atlas cannot save half the geometry, switch
        // once to dense storage; the existing texture policy would do so anyway.
        internal sealed class RasterStorage
        {
            internal sealed class Tile
            {
                internal readonly ushort[] geometry;
                internal readonly Color32[] attributes,colors,mixtures;
                internal Color[] light;
                internal int firstLogical=int.MaxValue;
                internal Tile(int count,bool colors,bool mixtures)
                {
                    geometry=new ushort[checked(count*4)];attributes=new Color32[count];
                    if(colors)this.colors=new Color32[count];if(mixtures)this.mixtures=new Color32[count];
                }
                internal void SetLight(int i,Color value)
                {
                    if(value.a<=0)return;
                    if(light==null)light=new Color[attributes.Length];light[i]=value;
                }
            }
            readonly int width,height,mapWidth,mapHeight;
            readonly bool colors,mixtures;
            Tile[] tiles;
            Tile dense;
            int tileCount,lightCells;
            bool promoted;
            internal bool HasLight {get;private set;}
            internal long AllocatedCells=>dense!=null?(long)width*height:(long)tileCount*SparseTile*SparseTile;
            internal long PayloadBytes=>AllocatedCells*(12+(colors?4:0)+(mixtures?4:0))+16L*lightCells;
            internal RasterStorage(int width,int height,bool colors,bool mixtures,bool tiled)
            {
                this.width=width;this.height=height;this.colors=colors;this.mixtures=mixtures;
                mapWidth=(width+SparseTile-1)/SparseTile;mapHeight=(height+SparseTile-1)/SparseTile;
                if(tiled)tiles=new Tile[checked(mapWidth*mapHeight)];else dense=NewDense();
            }
            Tile NewDense()=>new Tile(checked(width*height),colors,mixtures);
            // All stored samples have nonzero coverage. The caller checks for
            // overlap after retrieving the same cell, preserving first-writer order.
            internal Tile Cell(int x,int z,out int index)
            {
                if(dense!=null){index=z*width+x;return dense;}
                int t=(z/SparseTile)*mapWidth+x/SparseTile;
                var tile=tiles[t];
                if(tile==null)
                {
                    if((tileCount+1L)*SparseTile*SparseTile*2>(long)width*height || tileCount==ushort.MaxValue)
                    {
                        Promote();index=z*width+x;return dense;
                    }
                    tiles[t]=tile=new Tile(SparseTile*SparseTile,colors,mixtures);tileCount++;
                }
                tile.firstLogical=Math.Min(tile.firstLogical,z*width+x);
                index=(z&(SparseTile-1))*SparseTile+(x&(SparseTile-1));return tile;
            }
            internal void SetLight(Tile tile,int index,Color value)
            {
                if(value.a<=0)return;
                if(tile.light==null)lightCells+=tile.attributes.Length;
                tile.SetLight(index,value);HasLight=true;
            }
            void Promote()
            {
                dense=NewDense();if(HasLight)dense.light=new Color[checked(width*height)];
                for(int t=0;t<tiles.Length;t++)
                {
                    var tile=tiles[t];if(tile==null)continue;
                    int x=t%mapWidth*SparseTile,z=t/mapWidth*SparseTile;
                    CopyRows(tile,dense,0,0,SparseTile,x,z,width,Math.Min(SparseTile,width-x),Math.Min(SparseTile,height-z));
                    tiles[t]=null;
                }
                tiles=null;promoted=true;lightCells=HasLight?checked(width*height):0;
            }
            static void CopyRows(Tile source,Tile destination,int sx,int sz,int sourceStride,int dx,int dz,int destinationStride,int w,int h)
            {
                for(int row=0;row<h;row++)
                {
                    int from=(sz+row)*sourceStride+sx,to=(dz+row)*destinationStride+dx;
                    Array.Copy(source.geometry,from*4,destination.geometry,to*4,w*4);
                    Array.Copy(source.attributes,from,destination.attributes,to,w);
                    if(source.colors!=null)Array.Copy(source.colors,from,destination.colors,to,w);
                    if(source.mixtures!=null)Array.Copy(source.mixtures,from,destination.mixtures,to,w);
                    if(source.light!=null)Array.Copy(source.light,from,destination.light,to,w);
                }
            }
            internal SparseLayout Choose(int occupied,int limit,bool supported)
            {
                if(promoted || !supported || occupied*2L>(long)width*height)return null;
                if(dense!=null)return SparseLayout.Choose(width,height,dense.geometry,limit);
                var map=new ushort[tiles.Length];int count=0;
                // Preview.51 assigned IDs in order of the first occupied logical
                // cell in each tile (not tile-row order). Preserve that exactly.
                var order=new List<int>(tileCount);
                for(int t=0;t<tiles.Length;t++)if(tiles[t]!=null)order.Add(t);
                order.Sort((a,b)=>tiles[a].firstLogical.CompareTo(tiles[b].firstLogical));
                foreach(int t in order)map[t]=(ushort)++count;
                return SparseLayout.FromMap(width,height,limit,map,mapWidth,mapHeight,count);
            }
            internal Tile Pack(SparseLayout layout)
            {
                if(dense!=null)
                {
                    if(layout==null){var result=dense;dense=null;return result;}
                    var packed=new Tile(checked(layout.width*layout.height),colors,mixtures);
                    // A dense staging hint can still qualify for sparse GPU storage.
                    // Copy directly from dense rows, avoiding a second staging set.
                    if(HasLight)packed.light=new Color[packed.attributes.Length];
                    for(int t=0;t<layout.map.Length;t++)
                    {
                        if(layout.map[t]==0)continue;
                        int id=layout.map[t]-1,sx=t%mapWidth*SparseTile,sz=t/mapWidth*SparseTile;
                        int dx=id%layout.columns*SparseTile,dz=id/layout.columns*SparseTile;
                        int w=Math.Min(SparseTile,width-sx),h=Math.Min(SparseTile,height-sz);
                        CopyRows(dense,packed,sx,sz,width,dx,dz,layout.width,w,h);
                    }
                    dense=null;return packed;
                }
                if(layout==null){Promote();var result=dense;dense=null;return result;}
                var atlas=new Tile(checked(layout.width*layout.height),colors,mixtures);
                if(HasLight)atlas.light=new Color[atlas.attributes.Length];
                for(int t=0;t<tiles.Length;t++)
                {
                    var tile=tiles[t];if(tile==null)continue;
                    int id=layout.map[t]-1,x=id%layout.columns*SparseTile,z=id/layout.columns*SparseTile;
                    int w=Math.Min(SparseTile,width-t%mapWidth*SparseTile),h=Math.Min(SparseTile,height-t/mapWidth*SparseTile);
                    CopyRows(tile,atlas,0,0,SparseTile,x,z,layout.width,w,h);tiles[t]=null;
                }
                tiles=null;return atlas;
            }
        }
        internal long RasterCells {get;private set;}
        internal long RasterPayloadBytes {get;private set;}
        SparseLayout sparse;
        internal SparseLayout Sparse=>sparse;
        Texture2D sparseMap;
        internal long StorageSamples=>sparse==null?plan.Samples:(long)sparse.width*sparse.height;
        internal void BindStorage(Material m,Texture2D[] textures)
        {
            if(sparse!=null)
            {
                m.EnableKeyword("WG_FIELD_SPARSE");m.SetTexture("_FieldTileMap",sparseMap);
                m.SetFloat("_FieldTileShift",Mathf.RoundToInt(Mathf.Log(sparse.columns,2)));
            }
            m.SetTexture("_FieldGeom",textures[0]);m.SetTexture("_FieldAttr",textures[1]);
            if(Planar)
            {
                m.EnableKeyword(UniformAttributes?"WG_FIELD_PLANAR_UNIFORM":"WG_FIELD_PLANAR");
                m.SetVector("_FieldPlane",new Vector4(plane.x,plane.y,0,0));
                if(UniformAttributes)m.SetVector("_FieldUniformAttr",uniformAttr);
            }
            if(textures[6])
            {
                m.EnableKeyword("WG_FIELD_GRADIENT_BC5");
                m.SetTexture("_FieldGradient",textures[6]);m.SetVector("_FieldGradientRange",gradientRange);
            }
            if(constantNormal || compressedNormal)
            {
                m.EnableKeyword(constantNormal?"WG_FIELD_NORMAL_CONSTANT":"WG_FIELD_NORMAL_BC5");
                m.SetVector("_FieldAttributePair",new Vector4(attributePair.x,attributePair.y,0,0));
            }
            if(UniformColor)
            {
                m.EnableKeyword("WG_FIELD_CONSTANT_COLOR");m.SetVector("_FieldUniformColor",uniformColor);
            }
            else if(textures[2]){m.EnableKeyword("WG_SURFACE");m.SetTexture("_FieldColor",textures[2]);}
        }
        static bool Same(Color32 a,Color32 b)=>a.r==b.r && a.g==b.g && a.b==b.b && a.a==b.a;
        // Empty cells never reach shading. Compare the actual encoded values, not
        // source floats or an approximate flatness threshold.
        internal static (int first,bool planar,bool attributes,bool color) ConstantChannels(ushort[] geom,Color32[] attr,Color32[] color)
        {
            int first=-1;bool flat=true,sameAttr=true,sameColor=color!=null;
            for(int i=0;i<attr.Length;i++)
            {
                int j=i*4;if((geom[j+3]&255)==0)continue;
                if(first<0){first=i;continue;}
                int k=first*4;
                flat &= geom[j+1]==geom[k+1] && geom[j+2]==geom[k+2];
                if(sameAttr)sameAttr=Same(attr[i],attr[first]);
                if(sameColor)sameColor=Same(color[i],color[first]);
                if(!flat && !sameAttr && !sameColor)break;
            }
            return (first,first>=0&&flat,first>=0&&sameAttr,first>=0&&sameColor);
        }
        // Only occupied cells contribute AO. BC1 must never encode meaningful
        // alpha (including constant AO below one); BC7 retains the fourth channel.
        internal static bool OpaqueSurface(ushort[] geom,Color32[] color)
        {
            for(int i=0;i<color.Length;i++)if((geom[i*4+3]&255)!=0 && color[i].a!=255)return false;
            return true;
        }
        internal static int BlockExtent(int n)=>(n+3)&~3;
        internal static long SurfaceBlockBytes(int width,int height,TextureFormat format)=>
            (long)(BlockExtent(width)/4)*(BlockExtent(height)/4)*(format==TextureFormat.DXT1?8:16);
        internal static bool CanCompressSurface(TextureFormat format)=>
            SystemInfo.SupportsTextureFormat(format) && SystemInfo.IsFormatSupported(GraphicsFormatUtility.GetGraphicsFormat(format,false),FormatUsage.Sample);
        // The shader uses integer Load at the original field cell coordinates.
        // Align only the colour image, never the placement grid. Empty cells and
        // padding cannot shade grass, but they influence BC endpoints: extend
        // the nearest occupied colour within each 4x4 block instead of black.
        internal static Color32[] SurfaceBlockPixels(int width,int height,ushort[] geom,Color32[] color)
        {
            int w=BlockExtent(width),h=BlockExtent(height);
            var pixels=new Color32[checked(w*h)];
            for(int z=0;z<h;z+=4)for(int x=0;x<w;x+=4)
            {
                int mask=0;
                for(int dz=0;dz<4 && z+dz<height;dz++)for(int dx=0;dx<4 && x+dx<width;dx++)
                {
                    int i=(z+dz)*width+x+dx;
                    if((geom[i*4+3]&255)==0)continue;
                    mask|=1<<(dz*4+dx);pixels[(z+dz)*w+x+dx]=color[i];
                }
                if(mask==65535)continue;
                for(int k=0;k<16;k++)
                {
                    if((mask&(1<<k))!=0)continue;
                    int at=(z+k/4)*w+x+k%4;
                    if(mask==0){pixels[at]=new Color32(0,0,0,255);continue;}
                    int nearest=0,best=7;
                    for(int j=0;j<16;j++)if((mask&(1<<j))!=0)
                    {
                        int d=Math.Abs(k%4-j%4)+Math.Abs(k/4-j/4);
                        if(d<best){best=d;nearest=j;}
                    }
                    pixels[at]=pixels[(z+nearest/4)*w+x+nearest%4];
                }
            }
            return pixels;
        }
        // Compress only the shading payload; integer placement/normal/paint and
        // lightmap-address data must retain their existing exact representation.
        internal static Texture2D CompressSurface(int width,int height,ushort[] geom,Color32[] color)
        {
            var format=OpaqueSurface(geom,color)?TextureFormat.DXT1:TextureFormat.BC7;
            if(format==TextureFormat.DXT1 && !CanCompressSurface(format))format=TextureFormat.BC7;
            return CompressBlocks(width,height,geom,color,format,4);
        }
        static Texture2D CompressBlocks(int width,int height,ushort[] geom,Color32[] color,TextureFormat format,int originalBytes,Func<Texture2D,bool> validate=null)
        {
            int w=BlockExtent(width),h=BlockExtent(height);
            long bytes=SurfaceBlockBytes(width,height,format);
            if(w>SystemInfo.maxTextureSize || h>SystemInfo.maxTextureSize || bytes>=(long)width*height*originalBytes || !CanCompressSurface(format))return null;
            Texture2D tex=null;
            bool accepted=false;
            var watch=System.Diagnostics.Stopwatch.StartNew();
            double encoderSeconds=0;
            try
            {
                tex=new Texture2D(w,h,TextureFormat.RGBA32,false,true);
                tex.SetPixels32(SurfaceBlockPixels(width,height,geom,color));tex.Apply(false,false);
                double beforeEncode=watch.Elapsed.TotalSeconds;
                EditorUtility.CompressTexture(tex,format,TextureCompressionQuality.Fast);
                encoderSeconds=watch.Elapsed.TotalSeconds-beforeEncode;
                // Do not accept an unsupported/no-op conversion, gamma change,
                // unexpected mip chain or any layout other than the requested BC.
                if(tex.format!=format || tex.graphicsFormat!=GraphicsFormatUtility.GetGraphicsFormat(format,false) ||
                   tex.width!=w || tex.height!=h || tex.mipmapCount!=1 || tex.GetRawTextureData<byte>().Length!=bytes)
                    throw new InvalidOperationException("Unexpected compressed surface texture format or payload.");
                if(validate!=null && !validate(tex))return null;
                tex.Apply(false,false);accepted=true;return tex;
            }
            catch(Exception ex)
            {
                Debug.LogWarning("Silky Grass: field block compression failed; retaining original storage. "+ex.Message);
                return null;
            }
            finally
            {
                if(!accepted && tex)Object.DestroyImmediate(tex);
                Debug.Log($"Silky Grass BC {format} {w}x{h}: {(accepted?"accepted":"fallback")}; {watch.Elapsed.TotalSeconds:F2}s total, {encoderSeconds:F2}s encoder.");
            }
        }
        // BC5_UNORM stores two independent BC4 blocks. Read the actual editor
        // compressor output, not the 8-bit staging texture. Ideal interpolation
        // plus a conservative one UNorm8 code allowance for hardware rounding.
        internal const float GradientErrorLimit=.05f; // additional vertical error, metres
        internal const float NormalErrorLimit=15f; // additional angular error, degrees
        const float BCDecodeMargin=1f/255f;
        // Five centimetres on fine/normal fields; scale the allowance with coarse
        // fields rather than rejecting an entire landscape over one blade root.
        internal static float GradientBudget(float spacing)=>Mathf.Max(GradientErrorLimit,.2f*spacing);
        internal static float DecodeBC4(byte a,byte b,int code)
        {
            if(code==0)return a/255f;if(code==1)return b/255f;
            if(a>b)return ((8-code)*a+(code-1)*b)/(7f*255f);
            if(code>=6)return code==6?0:1;
            return ((6-code)*a+(code-1)*b)/(5f*255f);
        }
        static float DecodeBC4(Unity.Collections.NativeArray<byte> bytes,int block,int pixel)
        {
            int shift=3*pixel,at=block+2+shift/8;
            int bits=bytes[at];if(shift%8>5)bits|=bytes[at+1]<<8;
            return DecodeBC4(bytes[block],bytes[block+1],(bits>>(shift%8))&7);
        }
        static bool ValidateBC5(Texture2D tex,int w,int h,ushort[] geom,Func<int,float,float,bool> accept)
        {
            var bytes=tex.GetRawTextureData<byte>();int stride=tex.width/4;
            for(int z=0;z<h;z++)for(int x=0;x<w;x++)
            {
                int i=z*w+x;if((geom[i*4+3]&255)==0)continue;
                int block=((z/4)*stride+x/4)*16,pixel=(z%4)*4+x%4;
                if(!accept(i,DecodeBC4(bytes,block,pixel),DecodeBC4(bytes,block+8,pixel)))return false;
            }
            return true;
        }
        internal static float GradientError(float originalX,float originalZ,float x,float z,Vector2 range,float spacing)
            => .5f*spacing*(Mathf.Abs(originalX-x)+Mathf.Abs(originalZ-z)+BCDecodeMargin*(Mathf.Abs(range.x)+Mathf.Abs(range.y)));
        internal static Texture2D CompressGradients(int width,int height,ushort[] geom,float maxGradient,float spacing,out Vector4 mapping)
        {
            mapping=default;
            if(!CanCompressSurface(TextureFormat.BC5) || SurfaceBlockBytes(width,height,TextureFormat.BC5)>=(long)width*height*4)return null;
            int minX=65535,minZ=65535,maxX=0,maxZ=0;
            for(int i=0;i<geom.Length;i+=4)
            {
                if((geom[i+3]&255)==0)continue;
                minX=Math.Min(minX,geom[i+1]);maxX=Math.Max(maxX,geom[i+1]);
                minZ=Math.Min(minZ,geom[i+2]);maxZ=Math.Max(maxZ,geom[i+2]);
            }
            if(minX>maxX || minZ>maxZ)return null;
            float Slope(int value)=>(value/65535f*2-1)*maxGradient;
            var offset=new Vector2(Slope(minX),Slope(minZ));
            var range=new Vector2(Slope(maxX)-offset.x,Slope(maxZ)-offset.y);
            // If even the rounding allowance exceeds the budget, avoid compression work.
            if(GradientError(0,0,0,0,range,spacing)>GradientBudget(spacing))return null;
            var pixels=new Color32[checked(width*height)];
            for(int i=0;i<pixels.Length;i++)if((geom[i*4+3]&255)!=0)
                pixels[i]=new Color32(maxX==minX?(byte)0:Q8((geom[i*4+1]-minX)/(float)(maxX-minX)),maxZ==minZ?(byte)0:Q8((geom[i*4+2]-minZ)/(float)(maxZ-minZ)),0,255);
            var result=CompressBlocks(width,height,geom,pixels,TextureFormat.BC5,4,tex=>ValidateBC5(tex,width,height,geom,(i,x,z)=>
                GradientError(Slope(geom[i*4+1]),Slope(geom[i*4+2]),offset.x+x*range.x,offset.y+z*range.y,range,spacing)<=GradientBudget(spacing)));
            if(result)mapping=new Vector4(offset.x,offset.y,range.x,range.y);
            return result;
        }
        internal static (bool normal,bool shape) ConstantAttributePairs(ushort[] geom,Color32[] attr,int first)
        {
            if(first<0)return (false,false);
            var a=attr[first];bool normal=true,shape=true;
            for(int i=0;i<attr.Length;i++)
            {
                if((geom[i*4+3]&255)==0)continue;
                normal &= attr[i].r==a.r && attr[i].g==a.g;
                shape &= attr[i].b==a.b && attr[i].a==a.a;
                if(!normal && !shape)break;
            }
            return (normal,shape);
        }
        static Vector3 DecodeNormalRaw(float x,float z)
        {
            x=x*2-1;z=z*2-1;float y=1-Mathf.Abs(x)-Mathf.Abs(z),k=Mathf.Clamp01(-y);
            return new Vector3(x+(x>=0?-k:k),y,z+(z>=0?-k:k));
        }
        internal static bool NormalWithinLimit(Color32 original,float x,float z)
        {
            var source=DecodeNormalRaw(original.r/255f,original.g/255f);
            var decoded=DecodeNormalRaw(x,z);
            // The unnormalised octahedral map is continuous and piecewise
            // affine. Each encoded-axis derivative has length 2*sqrt(2).
            // Bound every possible rounding perturbation, including fold lines,
            // not just a finite set of sampled offsets. A ball of radius d
            // around decoded subtends at most asin(d/length) radians.
            float radius=4*Mathf.Sqrt(2)*BCDecodeMargin;
            float margin=Mathf.Asin(Mathf.Min(1,radius/decoded.magnitude))*Mathf.Rad2Deg;
            float remaining=NormalErrorLimit-margin;
            return remaining>0 && Vector3.Dot(source.normalized,decoded.normalized)>=Mathf.Cos(remaining*Mathf.Deg2Rad);
        }
        internal static Texture2D CompressNormals(int width,int height,ushort[] geom,Color32[] attr)
            =>CompressBlocks(width,height,geom,attr,TextureFormat.BC5,4,tex=>ValidateBC5(tex,width,height,geom,(i,x,z)=>NormalWithinLimit(attr[i],x,z)));
        // Each material class has a normalised species distribution. A shared field
        // stores only the class index, never one full surface texture per species.
        int Mixture(Material mat)
        {
            string name=mat?mat.name:"";
            if(mixtureByMaterial.TryGetValue(name,out int id))return id;
            double total=0;var weights=new float[profiles.Length];
            for(int i=0;i<profiles.Length;i++)if(SilkyGrassBaker.Matches(profiles[i].materialFilter,name)){weights[i]=profiles[i].weight;total+=weights[i];}
            if(total<=0){mixtureByMaterial.Add(name,-1);return -1;}
            for(int i=0;i<weights.Length;i++)weights[i]=(float)(weights[i]/(settings.independentSpeciesDensities?settings.TotalWeight:total));
            id=mixtures.FindIndex(row=>row.SequenceEqual(weights));
            if(id<0)
            {
                if(mixtures.Count>=Math.Min(65536,SystemInfo.maxTextureSize))throw new InvalidOperationException("Too many distinct species mixtures in planting materials. Group similar materials or split the grass system.");
                id=mixtures.Count;mixtures.Add(weights);
            }
            mixtureByMaterial.Add(name,id);return id;
        }
        void UseMixture(int id)
        {
            if(!usedMixtures.Add(id))return;
            for(int i=0;i<maxShare.Length;i++)maxShare[i]=Mathf.Max(maxShare[i],mixtures[id][i]);
        }
        internal long PaintBytes=>paintTextures.Values.Sum(p=>(long)p.texture.width*p.texture.height);
        internal int occupied;
        internal double expectedRoots;
        readonly float slope,totalDensity;
        readonly bool hasPlacementMask;
        readonly Action<string,float> progress;
        int work;
        internal GrassSurfaceField(Plan p,GrassSettings s,GrassSurfaceSampler sampler,GrassPlacementMask placement,Action<string,float> progress)
        {
            profiles=SilkyGrassBaker.ValidateProfiles(s);maxShare=new float[profiles.Length];
            for(int pi=0;pi<profiles.Length;pi++)if(GrassPlacementMask.HasSpeciesPaint(profiles[pi]))paintSamples.Add(pi,new PaintSamples{initial=profiles[pi].paintFromEmpty?(byte)0:(byte)255});
            hasMixtures=ActiveCount(s)>1 || s.independentSpeciesDensities && profiles.Any(p=>!string.IsNullOrEmpty(p.materialFilter));
            plan=p;settings=s;this.sampler=sampler;this.placement=placement;this.progress=progress;
            hasColors=UsesSurfaceColor(s);
            // Keep the direct dense writer for ordinary contiguous, unmasked fields.
            // Coverage is only a staging hint; final GPU format selection is exact.
            bool likelyDense=p.likelyDense && !placement.Active && string.IsNullOrWhiteSpace(s.terrainLayerFilter) &&
                profiles.All(profile=>string.IsNullOrWhiteSpace(profile.materialFilter));
            raster=new RasterStorage(p.width,p.height,hasColors,hasMixtures,!likelyDense && p.Samples>=65536 && SystemInfo.IsFormatSupported(GraphicsFormat.R16_UNorm,FormatUsage.Sample));
            slope=Mathf.Cos(s.maxSlope*Mathf.Deg2Rad);
            totalDensity=s.TotalDensity;hasPlacementMask=placement.Active;
        }
        static ushort Q16(float v)=>(ushort)Mathf.Clamp(Mathf.RoundToInt(v*65535),0,65535);
        static byte Q8(float v)=>(byte)Mathf.Clamp(Mathf.RoundToInt(v*255),0,255);
        struct Sample
        {
            public Vector3 p,normal;
            public Vector2 uv;
            public Color vertex;
            public Color32 color;
            public Color bakedLight;
            public float layerDensity;
        }
        // The rasterizer evaluates source triangles at texel centres, keeping a local
        // height plane for sub-texel blade placement. It does not allocate candidate roots.
        void Raster(Vector3 a,Vector3 b,Vector3 c,Vector3 face,int mixture,Func<Vector3,float,float,Sample> evaluate)
        {
            float gx=-face.x/face.y,gz=-face.z/face.y;
            float inv=1/((b.x-a.x)*(c.z-a.z)-(b.z-a.z)*(c.x-a.x));
            float r=plan.resolution;var o=plan.origin;
            int x0=Mathf.Max(0,Mathf.CeilToInt((Mathf.Min(a.x,Mathf.Min(b.x,c.x))-o.x)/r-.5f));
            int x1=Mathf.Min(plan.width-1,Mathf.FloorToInt((Mathf.Max(a.x,Mathf.Max(b.x,c.x))-o.x)/r-.5f));
            int z0=Mathf.Max(0,Mathf.CeilToInt((Mathf.Min(a.z,Mathf.Min(b.z,c.z))-o.y)/r-.5f));
            int z1=Mathf.Min(plan.height-1,Mathf.FloorToInt((Mathf.Max(a.z,Mathf.Max(b.z,c.z))-o.y)/r-.5f));
            for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)
            {
                if((++work&65535)==0)progress?.Invoke("Rasterizing landscape surface field",.4f);
                float px=o.x+(x+.5f)*r,pz=o.y+(z+.5f)*r;
                float dx=px-a.x,dz=pz-a.z;
                float u=(dx*(c.z-a.z)-dz*(c.x-a.x))*inv,v=((b.x-a.x)*dz-(b.z-a.z)*dx)*inv;
                if(u< -1e-5f || v< -1e-5f || u+v>1.00001f)continue;
                var q=evaluate(new Vector3(px,a.y+gx*dx+gz*dz,pz),u,v);
                Color mask=hasPlacementMask?placement.Sample(q.uv,q.vertex):Color.white;
                float density=hasPlacementMask?placement.Density(q.p,mask)*q.layerDensity:q.layerDensity;
                if(density<=0)continue;
                float clump=SilkyGrassBaker.ClumpField(q.p,settings.clumpSize,settings.seed);
                // Candidate lattice is sized for the steepest accepted surface. Thin to
                // the actual surface-area density, including authored masks and clumping.
                float probability=density*Mathf.Lerp(1,clump,settings.clumpDensity)*totalDensity*plan.spacing*plan.spacing/face.y;
                byte weight=Q8(probability);if(weight==0)continue;
                int i=z*plan.width+x;var tile=raster.Cell(x,z,out int cell);int j=cell*4;var geometry=tile.geometry;
                if((geometry[j+3]&255)!=0)
                {
                    float oldY=plan.baseY+geometry[j]*(plan.rangeY/65535f);
                    // Refuse actual stacked surfaces instead of silently dropping a layer.
                    if(Mathf.Abs(oldY-q.p.y)>Mathf.Max(.03f,2*plan.rangeY/65535f))
                        throw new OverlappingSurfacesException();
                    continue;
                }
                geometry[j]=Q16((q.p.y-plan.baseY)/plan.rangeY);
                geometry[j+1]=Q16(gx/plan.gradient*.5f+.5f);geometry[j+2]=Q16(gz/plan.gradient*.5f+.5f);
                geometry[j+3]=(ushort)(weight|(Q8(clump)<<8));
                var normal=GrassSurfaceSampler.EncodeNormal(q.normal);
                tile.attributes[cell]=new Color32(normal.r,normal.g,Q8(placement.HeightScale(mask)),settings.clumpOrientation>0?SilkyGrassBaker.Orientation(q.p,settings.clumpSize,settings.seed,1,0):(byte)0);
                if(hasColors)tile.colors[cell]=q.color;
                raster.SetLight(tile,cell,q.bakedLight);
                if(hasMixtures)tile.mixtures[cell]=new Color32((byte)mixture,(byte)(mixture>>8),0,255);
                UseMixture(mixture);
                float shareSum=0;
                for(int pi=0;pi<profiles.Length;pi++)
                {
                    float share=mixtures[mixture][pi];if(share<=0)continue;
                    if(paintSamples.TryGetValue(pi,out var painted))
                    {
                        byte sample=Q8(placement.SpeciesDensity(profiles[pi],q.p));
                        if(sample!=painted.initial)painted.changed[i]=sample;
                        if(sample>0)painted.any=true;
                        share*=sample/255f;
                    }
                    shareSum+=share;
                }
                occupied++;expectedRoots+=(weight/255.0)*r*r/(plan.spacing*plan.spacing)*shareSum;
            }
        }
        internal void Fill(MeshFilter[] filters,Terrain[] terrains,Dictionary<Terrain,GrassTerrainSource> terrainSnapshots=null)
        {
            var tokens=SilkyGrassBaker.MaterialTokens(settings.materialFilter);
            foreach(var f in filters)
            {
                var m=f.sharedMesh;var vertices=m.vertices;var matrix=f.transform.localToWorldMatrix;
                for(int i=0;i<vertices.Length;i++)vertices[i]=matrix.MultiplyPoint3x4(vertices[i]);
                var lmUV=m.uv2;var renderer=f.GetComponent<MeshRenderer>();var lm=sampler.lightmaps.Get(renderer.lightmapIndex,renderer.lightmapScaleOffset,lmUV.Length==vertices.Length,renderer);
                var normals=m.normals;var uv=m.uv;var vc=m.colors;bool hasUV=uv.Length==vertices.Length,hasVC=vc.Length==vertices.Length,hasN=normals.Length==vertices.Length;
                if(settings.inheritSurfaceNormal&&hasN){var nm=matrix.inverse.transpose;for(int i=0;i<normals.Length;i++)normals[i]=nm.MultiplyVector(normals[i]).normalized;}
                bool flipped=matrix.determinant<0;var materials=f.GetComponent<MeshRenderer>().sharedMaterials;
                for(int sm=0;sm<m.subMeshCount;sm++)
                {
                    if(m.GetTopology(sm)!=MeshTopology.Triangles)continue;
                    var mat=sm<materials.Length?materials[sm]:null;if(!SilkyGrassBaker.MaterialAllowed(tokens,mat))continue;
                    int mixture=Mixture(mat);if(mixture<0)continue;
                    GrassPlacementMask.ValidateMesh(settings,m,hasUV,hasVC);var source=sampler.GetSource(mat,hasUV);
                    var ix=m.GetTriangles(sm);
                    for(int k=0;k<ix.Length;k+=3)
                    {
                        if((k&65535)==0)progress?.Invoke("Rasterizing "+f.name,.4f);
                        int i0=ix[k],i1=ix[k+1],i2=ix[k+2];var a=vertices[i0];var b=vertices[i1];var c=vertices[i2];var cross=Vector3.Cross(b-a,c-a);float mag=cross.magnitude;
                        if(!SilkyGrassBaker.AcceptTriangle(cross,mag,flipped,slope))continue;
                        var face=(flipped?-cross:cross)/mag;
                        Raster(a,b,c,face,mixture,(p,u,v)=>{
                            float w=1-u-v;var tex=hasUV?uv[i0]*w+uv[i1]*u+uv[i2]*v:Vector2.zero;
                            var vertex=hasVC?vc[i0]*w+vc[i1]*u+vc[i2]*v:Color.white;
                            var n=settings.inheritSurfaceNormal&&hasN?(normals[i0]*w+normals[i1]*u+normals[i2]*v).normalized:face;
                            if(n.sqrMagnitude<.5f)n=face;else if(Vector3.Dot(n,face)<0)n=-n;
                            return new Sample{p=p,uv=tex,vertex=vertex,normal=n,layerDensity=1,color=hasColors?sampler.Sample(source,tex,vertex):default,bakedLight=lm.Valid?lm.Sample(lmUV[i0]*w+lmUV[i1]*u+lmUV[i2]*v,n):default};
                        });
                    }
                }
            }
            foreach(var t in terrains)
            {
                if(terrainSnapshots==null || !terrainSnapshots.TryGetValue(t,out var terrain))terrain=new GrassTerrainSource(t,settings);
                else terrainSnapshots.Remove(t);
                if(!terrain.Eligible(settings))continue;
                int mixture=Mixture(terrain.Material);if(mixture<0)continue;
                terrain.PrepareColors(sampler);
                var lm=sampler.lightmaps.Get(t.lightmapIndex,t.lightmapScaleOffset,true);
                int i=0;
                foreach(var tri in terrain.FieldTriangles(plan.origin,plan.resolution,plan.width,plan.height))
                {
                    if((++i&65535)==0)progress?.Invoke("Rasterizing "+t.name,.4f);
                    var cross=tri.Cross;float mag=cross.magnitude;if(!SilkyGrassBaker.AcceptTriangle(cross,mag,false,slope))continue;
                    var face=cross/mag;
                    Raster(tri.a,tri.b,tri.c,face,mixture,(p,u,v)=>{
                        var uv=terrain.UV(p);p.y=terrain.Height(uv);
                        // The old path called the native normal API twice per sample,
                        // including when no lightmap was available or directional.
                        var terrainNormal=settings.inheritSurfaceNormal || lm.directional?terrain.Normal(uv):face;
                        return new Sample{p=p,uv=uv,normal=settings.inheritSurfaceNormal?terrainNormal:face,vertex=Color.white,layerDensity=terrain.Density(uv),color=hasColors?terrain.ColorAt(uv):default,bakedLight=lm.Sample(uv,terrainNormal)};
                    });
                }
            }
            foreach(var kv in paintSamples)if(!kv.Value.any)maxShare[kv.Key]=0;
            if(occupied==0 || !maxShare.Any(v=>v>0))throw new EmptyFieldException();
        }
        internal Texture2D[] Textures(List<Object> pending)
        {
            Texture2D Save(Texture2D tex,string name){tex.name=name;tex.filterMode=FilterMode.Point;tex.wrapMode=TextureWrapMode.Clamp;pending.Add(tex);return tex;}
            RasterCells=raster.AllocatedCells;RasterPayloadBytes=raster.PayloadBytes;hasLightmap=raster.HasLight;
            sparse=raster.Choose(occupied,SystemInfo.maxTextureSize,SystemInfo.IsFormatSupported(GraphicsFormat.R16_UNorm,FormatUsage.Sample));
            int storageWidth=sparse==null?plan.width:sparse.width,storageHeight=sparse==null?plan.height:sparse.height;
            long storageSamples=StorageSamples;
            var packed=raster.Pack(sparse);
            var packedGeometry=packed.geometry;var packedAttributes=packed.attributes;
            var packedColors=packed.colors;var packedMixtures=packed.mixtures;var bakedLight=packed.light;
            // Fit and verify with the ORIGINAL logical cell coordinates even
            // when payloads reside in an atlas. Never fit atlas coordinates.
            if(hasLightmap)affine=sampler.lightmaps.TryAffine(plan.width,packedGeometry,packedAttributes,bakedLight,sparse?.LogicalIndex(plan.width));
            var constants=ConstantChannels(packedGeometry,packedAttributes,packedColors);
            long mapBytes=0;
            if(sparse!=null)
            {
                sparseMap=Save(new Texture2D(sparse.mapWidth,sparse.mapHeight,GraphicsFormat.R16_UNorm,TextureCreationFlags.None),"fieldTileMap");
                sparseMap.SetPixelData(sparse.map,0);sparseMap.Apply(false,false);
                mapBytes=2L*sparse.map.Length;
            }
            Planar=constants.planar && SystemInfo.IsFormatSupported(GraphicsFormat.R16G16_UNorm,FormatUsage.Sample);
            UniformAttributes=Planar && constants.attributes;
            UniformColor=constants.color;
            if(Planar)
            {
                int k=constants.first*4;
                plane=new Vector2(packedGeometry[k+1]/65535f,packedGeometry[k+2]/65535f);
                if(UniformAttributes)uniformAttr=Normalized(packedAttributes[constants.first]);
            }
            if(UniformColor)uniformColor=Normalized(packedColors[constants.first]);
            Texture2D gradients=null;
            if(!Planar && SystemInfo.IsFormatSupported(GraphicsFormat.R16G16_UNorm,FormatUsage.Sample))
            {
                progress?.Invoke("Checking compressed surface gradients",.70f);
                gradients=CompressGradients(storageWidth,storageHeight,packedGeometry,plan.gradient,plan.resolution,out gradientRange);
                if(gradients)Save(gradients,"fieldGradients");
            }
            bool compactGeometry=Planar || gradients;
            var geom=Save(new Texture2D(storageWidth,storageHeight,compactGeometry?GraphicsFormat.R16G16_UNorm:GraphicsFormat.R16G16B16A16_UNorm,TextureCreationFlags.None),"fieldGeometry");
            if(compactGeometry)
            {
                var words=new ushort[checked((int)storageSamples*2)];
                for(int i=0;i<words.Length/2;i++){words[2*i]=packedGeometry[4*i];words[2*i+1]=packedGeometry[4*i+3];}
                geom.SetPixelData(words,0);
            }
            else geom.SetPixelData(packedGeometry,0);
            geom.Apply(false,false);BaseTextureBytes=mapBytes+storageSamples*(compactGeometry?4:8)+(gradients?SurfaceBlockBytes(storageWidth,storageHeight,TextureFormat.BC5):0);
            Texture2D Attr(Color32[] data,string name){var tex=Save(new Texture2D(storageWidth,storageHeight,TextureFormat.RGBA32,false,true),name);tex.SetPixels32(data);tex.Apply(false,false);BaseTextureBytes+=storageSamples*4;return tex;}
            Texture2D ids=null;
            if(Mixed)
            {
                // The shader decodes only R/G. A single-channel texture returns
                // zero in G; select it only when every occupied class fits in R.
                int channels=usedMixtures.Max()<=255 && SystemInfo.IsFormatSupported(GraphicsFormat.R8_UNorm,FormatUsage.Sample)?1:
                    SystemInfo.IsFormatSupported(GraphicsFormat.R8G8_UNorm,FormatUsage.Sample)?2:4;
                if(channels==4)ids=Attr(packedMixtures,"fieldMixtureIds");
                else
                {
                    var format=channels==1?GraphicsFormat.R8_UNorm:GraphicsFormat.R8G8_UNorm;
                    ids=Save(new Texture2D(storageWidth,storageHeight,format,TextureCreationFlags.None),"fieldMixtureIds");
                    var bytes=new byte[checked((int)storageSamples*channels)];
                    for(int i=0;i<packedMixtures.Length;i++){bytes[i*channels]=packedMixtures[i].r;if(channels==2)bytes[i*channels+1]=packedMixtures[i].g;}
                    ids.SetPixelData(bytes,0);ids.Apply(false,false);BaseTextureBytes+=storageSamples*channels;
                }
            }
            foreach(var kv in paintSamples)
            {
                int pi=kv.Key;var data=kv.Value;if(!data.any || data.changed.Count==0)continue;
                int x0=plan.width,z0=plan.height,x1=0,z1=0;
                foreach(int index in data.changed.Keys){int x=index%plan.width,z=index/plan.width;x0=Mathf.Min(x0,x);x1=Mathf.Max(x1,x);z0=Mathf.Min(z0,z);z1=Mathf.Max(z1,z);}
                int w=x1-x0+1,h=z1-z0+1;var pixels=new byte[checked(w*h)];
                if(data.initial!=0)for(int i=0;i<pixels.Length;i++)pixels[i]=data.initial;
                foreach(var sample in data.changed)pixels[(sample.Key/plan.width-z0)*w+sample.Key%plan.width-x0]=sample.Value;
                var tex=Save(new Texture2D(w,h,TextureFormat.R8,false,true),"fieldSpeciesPaint_"+pi);
                tex.SetPixelData(pixels,0);tex.Apply(false,false);
                paintTextures.Add(pi,(tex,new Vector4(x0,z0,w,h),data.initial/255f));
            }
            Texture2D weights=null;
            if(Mixed)
            {
                bool scalar=SystemInfo.IsFormatSupported(GraphicsFormat.R32_SFloat,FormatUsage.Sample);
                weights=Save(new Texture2D(profiles.Length,mixtures.Count,scalar?GraphicsFormat.R32_SFloat:GraphicsFormat.R32G32B32A32_SFloat,TextureCreationFlags.None),"fieldSpeciesWeights");
                int stride=scalar?1:4;
                var values=new float[checked(profiles.Length*mixtures.Count*stride)];
                for(int row=0;row<mixtures.Count;row++)for(int i=0;i<profiles.Length;i++)values[(row*profiles.Length+i)*stride]=maxShare[i]>0?mixtures[row][i]/maxShare[i]:0;
                weights.SetPixelData(values,0);weights.Apply(false,false);BaseTextureBytes+=(long)values.Length*4;
            }
            Texture2D lm=null;
            if(bakedLight!=null)
            {
                if(!affine.Valid)
                {
                    reuseLightmapNormals=true;
                    for(int i=0;i<bakedLight.Length;i++)if(!sampler.lightmaps.CanReuseNormal(bakedLight[i],packedAttributes[i])){reuseLightmapNormals=false;break;}
                    lm=sampler.lightmaps.Texture(storageWidth,storageHeight,bakedLight,"fieldLightmapAddress",reuseLightmapNormals);pending.Add(lm);
                }
            }
            Texture2D surface=null;
            if(packedColors!=null && !UniformColor)
            {
                progress?.Invoke("Compressing inherited surface colour / AO",.78f);
                surface=CompressSurface(storageWidth,storageHeight,packedGeometry,packedColors);
                if(surface)
                {
                    Save(surface,"fieldSurface");BaseTextureBytes+=SurfaceBlockBytes(storageWidth,storageHeight,surface.format);
                }
                else surface=Attr(packedColors,"fieldSurface");
            }
            Texture2D fieldAttr=null;
            if(!UniformAttributes)
            {
                var pairs=ConstantAttributePairs(packedGeometry,packedAttributes,constants.first);
                var a=packedAttributes[constants.first];
                // The usual clump orientation varies. If normals are constant,
                // keep height/orientation exactly in RG8, with no extra fetch.
                if(pairs.normal && SystemInfo.IsFormatSupported(GraphicsFormat.R8G8_UNorm,FormatUsage.Sample))
                {
                    constantNormal=true;attributePair=new Vector2(a.r/255f,a.g/255f);
                    fieldAttr=Save(new Texture2D(storageWidth,storageHeight,GraphicsFormat.R8G8_UNorm,TextureCreationFlags.None),"fieldAttributes");
                    var bytes=new byte[checked(packedAttributes.Length*2)];
                    for(int i=0;i<packedAttributes.Length;i++){bytes[i*2]=packedAttributes[i].b;bytes[i*2+1]=packedAttributes[i].a;}
                    fieldAttr.SetPixelData(bytes,0);fieldAttr.Apply(false,false);BaseTextureBytes+=storageSamples*2;
                }
                // Only compress normal pairs without an extra lookup, and never
                // change normals used for the original directional lightmap decode.
                else if(pairs.shape && !sampler.lightmaps.HasDirectional && settings.inheritSurfaceNormal)
                {
                    progress?.Invoke("Checking compressed surface normals",.80f);
                    fieldAttr=CompressNormals(storageWidth,storageHeight,packedGeometry,packedAttributes);
                    if(fieldAttr)
                    {
                        compressedNormal=true;attributePair=new Vector2(a.b/255f,a.a/255f);
                        Save(fieldAttr,"fieldAttributes");BaseTextureBytes+=SurfaceBlockBytes(storageWidth,storageHeight,TextureFormat.BC5);
                    }
                }
                // Mixed varying normal/shape channels already use one RGBA fetch.
                // BC7 preserves that interface and compresses all four continuous
                // attributes. Keep directional lightmap source normals exact.
                if(!fieldAttr && !pairs.shape && !sampler.lightmaps.HasDirectional)
                {
                    progress?.Invoke("Compressing varying field attributes",.82f);
                    fieldAttr=CompressBlocks(storageWidth,storageHeight,packedGeometry,packedAttributes,TextureFormat.BC7,4);
                    if(fieldAttr){Save(fieldAttr,"fieldAttributes");BaseTextureBytes+=SurfaceBlockBytes(storageWidth,storageHeight,TextureFormat.BC7);}
                }
                if(!fieldAttr)fieldAttr=Attr(packedAttributes,"fieldAttributes");
            }
            return new[]{geom,fieldAttr,surface,ids,weights,lm,gradients};
        }
    }
}
