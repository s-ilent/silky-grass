using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace WorldGrass.Editor
{
    // One shared surface record per planting triangle, a compact profile descriptor,
    // and one work reference per
    // aligned 16/64/256 candidate ranks. A tile header addresses a contiguous list.
    // No world-sized arrays of roots, CPU updates or Udon are involved.
    internal sealed class GrassTrianglePlacement
    {
        internal const float TileSize=4;
        internal const int RecordTexels=4;
        internal const int RegionTiles=256;
        internal const int MaxExactIndex=1<<24;
        internal static bool IsMaterial(Material m)=>m && m.shader && m.shader.name.StartsWith("World Grass/Opaque Triangle Records",StringComparison.Ordinal);
        internal static string Unsupported(GrassSettings s)
        {
            if(s.backends!=GrassBackend.Camera)return "Triangle placement requires the Camera rendering method.";
            if(s.aggregateLOD)return "Triangle placement does not yet support the experimental distant canopy.";
            if(s.bakeWindExposure)return "Triangle placement does not yet support baked wind shelter.";
            return null;
        }
        internal struct Work { internal int triangle,first; }
        internal sealed class Bucket
        {
            internal int profile,capacity;
            internal Vector2Int region;
            internal readonly Dictionary<Vector2Int,List<Work>> tiles=new Dictionary<Vector2Int,List<Work>>();
        }
        internal sealed class PackedBucket
        {
            internal int profile,capacity,peak,width,height;
            internal Vector2Int origin;
            internal Color[] headers,works;
        }
        readonly GrassSettings s;
        readonly GrassSpecies[] profiles;
        readonly GrassSurfaceSampler sampler;
        readonly GrassPlacementMask placement;
        readonly Action<string,float> progress;
        readonly Dictionary<(int,int,Vector2Int),Bucket> buckets=new Dictionary<(int,int,Vector2Int),Bucket>();
        readonly List<Color> records=new List<Color>();
        readonly List<Color> speciesRecords=new List<Color>();
        List<Color> bakedLight;
        internal sealed class PackedRecords
        {
            internal Color[] records,bakedLight;
            internal int triangleCount,speciesOffset;
        }
        internal double expectedRoots;
        internal long workCount;
        internal int TriangleCount=>records.Count/RecordTexels;
        internal int ProfileRecordCount=>speciesRecords.Count;
        int visited;
        uint ordinal;
        internal GrassTrianglePlacement(GrassSettings settings,GrassSpecies[] profiles,GrassSurfaceSampler sampler,GrassPlacementMask placement,Action<string,float> progress)
        {s=settings;this.profiles=profiles;this.sampler=sampler;this.placement=placement;this.progress=progress;}
        static uint Hash(uint x){unchecked{x^=x>>16;x*=0x7feb352du;x^=x>>15;x*=0x846ca68bu;return x^(x>>16);}}
        static double Rand(uint x)=>(Hash(x)&0xffffffu)/16777216.0;
        static int Tile(float x)=>Mathf.FloorToInt(x/TileSize);
        static int Region(int x)=>(int)Math.Floor(x/(double)RegionTiles);
        struct Sample {internal Vector3 normal;internal Color32 color;internal Color mask;internal float density;internal Color bakedLight;}
        float[] Shares(Material material)
        {
            var shares=new float[profiles.Length];double total=0;
            for(int i=0;i<shares.Length;i++)if(WorldGrassBaker.Matches(profiles[i].materialFilter,material?material.name:"")){shares[i]=profiles[i].weight;total+=shares[i];}
            if(total>0)for(int i=0;i<shares.Length;i++)shares[i]=(float)(shares[i]/(s.independentSpeciesDensities?s.TotalWeight:total));
            return shares;
        }
        // Split in barycentric space. Long triangles cannot own work outside the
        // conservative one-tile apron. Masked triangles use a finer surface sample.
        void Emit(Vector3 a,Vector3 b,Vector3 c,Vector3 face,float[] shares,Func<Vector3,Vector2,Sample> evaluate,float detail)
        {
            void Subdivide(Vector3 p,Vector3 q,Vector3 r,Vector2 u,Vector2 v,Vector2 w,int depth)
            {
                float pq=(p-q).sqrMagnitude,qr=(q-r).sqrMagnitude,rp=(r-p).sqrMagnitude;
                float longest=Mathf.Max(pq,Mathf.Max(qr,rp));
                float localDetail=longest>.25f && placement.ModelMayOverlap(p,q,r)?Mathf.Min(detail,.5f):detail;
                localDetail=placement.SpeciesDetail(profiles,p,q,r,localDetail);
                if(longest>localDetail*localDetail && depth<32)
                {
                    if(pq>=qr && pq>=rp){var m=(p+q)*.5f;var t=(u+v)*.5f;Subdivide(p,m,r,u,t,w,depth+1);Subdivide(m,q,r,t,v,w,depth+1);}
                    else if(qr>=rp){var m=(q+r)*.5f;var t=(v+w)*.5f;Subdivide(p,q,m,u,v,t,depth+1);Subdivide(p,m,r,u,t,w,depth+1);}
                    else{var m=(r+p)*.5f;var t=(w+u)*.5f;Subdivide(p,q,m,u,v,t,depth+1);Subdivide(m,q,r,t,v,w,depth+1);}
                    return;
                }
                if(longest>TileSize*TileSize)throw new InvalidOperationException("Triangle subdivision exceeded coordinate precision.");
                if((++visited&65535)==0)progress?.Invoke("Preparing procedural planting triangles",.4f);
                Vector3 center=(p+q+r)/3;var sample=evaluate(center,(u+v+w)/3);
                double area=Vector3.Cross(q-p,r-p).magnitude*.5;
                double density=placement.Density(center,sample.mask)*sample.density;
                if(area<=0 || density<=0)return;
                var tile=new Vector2Int(Tile(center.x),Tile(center.z));
                var region=new Vector2Int(Region(tile.x),Region(tile.y));
                var normal=GrassSurfaceSampler.EncodeNormal(sample.normal);
                int height=Mathf.Clamp(Mathf.RoundToInt(placement.HeightScale(sample.mask)*255),0,255);
                int orientation=s.clumpOrientation>0?WorldGrassBaker.Orientation(center,s.clumpSize,s.seed,1,0):0;
                int geometryId=-1;
                for(int pi=0;pi<shares.Length;pi++)
                {
                    if(shares[pi]<=0)continue;
                    uint seed=Hash(unchecked(++ordinal*0x9e3779b9u^(uint)s.seed^(uint)pi*0x85ebca6bu));
                    double count=area*s.TotalDensity*density*shares[pi]*placement.SpeciesDensity(profiles[pi],center);
                    if(count>=MaxExactIndex-16)throw new InvalidOperationException("Planting density exceeds triangle rank precision. Reduce density.");
                    int n=(int)Math.Floor(count);if(Rand(seed)<count-n)n++;
                    if(n==0)continue;
                    int phase=(int)(Hash(seed^0x2bba5c41u)&15u),end=n+phase,id=ProfileRecordCount;
                    if(id>=MaxExactIndex)throw new InvalidOperationException("Triangle profile index capacity exceeded.");
                    if(geometryId<0)
                    {
                        geometryId=TriangleCount;
                        if(records.Count>MaxExactIndex-RecordTexels)throw new InvalidOperationException("Triangle surface atlas exceeds its index capacity.");
                        var e=q-p;var f=r-p;
                        records.Add(new Color(p.x,p.y,p.z,0));records.Add(new Color(e.x,e.y,e.z,0));
                        records.Add(new Color(f.x,f.y,f.z,0));
                        records.Add(new Color(normal.r|(normal.g<<8),height|(orientation<<8),sample.color.r|(sample.color.g<<8),sample.color.b|(sample.color.a<<8)));
                        if(sample.bakedLight.a>0 && bakedLight==null){bakedLight=new List<Color>(geometryId+1);for(int j=0;j<geometryId;j++)bakedLight.Add(default);}
                        if(bakedLight!=null)bakedLight.Add(sample.bakedLight);
                    }
                    // Keep the original profile record ID, seed, count and phase for exact
                    // root identity. The phase and 16-bit seed fit in one exact float.
                    speciesRecords.Add(new Color(geometryId,n,phase|((int)(seed&65535u)<<4),0));
                    // All packed attributes are <= 65535 and exact in float32.
                    expectedRoots+=n*(1-s.clumpDensity*.5);
                    for(int first=0;first<end;)
                    {
                        int remain=end-first,capacity=remain>128?256:remain>32?64:16;
                        var key=(pi,capacity,region);
                        if(!buckets.TryGetValue(key,out var bucket))buckets.Add(key,bucket=new Bucket{profile=pi,capacity=capacity,region=region});
                        if(!bucket.tiles.TryGetValue(tile,out var list))bucket.tiles.Add(tile,list=new List<Work>());
                        list.Add(new Work{triangle=id,first=first});workCount++;first+=capacity;
                    }
                }
            }
            Subdivide(a,b,c,Vector2.zero,Vector2.right,Vector2.up,0);
        }
        internal void Fill(MeshFilter[] filters,Terrain[] terrains)
        {
            float slope=Mathf.Cos(s.maxSlope*Mathf.Deg2Rad);
            var tokens=WorldGrassBaker.MaterialTokens(s.materialFilter);
            foreach(var f in filters)
            {
                var mesh=f.sharedMesh;var vertices=mesh.vertices;var matrix=f.transform.localToWorldMatrix;
                for(int i=0;i<vertices.Length;i++)vertices[i]=matrix.MultiplyPoint3x4(vertices[i]);
                var lmUV=mesh.uv2;var renderer=f.GetComponent<MeshRenderer>();var lm=sampler.lightmaps.Get(renderer.lightmapIndex,renderer.lightmapScaleOffset,lmUV.Length==vertices.Length);
                var normals=mesh.normals;var uv=mesh.uv;var vc=mesh.colors;
                bool hasUV=uv.Length==vertices.Length,hasVC=vc.Length==vertices.Length,hasN=normals.Length==vertices.Length;
                if(s.inheritSurfaceNormal&&hasN){var nm=matrix.inverse.transpose;for(int i=0;i<normals.Length;i++)normals[i]=nm.MultiplyVector(normals[i]).normalized;}
                bool flipped=matrix.determinant<0;var materials=f.GetComponent<MeshRenderer>().sharedMaterials;
                for(int sm=0;sm<mesh.subMeshCount;sm++)
                {
                    if(mesh.GetTopology(sm)!=MeshTopology.Triangles)continue;
                    var mat=sm<materials.Length?materials[sm]:null;if(!WorldGrassBaker.MaterialAllowed(tokens,mat))continue;
                    var shares=Shares(mat);if(!shares.Any(x=>x>0))continue;
                    GrassPlacementMask.ValidateMesh(s,mesh,hasUV,hasVC);var source=sampler.GetSource(mat,hasUV);
                    var ix=mesh.GetTriangles(sm);
                    // Sample mask/paint/exclusions at the same nominal scale as fields;
                    // exact surface attachment is independent of attribute sampling.
                    float detail=placement.RequiresAttributeSubdivision ? .5f:(source.image!=null || s.vertexColors!=GrassVertexColorMode.Ignore?1f:TileSize);
                    if(lm.Valid)detail=Mathf.Min(detail,1f);
                    for(int k=0;k<ix.Length;k+=3)
                    {
                        if((k&65535)==0)progress?.Invoke("Preparing triangles: "+f.name,.3f);
                        int i0=ix[k],i1=ix[k+1],i2=ix[k+2];var a=vertices[i0];var b=vertices[i1];var c=vertices[i2];
                        var cross=Vector3.Cross(b-a,c-a);float mag=cross.magnitude;if(!WorldGrassBaker.AcceptTriangle(cross,mag,flipped,slope))continue;
                        var face=(flipped?-cross:cross)/mag;
                        Emit(a,b,c,face,shares,(p,bary)=>{
                            float u=bary.x,v=bary.y,w=1-u-v;var tex=hasUV?uv[i0]*w+uv[i1]*u+uv[i2]*v:Vector2.zero;
                            var vertex=hasVC?vc[i0]*w+vc[i1]*u+vc[i2]*v:Color.white;
                            var n=s.inheritSurfaceNormal&&hasN?(normals[i0]*w+normals[i1]*u+normals[i2]*v).normalized:face;
                            if(n.sqrMagnitude<.5f)n=face;else if(Vector3.Dot(n,face)<0)n=-n;
                            return new Sample{normal=n,color=sampler.Sample(source,tex,vertex),mask=placement.Active?placement.Sample(tex,vertex):Color.white,density=1,bakedLight=lm.Valid?lm.Sample(lmUV[i0]*w+lmUV[i1]*u+lmUV[i2]*v,n):default};
                        },detail);
                    }
                }
            }
            foreach(var t in terrains)
            {
                var terrain=new GrassTerrainSource(t,s,sampler);if(!terrain.Eligible(s))continue;
                var shares=Shares(terrain.Material);if(!shares.Any(x=>x>0))continue;
                float detail=placement.RequiresAttributeSubdivision||!string.IsNullOrWhiteSpace(s.terrainLayerFilter) ? .5f:s.inheritGroundColor&&s.sampleAlbedoTexture?1f:TileSize;
                var lm=sampler.lightmaps.Get(t.lightmapIndex,t.lightmapScaleOffset,true);if(lm.Valid)detail=Mathf.Min(detail,1f);
                foreach(var tri in terrain.Triangles())
                {
                    var cross=tri.Cross;float mag=cross.magnitude;if(!WorldGrassBaker.AcceptTriangle(cross,mag,false,slope))continue;
                    var face=cross/mag;
                    Emit(tri.a,tri.b,tri.c,face,shares,(p,bary)=>{
                        var tex=terrain.UV(p);return new Sample{normal=s.inheritSurfaceNormal?terrain.Normal(tex):face,color=terrain.ColorAt(tex),mask=placement.Active?placement.Sample(tex,Color.white):Color.white,density=terrain.Density(tex),bakedLight=lm.Sample(tex,terrain.Normal(tex))};
                    },detail);
                }
            }
            if(TriangleCount==0)throw new InvalidOperationException("No procedural planting triangles. Check density, source masks and slope.");
        }
        internal PackedRecords PackRecords()
        {
            // A descriptor adds a dependent read. Use sharing only when it saves
            // raw payload (including optional lighting); retain the old layout for
            // single species and predominantly disjoint masks.
            long legacyTexels=(long)ProfileRecordCount*RecordTexels;
            long sharedTexels=(long)records.Count+ProfileRecordCount;
            long legacyBytes=legacyTexels*16+(bakedLight!=null?8L*ProfileRecordCount:0);
            long sharedBytes=sharedTexels*16+(bakedLight!=null?8L*TriangleCount:0);
            bool shared=sharedTexels<=MaxExactIndex && (sharedBytes<legacyBytes || legacyTexels>MaxExactIndex);
            if(shared)
            {
                var data=new Color[(int)sharedTexels];records.CopyTo(data,0);speciesRecords.CopyTo(data,records.Count);
                return new PackedRecords{records=data,bakedLight=bakedLight?.ToArray(),triangleCount=TriangleCount,speciesOffset=records.Count};
            }
            if(legacyTexels>MaxExactIndex)throw new InvalidOperationException("Triangle atlas exceeds its index capacity.");
            var packed=new PackedRecords{records=new Color[(int)legacyTexels],bakedLight=bakedLight!=null?new Color[ProfileRecordCount]:null,triangleCount=ProfileRecordCount};
            for(int i=0;i<ProfileRecordCount;i++)
            {
                var d=speciesRecords[i];int geometry=(int)d.r,src=geometry*RecordTexels,dst=i*RecordTexels,bits=(int)d.b;
                for(int k=0;k<RecordTexels;k++)packed.records[dst+k]=records[src+k];
                packed.records[dst].a=d.g;packed.records[dst+1].a=bits&15;packed.records[dst+2].a=bits>>4;
                if(packed.bakedLight!=null)packed.bakedLight[i]=bakedLight[geometry];
            }
            return packed;
        }
        internal IEnumerable<PackedBucket> Pack()
        {
            foreach(var bucket in buckets.Values.OrderBy(b=>b.profile).ThenBy(b=>b.capacity).ThenBy(b=>b.region.x).ThenBy(b=>b.region.y))
            {
                int minX=bucket.tiles.Keys.Min(k=>k.x),minZ=bucket.tiles.Keys.Min(k=>k.y);
                int width=bucket.tiles.Keys.Max(k=>k.x)-minX+1,height=bucket.tiles.Keys.Max(k=>k.y)-minZ+1;
                var headers=new Color[width*height];var work=new List<Color>();int peak=0;
                foreach(var entry in bucket.tiles.OrderBy(x=>x.Key.y).ThenBy(x=>x.Key.x))
                {
                    int count=entry.Value.Count;if(work.Count+ (long)count>=MaxExactIndex)throw new InvalidOperationException("Triangle work atlas exceeds exact index capacity.");
                    headers[(entry.Key.y-minZ)*width+entry.Key.x-minX]=new Color(work.Count,count,0,0);peak=Math.Max(peak,count);
                    foreach(var item in entry.Value)work.Add(new Color(item.triangle,item.first,0,0));
                }
                yield return new PackedBucket{profile=bucket.profile,capacity=bucket.capacity,peak=peak,width=width,height=height,origin=new Vector2Int(minX,minZ),headers=headers,works=work.ToArray()};
            }
        }
        internal static GrassSurfaceField.Window[] Windows(GrassSettings s)=>Windows(GrassSpeciesVisibility.Full(s));
        internal static GrassSurfaceField.Window[] Windows(Vector3 visibility)
        {
            var result=new List<GrassSurfaceField.Window>();float[] d={visibility.x,visibility.y,visibility.z};
            for(int lod=0;lod<3;lod++)
            {
                int r=Mathf.CeilToInt(d[lod]/TileSize)+2,side=r*2+1;
                // A triangle may extend by a tile beyond its centroid tile; include
                // camera snap residual as well. Only omit a guaranteed inner square.
                int inner=lod==0?-1:Mathf.FloorToInt(d[lod-1]/(Mathf.Sqrt(2)*TileSize))-3;
                void Add(int x,int z,int w,int h){if(w>0&&h>0)result.Add(new GrassSurfaceField.Window{x=x,z=z,width=w,height=h,lod=lod});}
                if(inner<0)Add(-r,-r,side,side);
                else {int edge=r-inner,hole=inner*2+1;Add(-r,-r,side,edge);Add(-r,inner+1,side,edge);Add(-r,-inner,edge,hole);Add(inner+1,-inner,edge,hole);}
            }
            return result.ToArray();
        }
    }
}
