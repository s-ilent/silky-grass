using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
            if(cells<1 || !(size.x>0 && size.z>0))throw new InvalidOperationException("Invalid terrain heightfield: "+terrain.name);
            dx=size.x/cells;dz=size.z/cells;
            heights=data.GetHeights(0,0,cells+1,cells+1);
            int hr=data.holesResolution;holes=data.GetHoles(0,0,hr,hr);
            if(s.aggregateLOD && !string.IsNullOrWhiteSpace(s.terrainLayerFilter))throw new InvalidOperationException("Disable distant canopy when filtering terrain layers; footprints can bridge gaps.");
            if(s.maskSource==GrassMaskSource.VertexColors)throw new InvalidOperationException("Terrain has no vertex colours. Use a texture mask or painted density: "+terrain.name);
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
        internal Vector2 UV(Vector3 p) => new Vector2(Mathf.Clamp01((p.x-origin.x)/size.x),Mathf.Clamp01((p.z-origin.z)/size.z));
        internal float Height(Vector2 uv) => origin.y+data.GetInterpolatedHeight(uv.x,uv.y);
        internal Vector3 Normal(Vector2 uv) => data.GetInterpolatedNormal(uv.x,uv.y);
        float Weight(Vector2 uv,int i)
        {
            if(alpha==null || i>=alpha.GetLength(2))return 0;
            int w=alpha.GetLength(1),h=alpha.GetLength(0);
            // Built-in TerrainSplatmapCommon samples the first and last control
            // texel centres at the terrain edges (uv*(size-1)+.5 in texture space).
            float x=Mathf.Clamp01(uv.x)*(w-1),z=Mathf.Clamp01(uv.y)*(h-1);
            int x0=Mathf.FloorToInt(x),z0=Mathf.FloorToInt(z),x1=Mathf.Min(x0+1,w-1),z1=Mathf.Min(z0+1,h-1);
            return Mathf.Lerp(Mathf.Lerp(alpha[z0,x0,i],alpha[z0,x1,i],x-x0),Mathf.Lerp(alpha[z1,x0,i],alpha[z1,x1,i],x-x0),z-z0);
        }
        internal float Density(Vector2 uv)
        {
            if(!filterLayers)return 1;
            float weight=0;for(int i=0;i<allowed.Length;i++)if(allowed[i])weight+=Weight(uv,i);
            return Mathf.Clamp01(weight);
        }
        internal Color32 ColorAt(Vector2 uv)
        {
            Color fallback=fallbackColor;
            if(images==null)return (Color32)new Color(fallback.r,fallback.g,fallback.b,1);
            Color color=Color.clear;float total=0;
            for(int i=0;i<layers.Length;i++)
            {
                float w=Weight(uv,i);if(w<=0)continue;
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
