using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace WorldGrass.Editor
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
        readonly bool inheritReflectance;
        internal bool InheritsReflectance=>inheritReflectance;
        readonly GrassSurfaceSampler.Image[] images;
        readonly GrassSettings settings;
        internal Material Material => terrain.materialTemplate;
        internal Bounds Bounds => new Bounds(origin+size*.5f,size);
        internal struct Triangle
        {
            internal Vector3 a,b,c;
            internal Vector3 Cross => Vector3.Cross(b-a,c-a);
        }
        internal GrassTerrainSource(Terrain terrain,GrassSettings s,GrassSurfaceSampler sampler=null,bool readColorLayers=true,bool readReflectance=true)
        {
            this.terrain=terrain;settings=s;data=terrain.terrainData;origin=terrain.GetPosition();size=data.size;
            cells=data.heightmapResolution-1;
            if(cells<1 || !(size.x>0 && size.z>0))throw new InvalidOperationException("Invalid terrain heightfield: "+terrain.name);
            dx=size.x/cells;dz=size.z/cells;
            heights=data.GetHeights(0,0,cells+1,cells+1);
            int hr=data.holesResolution;holes=data.GetHoles(0,0,hr,hr);
            if(s.aggregateLOD && !string.IsNullOrWhiteSpace(s.terrainLayerFilter))throw new InvalidOperationException("Disable distant canopy when filtering terrain layers; footprints can bridge gaps.");
            if(s.maskSource==GrassMaskSource.VertexColors)throw new InvalidOperationException("Terrain has no vertex colours. Use a texture mask or painted density: "+terrain.name);
            layers=data.terrainLayers??Array.Empty<TerrainLayer>();
            filterLayers=!string.IsNullOrWhiteSpace(s.terrainLayerFilter);
            inheritReflectance=readColorLayers&&readReflectance&&s.inheritGroundColor&&GrassGroundReflectance.TerrainSupported(Material)&&layers.Any(GrassGroundReflectance.LayerSupported);
            allowed=layers.Select(l=>l && WorldGrassBaker.Matches(s.terrainLayerFilter,l.name)).ToArray();
            if(layers.Length>0 && (filterLayers || inheritReflectance || (readColorLayers && s.inheritGroundColor && s.sampleAlbedoTexture)))
                alpha=data.GetAlphamaps(0,0,data.alphamapWidth,data.alphamapHeight);
            if(sampler!=null && s.inheritGroundColor && s.sampleAlbedoTexture)
                images=layers.Select(l=>l && l.diffuseTexture?sampler.Snapshot(l.diffuseTexture):null).ToArray();
        }
        internal bool Eligible(GrassSettings s) => WorldGrassBaker.MaterialAllowed(WorldGrassBaker.MaterialTokens(s.materialFilter),Material) &&
            (s.defaultSpeciesWeight>0 || (s.species??Array.Empty<GrassSpecies>()).Any(p=>p!=null && p.weight>0 && WorldGrassBaker.Matches(p.materialFilter,Material?Material.name:""))) &&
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
        internal Vector2 UV(Vector3 p) => new Vector2(Mathf.Clamp01((p.x-origin.x)/size.x),Mathf.Clamp01((p.z-origin.z)/size.z));
        internal float Height(Vector2 uv) => origin.y+data.GetInterpolatedHeight(uv.x,uv.y);
        internal Vector3 Normal(Vector2 uv) => data.GetInterpolatedNormal(uv.x,uv.y);
        float Weight(Vector2 uv,int i)
        {
            if(alpha==null || i>=alpha.GetLength(2))return 0;
            int w=alpha.GetLength(1),h=alpha.GetLength(0);
            float x=Mathf.Clamp(uv.x*w-.5f,0,w-1),z=Mathf.Clamp(uv.y*h-.5f,0,h-1);
            int x0=Mathf.FloorToInt(x),z0=Mathf.FloorToInt(z),x1=Mathf.Min(x0+1,w-1),z1=Mathf.Min(z0+1,h-1);
            return Mathf.Lerp(Mathf.Lerp(alpha[z0,x0,i],alpha[z0,x1,i],x-x0),Mathf.Lerp(alpha[z1,x0,i],alpha[z1,x1,i],x-x0),z-z0);
        }
        internal float Density(Vector2 uv)
        {
            if(!filterLayers)return 1;
            float weight=0;for(int i=0;i<allowed.Length;i++)if(allowed[i])weight+=Weight(uv,i);
            return Mathf.Clamp01(weight);
        }
        internal byte ReflectanceAt(Vector2 uv)
        {
            if(!inheritReflectance)return 0;
            float rough=0,total=0,unknown=0;
            for(int i=0;i<layers.Length;i++)
            {
                float weight=Weight(uv,i);if(weight<=0)continue;
                if(!GrassGroundReflectance.LayerSupported(layers[i])){unknown+=weight;continue;}
                rough+=weight*(1-Mathf.Clamp01(layers[i].smoothness));total+=weight;
            }
            // Don't extrapolate a small known contribution over an unknown layer.
            return total>0 && unknown<.01f?GrassGroundReflectance.Encode(rough/total):(byte)0;
        }
        internal Color32 ColorAt(Vector2 uv)
        {
            Color fallback=GrassSurfaceSampler.WorkingColor(settings.rootColor);
            if(images==null)return (Color32)new Color(fallback.r,fallback.g,fallback.b,1);
            Color color=Color.clear;float total=0;
            for(int i=0;i<layers.Length;i++)
            {
                float w=Weight(uv,i);if(w<=0)continue;
                var l=layers[i];Color c=fallback;
                if(l && images[i]!=null)
                {
                    var tile=l.tileSize;var offset=l.tileOffset;
                    c=images[i].Sample(new Vector2((uv.x*size.x+offset.x)/Mathf.Max(.0001f,tile.x),(uv.y*size.z+offset.y)/Mathf.Max(.0001f,tile.y)));
                    var lo=l.diffuseRemapMin;var hi=l.diffuseRemapMax;
                    c=new Color(Mathf.LerpUnclamped(lo.x,hi.x,c.r),Mathf.LerpUnclamped(lo.y,hi.y,c.g),Mathf.LerpUnclamped(lo.z,hi.z,c.b),1);
                }
                color+=c*w;total+=w;
            }
            if(total>0)color/=total;else color=fallback;color.a=1;return (Color32)color;
        }
        internal void WriteFingerprint(BinaryWriter w,Action<BinaryWriter,Texture2D> writeTexture)
        {
            w.Write(origin.x);w.Write(origin.y);w.Write(origin.z);w.Write(size.x);w.Write(size.y);w.Write(size.z);w.Write(cells);
            foreach(float h in heights)w.Write(h);w.Write(holes.GetLength(0));w.Write(holes.GetLength(1));foreach(bool solid in holes)w.Write(solid);
            w.Write(Material?Material.name:"");w.Write(settings.terrainLayerFilter??"");
            w.Write(inheritReflectance);w.Write(layers.Length);
            foreach(var l in layers)
            {
                w.Write(l?l.name:"");if(!l)continue;
                w.Write(GrassGroundReflectance.LayerSupported(l));w.Write(l.smoothness);w.Write(l.metallic);
                if(!settings.inheritGroundColor || !settings.sampleAlbedoTexture)continue;
                w.Write(l.tileSize.x);w.Write(l.tileSize.y);w.Write(l.tileOffset.x);w.Write(l.tileOffset.y);
                for(int i=0;i<4;i++){w.Write(l.diffuseRemapMin[i]);w.Write(l.diffuseRemapMax[i]);}
                w.Write(l.diffuseTexture!=null);if(l.diffuseTexture)writeTexture(w,l.diffuseTexture);
            }
            w.Write(alpha!=null);if(alpha!=null){for(int i=0;i<3;i++)w.Write(alpha.GetLength(i));foreach(float a in alpha)w.Write(a);}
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
            if(!WorldGrassBaker.AcceptTriangle(cross,mag,false,slope))return false;
            var p=Vector3.Cross(ray.direction,f);float det=Vector3.Dot(e,p);if(Mathf.Abs(det)<1e-9f)return false;
            float inv=1/det;var a=ray.origin-tri.a;float u=Vector3.Dot(a,p)*inv;if(u<0||u>1)return false;
            var q=Vector3.Cross(a,e);float v=Vector3.Dot(ray.direction,q)*inv;if(v<0||u+v>1)return false;
            float d=Vector3.Dot(f,q)*inv;if(d<0||d>=limit)return false;
            var uv=UV(ray.GetPoint(d));if(Density(uv)<=0)return false;
            limit=d;normal=cross/mag;return true;
        }
    }
}
