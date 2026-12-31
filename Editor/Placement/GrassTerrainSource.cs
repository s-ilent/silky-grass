using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace SilkyGrass.Editor
{
    // Native heightfield snapshot: no temporary scene objects, meshes or colliders.
    // Unity Terrain is axis-aligned; the terrain transform supplies its world origin.
    internal sealed class GrassTerrainSource
    {
        internal readonly Terrain terrain;
        internal readonly TerrainData data;
        internal readonly Vector3 origin, size;
        internal readonly int cells;
        readonly float[,] heights;
        readonly bool[,] holes;
        readonly float dx,dz;
        readonly float[,,] alpha;
        readonly TerrainLayer[] layers;
        readonly bool[] allowed;
        readonly bool filterLayers;
        GrassSurfaceSampler.Image[] images;
        Vector2[] tiles,offsets;
        Vector4[] remapMin,remapMax;
        readonly Color fallbackColor;
        readonly GrassSettings settings;
        internal long SnapshotBytes=>heights.LongLength*4+holes.LongLength+(alpha?.LongLength??0)*4;
        internal Material Material => terrain.materialTemplate;
        internal Bounds Bounds => new Bounds(origin+size*.5f,size);
        internal struct Triangle
        {
            internal Vector3 a,b,c;
            internal Vector3 Cross => Vector3.Cross(b-a,c-a);
        }
        internal GrassTerrainSource(Terrain terrain,GrassSettings s,GrassSurfaceSampler sampler=null,bool readColorLayers=true)
        {
            this.terrain=terrain;settings=s;data=terrain.terrainData;origin=terrain.GetPosition();size=data.size;
            fallbackColor=GrassSurfaceSampler.WorkingColor(s.rootColor);
            cells=data.heightmapResolution-1;
            if(cells<1 || !(size.x>0 && size.z>0))throw new InvalidOperationException("The Terrain heightfield is invalid: "+terrain.name);
            dx=size.x/cells;dz=size.z/cells;
            heights=data.GetHeights(0,0,cells+1,cells+1);
            int hr=data.holesResolution;holes=data.GetHoles(0,0,hr,hr);
            if(s.aggregateLOD && !string.IsNullOrWhiteSpace(s.terrainLayerFilter))throw new InvalidOperationException("Disable the distant canopy when filtering terrain layers; footprints can bridge gaps.");
            if(s.maskSource==GrassMaskSource.VertexColors)throw new InvalidOperationException("Terrain "+terrain.name+" has no vertex colours. Use a texture mask or painted density instead.");
            layers=data.terrainLayers??Array.Empty<TerrainLayer>();
            filterLayers=!string.IsNullOrWhiteSpace(s.terrainLayerFilter);
            allowed=layers.Select(l=>l && SilkyGrassBaker.Matches(s.terrainLayerFilter,l.name)).ToArray();
            if(layers.Length>0 && (filterLayers || (readColorLayers && s.inheritGroundColor && s.sampleAlbedoTexture)))
                alpha=data.GetAlphamaps(0,0,data.alphamapWidth,data.alphamapHeight);
            PrepareColors(sampler);
        }
        // Reuse the height/hole/splat snapshot from source analysis. Texture
        // readback is still deferred until the field actually uses this source.
        internal void PrepareColors(GrassSurfaceSampler sampler)
        {
            if(images!=null || sampler==null || !settings.inheritGroundColor || !settings.sampleAlbedoTexture)return;
            images=layers.Select(l=>l && l.diffuseTexture?sampler.Snapshot(l.diffuseTexture):null).ToArray();
            tiles=new Vector2[layers.Length];offsets=new Vector2[layers.Length];remapMin=new Vector4[layers.Length];remapMax=new Vector4[layers.Length];
            for(int i=0;i<layers.Length;i++)if(layers[i] && images[i]!=null)
            {var l=layers[i];tiles[i]=l.tileSize;offsets[i]=l.tileOffset;remapMin[i]=l.diffuseRemapMin;remapMax[i]=l.diffuseRemapMax;}
        }
        internal bool Eligible(GrassSettings s) => SilkyGrassBaker.MaterialAllowed(SilkyGrassBaker.MaterialTokens(s.materialFilter),Material) &&
            (s.defaultSpeciesWeight>0 || (s.species??Array.Empty<GrassSpecies>()).Any(p=>p!=null && p.weight>0 && SilkyGrassBaker.Matches(p.materialFilter,Material?Material.name:""))) &&
            (!filterLayers || allowed.Any(a=>a));
        bool Solid(int x,int z) => holes[Mathf.Min(holes.GetLength(0)-1,z*holes.GetLength(0)/cells),Mathf.Min(holes.GetLength(1)-1,x*holes.GetLength(1)/cells)];
        Vector3 Point(int x,int z) => origin+new Vector3(x*dx,heights[z,x]*size.y,z*dz);
        void Cell(int x,int z,out Triangle a,out Triangle b)
        {
            var p=Point(x,z);var q=Point(x+1,z);var r=Point(x,z+1);var t=Point(x+1,z+1);
            a=new Triangle{a=p,b=r,c=q};b=new Triangle{a=q,b=r,c=t};
        }
        internal IEnumerable<Triangle> Triangles()
        {
            for(int z=0;z<cells;z++)for(int x=0;x<cells;x++)
            {
                if(!Solid(x,z))continue;
                Cell(x,z,out var a,out var b);yield return a;yield return b;
            }
        }
        // Source analysis only needs area, slope extrema and the bounds of accepted
        // triangles. Scan the immutable snapshot directly instead of yielding two
        // Triangle structs per cell and expanding a Bounds six times per cell.
        struct AreaSummary
        {
            internal double area;
            internal float minUp;
            internal Vector3 lo,hi;
            internal bool hasBounds;
            internal void Include(Vector3 p)
            {
                if(!hasBounds){lo=hi=p;hasBounds=true;return;}
                lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);
            }
            internal void Add(float mag,float up)
            {
                area+=(double)mag*.5;minUp=Mathf.Min(minUp,up/mag);
            }
        }
        internal void Analyze(GrassSourceAnalysis result,float slope,bool allowParallel=true)
        {
            // Cache world coordinates, not idealized grid deltas: float rounding
            // at large world offsets must agree with Point() and the rasterizer.
            var xs=new float[cells+1];var zs=new float[cells+1];
            var hx=new int[cells];var hz=new int[cells];
            int hw=holes.GetLength(1),hh=holes.GetLength(0);
            for(int i=0;i<=cells;i++)
            {
                xs[i]=origin.x+i*dx;zs[i]=origin.z+i*dz;
                if(i<cells){hx[i]=Mathf.Min(hw-1,i*hw/cells);hz[i]=Mathf.Min(hh-1,i*hh/cells);}
            }
            // Fixed row bands make the reduction independent of worker scheduling.
            // Only managed arrays and numerical value types are touched by workers.
            const int rowsPerBand=32;
            var bands=new AreaSummary[(cells+rowsPerBand-1)/rowsPerBand];
            void Scan(int band)
            {
                var summary=new AreaSummary{minUp=1};
                int begin=band*rowsPerBand,end=Math.Min(cells,begin+rowsPerBand);
                var lower=new float[cells+1];var upper=new float[cells+1];
                void ReadRow(int z,float[] row)
                {for(int x=0;x<=cells;x++)row[x]=origin.y+heights[z,x]*size.y;}
                ReadRow(begin,lower);
                for(int z=begin;z<end;z++)
                {
                    ReadRow(z+1,upper);
                    for(int x=0;x<cells;x++)
                    {
                        if(!holes[hz[z],hx[x]])continue;
                        var p=new Vector3(xs[x],lower[x],zs[z]);
                        var q=new Vector3(xs[x+1],lower[x+1],zs[z]);
                        var r=new Vector3(xs[x],upper[x],zs[z+1]);
                        var t=new Vector3(xs[x+1],upper[x+1],zs[z+1]);
                        var cross=Vector3.Cross(r-p,q-p);float mag=cross.magnitude;
                        bool first=SilkyGrassBaker.AcceptTriangle(cross,mag,false,slope);
                        if(first)summary.Add(mag,cross.y);
                        // Horizontal cells have identical crosses for both faces.
                        // Reuse the first slope test and magnitude on flat ground.
                        bool second=first;
                        if(p.y!=q.y || p.y!=r.y || p.y!=t.y)
                        {cross=Vector3.Cross(r-q,t-q);mag=cross.magnitude;second=SilkyGrassBaker.AcceptTriangle(cross,mag,false,slope);}
                        if(second)summary.Add(mag,cross.y);
                        if(first || second){summary.Include(q);summary.Include(r);}
                        if(first)summary.Include(p);
                        if(second)summary.Include(t);
                    }
                    var swap=lower;lower=upper;upper=swap;
                }
                bands[band]=summary;
            }
            int workers=allowParallel && cells>=512?Math.Min(8,Math.Max(1,Environment.ProcessorCount-1)):1;
            if(workers>1)Parallel.For(0,bands.Length,new ParallelOptions{MaxDegreeOfParallelism=workers},Scan);
            else for(int i=0;i<bands.Length;i++)Scan(i);
            // Commit summaries on the editor thread. No changes to the fingerprint
            // stream, terrain traversal used by placement, or raster sample positions.
            var total=new AreaSummary{minUp=1};
            foreach(var band in bands)
            {
                if(!band.hasBounds)continue;
                total.area+=band.area;total.minUp=Mathf.Min(total.minUp,band.minUp);
                total.Include(band.lo);total.Include(band.hi);
            }
            if(total.hasBounds)result.AddTerrainSummary(total.area,total.minUp,total.lo,total.hi);
        }
        // A field samples texel centres only. Avoid constructing heightmap triangles
        // whose XZ cell contains none of them. Test the same centre/bounds math
        // as Raster, including cells touching shared edges; retain row-major order.
        internal static int[] FieldAxis(float origin,float step,int cells,float gridOrigin,float resolution,int count)
        {
            var result=new List<int>();
            for(int i=0;i<cells;i++)
            {
                float lo=origin+i*step,hi=origin+(i+1)*step;
                int first=Mathf.Max(0,Mathf.CeilToInt((lo-gridOrigin)/resolution-.5f));
                int last=Mathf.Min(count-1,Mathf.FloorToInt((hi-gridOrigin)/resolution-.5f));
                if(first<=last)result.Add(i);
            }
            return result.ToArray();
        }
        internal IEnumerable<Triangle> FieldTriangles(Vector2 gridOrigin,float resolution,int width,int height)
        {
            var xs=FieldAxis(origin.x,dx,cells,gridOrigin.x,resolution,width);
            var zs=FieldAxis(origin.z,dz,cells,gridOrigin.y,resolution,height);
            foreach(int z in zs)foreach(int x in xs)
            {
                if(!Solid(x,z))continue;
                Cell(x,z,out var a,out var b);yield return a;yield return b;
            }
        }
        // Invert the same inclusive raster bounds used by FieldTriangles. A
        // sample on a shared edge can belong to two cells on either axis. Keep
        // both in source order so holes, slope rejection and diagonal ties agree.
        internal static Vector2Int[] FieldAxisSpans(float origin,float step,int cells,float gridOrigin,
            float resolution,int start,int count)
        {
            if(resolution<step)return null; // dense sampling benefits from the triangle traversal
            var spans=new Vector2Int[count]; // one-based start and inclusive end; zero means absent
            for(int i=0;i<cells;i++)
            {
                float lo=origin+i*step,hi=origin+(i+1)*step;
                int first=Mathf.Max(start,Mathf.CeilToInt((lo-gridOrigin)/resolution-.5f));
                int last=Mathf.Min(start+count-1,Mathf.FloorToInt((hi-gridOrigin)/resolution-.5f));
                for(int j=first;j<=last;j++)
                {
                    ref var span=ref spans[j-start];
                    if(span.x==0)span=new Vector2Int(i+1,i+1);
                    else if(span.y==i && span.x==i)span.y=i+1;
                    else return null; // collapsed or ambiguous grid at extreme coordinates
                }
            }
            return spans;
        }
        internal bool TryFieldAxes(GrassSurfaceField.Plan plan,FieldHeightGrid grid,out Vector2Int[] xs,out Vector2Int[] zs)
        {
            xs=FieldAxisSpans(origin.x,dx,cells,plan.origin.x,plan.resolution,grid.x,grid.width);
            zs=FieldAxisSpans(origin.z,dz,cells,plan.origin.y,plan.resolution,grid.z,grid.height);
            return xs!=null && zs!=null;
        }
        // One sample, at most four cells and two faces per cell. Match the
        // original barycentric test before calculating the normal of a face.
        // No native TerrainData calls; safe on snapshot workers.
        internal int FieldFaces(Vector2Int xs,Vector2Int zs,float px,float pz,float slope,Vector3[] faces,int offset)
        {
            if(xs.x==0 || zs.x==0)return 0;
            int count=0;
            void Add(Triangle tri)
            {
                var a=tri.a;var b=tri.b;var c=tri.c;
                float inv=1/((b.x-a.x)*(c.z-a.z)-(b.z-a.z)*(c.x-a.x));
                float sx=px-a.x,sz=pz-a.z;
                float u=(sx*(c.z-a.z)-sz*(c.x-a.x))*inv,v=((b.x-a.x)*sz-(b.z-a.z)*sx)*inv;
                if(u< -1e-5f || v< -1e-5f || u+v>1.00001f)return;
                var cross=tri.Cross;float mag=cross.magnitude;
                if(SilkyGrassBaker.AcceptTriangle(cross,mag,false,slope))faces[offset+count++]=cross/mag;
            }
            for(int z=zs.x-1;z<zs.y;z++)for(int x=xs.x-1;x<xs.y;x++)
            {
                if(!Solid(x,z))continue;
                Cell(x,z,out var a,out var b);Add(a);Add(b);
            }
            return count;
        }
        internal Vector2 UV(Vector3 p) => new Vector2(Mathf.Clamp01((p.x-origin.x)/size.x),Mathf.Clamp01((p.z-origin.z)/size.z));
        internal float Height(Vector2 uv) => origin.y+data.GetInterpolatedHeight(uv.x,uv.y);
        internal Vector3 Normal(Vector2 uv) => data.GetInterpolatedNormal(uv.x,uv.y);
        // Bulk native height queries keep Unity's interpolation, but amortize the
        // managed/native transition. Restrict the extra staging to ordinary sized
        // fields and use scalar queries for any cells outside the captured rectangle.
        internal sealed class FieldHeightGrid
        {
            internal readonly int x,z,width,height;
            readonly float[,] values;
            readonly float baseY;
            internal FieldHeightGrid(int x,int z,int width,int height,float[,] values,float baseY)
            {this.x=x;this.z=z;this.width=width;this.height=height;this.values=values;this.baseY=baseY;}
            internal bool Flat=>values==null;
            internal int Count=>width*height;
            internal bool TryHeight(int ix,int iz,out float y)
            {
                ix-=x;iz-=z;
                if(ix<0 || iz<0 || ix>=width || iz>=height){y=0;return false;}
                y=Flat?baseY:baseY+values[iz,ix];return true;
            }
        }
        internal FieldHeightGrid CaptureFieldHeights(GrassSurfaceField.Plan plan)
        {
            float r=plan.resolution;var o=plan.origin;
            int x0=Mathf.Max(0,Mathf.CeilToInt((origin.x-o.x)/r-.5f));
            int x1=Mathf.Min(plan.width-1,Mathf.FloorToInt((origin.x+cells*dx-o.x)/r-.5f));
            int z0=Mathf.Max(0,Mathf.CeilToInt((origin.z-o.y)/r-.5f));
            int z1=Mathf.Min(plan.height-1,Mathf.FloorToInt((origin.z+cells*dz-o.y)/r-.5f));
            int w=x1-x0+1,h=z1-z0+1;
            if(w<=0 || h<=0 || (long)w*h<65536 || (long)w*h>GrassSurfaceField.AutoTargetSamples)return null;
            // Flat lawns need neither a native grid nor a per-sample normal.
            // Use a native scalar height once, rather than assuming that the
            // normalized snapshot and interpolated height have identical rounding.
            if(AllHeightsEqual())return new FieldHeightGrid(x0,z0,w,h,null,Height(Vector2.zero));
            // UV() clamps the original scalar queries. Compute normalized grid
            // coordinates from the unclamped base, so edge clamping never shifts
            // the rest of the query grid. At extreme world offsets, keep scalar.
            float u=(o.x+(x0+.5f)*r-origin.x)/size.x,v=(o.y+(z0+.5f)*r-origin.z)/size.z;
            float du=r/size.x,dv=r/size.z;
            // Check every coordinate on each axis (not every 2D sample) before
            // allocating the native grid. This catches cancellation at large
            // world coordinates without increasing work with the grid area.
            for(int i=0;i<w;i++)
            {
                float actual=Mathf.Clamp01((o.x+(x0+i+.5f)*r-origin.x)/size.x);
                if(Mathf.Abs(Mathf.Clamp01(u+i*du)-actual)*size.x>.001f)return null;
            }
            for(int j=0;j<h;j++)
            {
                float actual=Mathf.Clamp01((o.y+(z0+j+.5f)*r-origin.z)/size.z);
                if(Mathf.Abs(Mathf.Clamp01(v+j*dv)-actual)*size.z>.001f)return null;
            }
            var values=data.GetInterpolatedHeights(u,v,w,h,du,dv);
            var grid=new FieldHeightGrid(x0,z0,w,h,values,origin.y);
            // Sanity check the native bulk/scalar convention and floating-point
            // coordinate drift on this terrain. This is not a global error bound.
            for(int j=0;j<=4;j++)for(int i=0;i<=4;i++)
            {
                int x=x0+(w-1)*i/4,z=z0+(h-1)*j/4;
                var uv=UV(new Vector3(o.x+(x+.5f)*r,0,o.y+(z+.5f)*r));
                grid.TryHeight(x,z,out float height);
                if(Mathf.Abs(height-Height(uv))>.01f)return null;
            }
            return grid;
        }
        internal bool AllHeightsEqual()
        {
            float h=heights[0,0];
            foreach(float y in heights)if(y!=h)return false;
            return true;
        }
        // A constant interior 4x4 stencil contains the neighbourhoods of all
        // four surrounding height vertices. Their interpolated normal is up.
        // Leave terrain edges and every varying stencil to Unity's native API.
        internal bool FlatNormalAt(Vector2 uv)
        {
            int x=Mathf.FloorToInt(uv.x*cells),z=Mathf.FloorToInt(uv.y*cells);
            if(x<1 || z<1 || x+2>cells || z+2>cells)return false;
            float h=heights[z,x];
            for(int j=z-1;j<=z+2;j++)for(int i=x-1;i<=x+2;i++)if(heights[j,i]!=h)return false;
            return true;
        }
        // Every layer uses the same control-map footprint. Compute bilinear
        // coordinates once per sample instead of repeating them for every layer.
        struct ControlSample
        {
            internal int x0,z0,x1,z1;
            internal float tx,tz;
        }
        ControlSample ControlAt(Vector2 uv)
        {
            if(alpha==null)return default;
            int w=alpha.GetLength(1),h=alpha.GetLength(0);
            // Built-in TerrainSplatmapCommon samples the first and last control
            // texel centres at the terrain edges (uv*(size-1)+.5 in texture space).
            float x=Mathf.Clamp01(uv.x)*(w-1),z=Mathf.Clamp01(uv.y)*(h-1);
            int x0=Mathf.FloorToInt(x),z0=Mathf.FloorToInt(z);
            return new ControlSample{x0=x0,z0=z0,x1=Mathf.Min(x0+1,w-1),z1=Mathf.Min(z0+1,h-1),tx=x-x0,tz=z-z0};
        }
        float Weight(ControlSample q,int i)
        {
            if(alpha==null || i>=alpha.GetLength(2))return 0;
            return Mathf.Lerp(Mathf.Lerp(alpha[q.z0,q.x0,i],alpha[q.z0,q.x1,i],q.tx),Mathf.Lerp(alpha[q.z1,q.x0,i],alpha[q.z1,q.x1,i],q.tx),q.tz);
        }
        internal float Density(Vector2 uv)
        {
            if(!filterLayers)return 1;
            var q=ControlAt(uv);
            float weight=0;for(int i=0;i<allowed.Length;i++)if(allowed[i])weight+=Weight(q,i);
            return Mathf.Clamp01(weight);
        }
        internal Color32 ColorAt(Vector2 uv)
        {
            Color fallback=fallbackColor;
            if(images==null)return (Color32)new Color(fallback.r,fallback.g,fallback.b,1);
            Color color=Color.clear;float total=0;var q=ControlAt(uv);
            // All arrays were captured on the editor thread by PrepareColors.
            // Sampling this immutable snapshot is safe in field workers.
            for(int i=0;i<images.Length;i++)
            {
                float w=Weight(q,i);if(w<=0)continue;
                Color c=fallback;
                if(images[i]!=null)
                {
                    var tile=tiles[i];var offset=offsets[i];
                    c=images[i].Sample(new Vector2((uv.x*size.x+offset.x)/Mathf.Max(.0001f,tile.x),(uv.y*size.z+offset.y)/Mathf.Max(.0001f,tile.y)));
                    var lo=remapMin[i];var hi=remapMax[i];
                    c=new Color(Mathf.LerpUnclamped(lo.x,hi.x,c.r),Mathf.LerpUnclamped(lo.y,hi.y,c.g),Mathf.LerpUnclamped(lo.z,hi.z,c.b),1);
                }
                color+=c*w;total+=w;
            }
            if(total>0)color/=total;else color=fallback;color.a=1;return (Color32)color;
        }
        static void WriteFloats(BinaryWriter w,Array values)
        {
            // BinaryWriter writes little-endian IEEE float32. Bulk copy gives
            // identical fingerprint bytes on the supported little-endian editor.
            if(!BitConverter.IsLittleEndian){foreach(float value in values)w.Write(value);return;}
            int bytes=Buffer.ByteLength(values);var chunk=new byte[Math.Min(65536,Math.Max(1,bytes))];
            for(int at=0;at<bytes;at+=chunk.Length)
            {int n=Math.Min(chunk.Length,bytes-at);Buffer.BlockCopy(values,at,chunk,0,n);w.Write(chunk,0,n);}
        }
        internal void WriteFingerprint(BinaryWriter w,Action<BinaryWriter,Texture2D> writeTexture)
        {
            w.Write(origin.x);w.Write(origin.y);w.Write(origin.z);w.Write(size.x);w.Write(size.y);w.Write(size.z);w.Write(cells);
            WriteFloats(w,heights);w.Write(holes.GetLength(0));w.Write(holes.GetLength(1));
            var holeBytes=new byte[Math.Min(65536,Math.Max(1,holes.Length))];int used=0;
            foreach(bool solid in holes){holeBytes[used++]=solid?(byte)1:(byte)0;if(used==holeBytes.Length){w.Write(holeBytes,0,used);used=0;}}
            if(used>0)w.Write(holeBytes,0,used);
            w.Write(Material?Material.name:"");w.Write(settings.terrainLayerFilter??"");
            w.Write(layers.Length);
            foreach(var l in layers)
            {
                w.Write(l?l.name:"");if(!l)continue;
                if(!settings.inheritGroundColor || !settings.sampleAlbedoTexture)continue;
                w.Write(l.tileSize.x);w.Write(l.tileSize.y);w.Write(l.tileOffset.x);w.Write(l.tileOffset.y);
                for(int i=0;i<4;i++){w.Write(l.diffuseRemapMin[i]);w.Write(l.diffuseRemapMax[i]);}
                w.Write(l.diffuseTexture!=null);if(l.diffuseTexture)writeTexture(w,l.diffuseTexture);
            }
            w.Write(alpha!=null);if(alpha!=null){for(int i=0;i<3;i++)w.Write(alpha.GetLength(i));WriteFloats(w,alpha);}
        }
        // Traverse only grid cells touched by the ray, not a million-triangle BVH.
        internal bool Hit(Ray ray,float slope,ref float limit,ref Vector3 normal)
        {
            var bounds=Bounds;bounds.Expand(.0002f);
            if(!bounds.IntersectRay(ray,out float enter) || enter>=limit)return false;
            float t=Mathf.Max(0,enter);var p=ray.GetPoint(t)-origin;
            int x=Mathf.Clamp(Mathf.FloorToInt(p.x/dx),0,cells-1),z=Mathf.Clamp(Mathf.FloorToInt(p.z/dz),0,cells-1);
            int sx=Math.Sign(ray.direction.x),sz=Math.Sign(ray.direction.z);
            float tx=sx==0?float.PositiveInfinity:(origin.x+(sx>0?x+1:x)*dx-ray.origin.x)/ray.direction.x;
            float tz=sz==0?float.PositiveInfinity:(origin.z+(sz>0?z+1:z)*dz-ray.origin.z)/ray.direction.z;
            float stepx=sx==0?float.PositiveInfinity:dx/Mathf.Abs(ray.direction.x),stepz=sz==0?float.PositiveInfinity:dz/Mathf.Abs(ray.direction.z);
            bool hit=false;
            while(x>=0 && x<cells && z>=0 && z<cells && t<=limit)
            {
                if(Solid(x,z))
                {
                    Cell(x,z,out var a,out var b);
                    hit|=HitTriangle(a,ray,slope,ref limit,ref normal);
                    hit|=HitTriangle(b,ray,slope,ref limit,ref normal);
                }
                if(float.IsInfinity(tx)&&float.IsInfinity(tz))break;
                if(tx<tz){t=tx;tx+=stepx;x+=sx;}else{t=tz;tz+=stepz;z+=sz;}
            }
            return hit;
        }
        bool HitTriangle(Triangle tri,Ray ray,float slope,ref float limit,ref Vector3 normal)
        {
            var e=tri.b-tri.a;var f=tri.c-tri.a;var cross=tri.Cross;float mag=cross.magnitude;
            if(!SilkyGrassBaker.AcceptTriangle(cross,mag,false,slope))return false;
            var p=Vector3.Cross(ray.direction,f);float det=Vector3.Dot(e,p);if(Mathf.Abs(det)<1e-9f)return false;
            float inv=1/det;var a=ray.origin-tri.a;float u=Vector3.Dot(a,p)*inv;if(u<0||u>1)return false;
            var q=Vector3.Cross(a,e);float v=Vector3.Dot(ray.direction,q)*inv;if(v<0||u+v>1)return false;
            float d=Vector3.Dot(f,q)*inv;if(d<0||d>=limit)return false;
            var uv=UV(ray.GetPoint(d));if(Density(uv)<=0)return false;
            limit=d;normal=cross/mag;return true;
        }
    }
}
