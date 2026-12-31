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
    internal sealed partial class GrassSurfaceField
    {
        internal sealed class OverlappingSurfacesException:InvalidOperationException
        {internal OverlappingSurfacesException():base("The surface field encountered overlapping planting surfaces at different heights. Use automatic placement or the Triangle Records benchmark."){} }
        internal sealed class FieldExtentException:InvalidOperationException
        {internal FieldExtentException(string message):base(message){} }
        internal sealed class EmptyFieldException:InvalidOperationException
        {internal EmptyFieldException():base("No field samples were occupied. Check masks and filters, or use a finer field spacing."){} }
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
            if(s.backends!=GrassBackend.Camera)return "Surface fields require the Camera renderer. Choose it under Rendering > Advanced.";
            if(s.aggregateLOD)return "Surface fields do not support the distant canopy. Disable it under Rendering > Advanced.";
            if(s.bakeWindExposure)return "Surface fields do not support wind shelter. Disable it on the Wind tab.";
            if(!GrassTextureFormats.SupportsSampling(GraphicsFormat.R16G16B16A16_UNorm))return "This graphics device does not support the texture format required by surface fields.";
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
            if(capacity<1 || slots<1)throw new InvalidOperationException("The carrier range is invalid. Recheck the sources or rebuild.");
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
            if(ring.Length!=4 || ring.Any(w=>w.direct))throw new InvalidOperationException("The surface field layout is invalid. Rebuild or choose Triangle Records.");
            int edge=ring[0].height,hole=ring[2].height,side=ring[0].width;
            if(edge<=0 || hole<=0 || side!=2*edge+hole ||
                ring[1].width!=side || ring[1].height!=edge || ring[2].width!=edge || ring[3].width!=edge || ring[3].height!=hole ||
                ring[1].x!=ring[0].x || ring[1].z!=ring[0].z+edge+hole ||
                ring[2].x!=ring[0].x || ring[2].z!=ring[0].z+edge ||
                ring[3].x!=ring[0].x+edge+hole || ring[3].z!=ring[2].z)
                throw new InvalidOperationException("The surface field range is invalid. Rebuild or choose Triangle Records.");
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
            if(!analysis.hasBounds || !(analysis.area>0) || double.IsInfinity(analysis.area))throw new InvalidOperationException("No eligible planting surfaces were found. Check the material filter and maximum slope.");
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
                    throw new FieldExtentException("The surface field is too large. Automatic placement can use triangle records for widely separated surfaces.");
                resolution=Mathf.Min(2,resolution*2);
            }
            float minUp=Mathf.Clamp(analysis.minUp,.017f,1);
            float spacing=Mathf.Sqrt(minUp/s.TotalDensity);
            if(!(spacing>0) || float.IsInfinity(spacing))throw new InvalidOperationException("The field spacing is invalid. Use a value from 0.125 to 2 metres.");
            var p=new Plan{width=(int)w,height=(int)h,resolution=resolution,spacing=spacing,origin=new Vector2((float)x,(float)z),bounds=b,
                baseY=lo.y,rangeY=Mathf.Max(.01f,hi.y-lo.y),gradient=Mathf.Max(1,Mathf.Sqrt(Mathf.Max(0,1/(minUp*minUp)-1))+.001f)};
            p.likelyDense=analysis.area*minUp>=.85*w*h*resolution*resolution;
            p.windows=PlacementWindows(p,GrassSpeciesVisibility.Full(s),spacing);
            // This reference full-density lattice is not the actual mixed allocation.
            // Enforce the slot budget on the sum of species windows after field sampling.
            // Integer lattice positions and the texel address must remain well resolved in float.
            if(Math.Max(w,h)*resolution/spacing>8000000)throw new FieldExtentException("The surface field exceeds its coordinate range. Automatic placement can use triangle records.");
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
                if(double.IsNaN(outer) || outer>100000)throw new InvalidOperationException("The surface field camera lookup is too dense. Reduce density or visibility distances.");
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
    }
}
