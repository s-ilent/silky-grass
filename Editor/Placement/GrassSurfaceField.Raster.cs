using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Object=UnityEngine.Object;

namespace SilkyGrass.Editor
{
    internal sealed partial class GrassSurfaceField
    {
        void UseMixture(int id)
        {
            if(!usedMixtures.Add(id))return;
            for(int i=0;i<maxShare.Length;i++)maxShare[i]=Mathf.Max(maxShare[i],mixtures[id][i]);
        }
        internal long PaintBytes=>paintTextures.Values.Sum(p=>(long)p.texture.width*p.texture.height);
        internal int occupied;
        internal long coveredSamples;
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
            raster=new RasterStorage(p.width,p.height,hasColors,hasMixtures,!likelyDense && p.Samples>=65536 && GrassTextureFormats.SupportsSampling(GraphicsFormat.R16_UNorm));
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
            public bool flatNormal;
        }
        // Bounded workers for pure managed field preparation. Each range owns
        // disjoint output indices. Unity object access and texture creation stay
        // on the editor thread; small workloads avoid task scheduling entirely.
        static void FieldRanges(int count,int grain,Action<int,int> run,bool allowParallel=true)
        {
            int ranges=(count+grain-1)/grain;
            int workers=allowParallel?Math.Min(8,Math.Max(1,Environment.ProcessorCount-1)):1;
            if(workers<=1 || ranges<2){run(0,count);return;}
            Parallel.For(0,ranges,new ParallelOptions{MaxDegreeOfParallelism=workers},range=>
            {
                int start=range*grain;run(start,Math.Min(start+grain,count));
            });
        }
        static Color32 EncodeAttributes(Vector3 normal,Vector3 p,byte height,bool orient,float clumpSize,int seed)
        {
            var n=GrassSurfaceSampler.EncodeNormal(normal);
            return new Color32(n.r,n.g,height,orient?SilkyGrassBaker.Orientation(p,clumpSize,seed,1,0):(byte)0);
        }
        internal struct TerrainAttributeSample
        {
            internal int x,z;
            internal Vector2 uv;
            internal Vector3 position,normal;
            internal byte height;
            internal Color32 attributes,color;
        }
        internal static void PackTerrainAttributes(TerrainAttributeSample[] samples,int count,GrassTerrainSource terrain,
            bool colors,bool orient,float clumpSize,int seed,bool allowParallel=true)
        {
            // ColorAt reads only captured alpha maps, texture pixels and layer
            // parameters. Height/Normal are native TerrainData calls and must
            // have been evaluated on the main thread before entering this loop.
            FieldRanges(count,4096,(first,end)=>
            {
                var orientation=new SilkyGrassBaker.FieldOrientationCache(seed);
                for(int i=first;i<end;i++)
                {
                    ref var q=ref samples[i];
                    q.attributes=EncodeAttributes(q.normal,q.position,q.height,false,clumpSize,seed);
                    if(orient)q.attributes.a=orientation.Sample(q.position,clumpSize);
                    if(colors)q.color=terrain.ColorAt(q.uv);
                }
            },allowParallel);
        }
        sealed class TerrainAttributeBatch
        {
            // Bound temporary memory independent of the field's dimensions.
            const int Capacity=32768;
            readonly TerrainAttributeSample[] samples=new TerrainAttributeSample[Capacity];
            readonly GrassSurfaceField field;
            readonly GrassTerrainSource terrain;
            int count;
            internal TerrainAttributeBatch(GrassSurfaceField field,GrassTerrainSource terrain)
            {this.field=field;this.terrain=terrain;}
            internal void Add(int x,int z,Sample q,byte height)
            {
                samples[count++]=new TerrainAttributeSample{x=x,z=z,uv=q.uv,position=q.p,normal=q.normal,height=height};
                if(count==Capacity)Flush();
            }
            internal void Flush()
            {
                if(count==0)return;
                var s=field.settings;
                PackTerrainAttributes(samples,count,terrain,field.hasColors,s.clumpOrientation>0,s.clumpSize,s.seed);
                // Resolve the logical address again on the editor thread. Sparse
                // storage may have promoted to dense since the cell was queued.
                // Coverage, overlap checks, lightmaps, paint and accumulation
                // remain serial and preserve first-writer order.
                for(int i=0;i<count;i++)
                {
                    ref var q=ref samples[i];
                    var tile=field.raster.Cell(q.x,q.z,out int cell);
                    tile.attributes[cell]=q.attributes;
                    if(field.hasColors)tile.colors[cell]=q.color;
                }
                field.parallelAttributeSamples+=count;
                count=0;
            }
        }
        internal long parallelAttributeSamples;
        // Coverage needs only position, mask coordinates, vertex colour and layer
        // weight. Defer shading attributes until a sample actually occupies a cell.
        // Value-type sources also avoid creating a capturing delegate per triangle.
        interface IRasterSource
        {
            Sample Coverage(Vector3 p,float u,float v);
            void Attributes(ref Sample sample,float u,float v);
        }
        struct MeshRasterSource : IRasterSource
        {
            internal Vector2[] uv,lightUV;
            internal Color[] colors;
            internal Vector3[] normals;
            internal int i0,i1,i2;
            internal Vector3 face;
            internal bool hasUV,hasVC,inheritNormal,hasColors;
            internal GrassSurfaceSampler sampler;
            internal GrassSurfaceSampler.Source source;
            internal GrassGroundLightmap.Source lightmap;
            public Sample Coverage(Vector3 p,float u,float v)
            {
                float w=1-u-v;
                return new Sample{p=p,uv=hasUV?uv[i0]*w+uv[i1]*u+uv[i2]*v:Vector2.zero,
                    vertex=hasVC?colors[i0]*w+colors[i1]*u+colors[i2]*v:Color.white,layerDensity=1};
            }
            public void Attributes(ref Sample q,float u,float v)
            {
                float w=1-u-v;
                var n=inheritNormal?(normals[i0]*w+normals[i1]*u+normals[i2]*v).normalized:face;
                if(n.sqrMagnitude<.5f)n=face;else if(Vector3.Dot(n,face)<0)n=-n;
                q.normal=n;
                if(hasColors)q.color=sampler.Sample(source,q.uv,q.vertex);
                if(lightmap.Valid)q.bakedLight=lightmap.Sample(lightUV[i0]*w+lightUV[i1]*u+lightUV[i2]*v,n);
            }
        }
        struct TerrainRasterSource : IRasterSource
        {
            internal GrassTerrainSource terrain;
            internal GrassGroundLightmap.Source lightmap;
            internal Vector3 face;
            internal bool inheritNormal,hasColors;
            public Sample Coverage(Vector3 p,float u,float v)
            {
                var uv=terrain.UV(p);p.y=terrain.Height(uv);
                return new Sample{p=p,uv=uv,vertex=Color.white,layerDensity=terrain.Density(uv)};
            }
            public void Attributes(ref Sample q,float u,float v)
            {
                var terrainNormal=inheritNormal || lightmap.directional?(q.flatNormal?Vector3.up:terrain.Normal(q.uv)):face;
                q.normal=inheritNormal?terrainNormal:face;
                if(hasColors)q.color=terrain.ColorAt(q.uv);
                q.bakedLight=lightmap.Sample(q.uv,terrainNormal);
            }
        }
        // The rasterizer evaluates source triangles at texel centres, keeping a local
        // height plane for sub-texel blade placement. It does not allocate candidate roots.
        void Raster<T>(Vector3 a,Vector3 b,Vector3 c,Vector3 face,int mixture,T source,TerrainAttributeBatch batch=null,TerrainCoverageBatch coverage=null) where T:struct,IRasterSource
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
                coveredSamples++;
                if(coverage!=null){coverage.Add(x,z,px,pz,face,gx,gz);continue;}
                var q=source.Coverage(new Vector3(px,a.y+gx*dx+gz*dz,pz),u,v);
                Color mask=hasPlacementMask?placement.Sample(q.uv,q.vertex):Color.white;
                float density=hasPlacementMask?placement.Density(q.p,mask)*q.layerDensity:q.layerDensity;
                if(density<=0)continue;
                float clump=SilkyGrassBaker.ClumpField(q.p,settings.clumpSize,settings.seed);
                // Candidate lattice is sized for the steepest accepted surface. Thin to
                // the actual surface-area density, including authored masks and clumping.
                float probability=density*Mathf.Lerp(1,clump,settings.clumpDensity)*totalDensity*plan.spacing*plan.spacing/face.y;
                byte weight=Q8(probability);if(weight==0)continue;
                CommitSample(x,z,u,v,gx,gz,mixture,source,q,mask,weight,clump,batch);
            }
        }
        void CommitSample<T>(int x,int z,float u,float v,float gx,float gz,int mixture,T source,Sample q,Color mask,byte weight,float clump,TerrainAttributeBatch batch) where T:struct,IRasterSource
        {
            int i=z*plan.width+x;var tile=raster.Cell(x,z,out int cell);int j=cell*4;var geometry=tile.geometry;
            if((geometry[j+3]&255)!=0)
            {
                float oldY=plan.baseY+geometry[j]*(plan.rangeY/65535f);
                // Refuse actual stacked surfaces instead of silently dropping a layer.
                if(Mathf.Abs(oldY-q.p.y)>Mathf.Max(.03f,2*plan.rangeY/65535f))
                    throw new OverlappingSurfacesException();
                return;
            }
            source.Attributes(ref q,u,v);
            geometry[j]=Q16((q.p.y-plan.baseY)/plan.rangeY);
            geometry[j+1]=Q16(gx/plan.gradient*.5f+.5f);geometry[j+2]=Q16(gz/plan.gradient*.5f+.5f);
            geometry[j+3]=(ushort)(weight|(Q8(clump)<<8));
            byte height=Q8(placement.HeightScale(mask));
            if(batch==null)
            {
                tile.attributes[cell]=EncodeAttributes(q.normal,q.p,height,settings.clumpOrientation>0,settings.clumpSize,settings.seed);
                if(hasColors)tile.colors[cell]=q.color;
            }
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
            occupied++;expectedRoots+=(weight/255.0)*plan.resolution*plan.resolution/(plan.spacing*plan.spacing)*shareSum;
            batch?.Add(x,z,q,height);
        }
        internal struct TerrainCoverageSample
        {
            internal int x,z;
            internal Vector3 position,face;
            internal float gx,gz,clump;
            internal Vector2 uv;
            internal byte weight;
            internal bool flatNormal;
        }
        internal static void EvaluateTerrainCoverage(TerrainCoverageSample[] samples,int count,GrassTerrainSource terrain,
            float clumpSize,int seed,float clumpDensity,float totalDensity,float spacing,bool normals,bool flat,bool allowParallel=true)
        {
            FieldRanges(count,4096,(first,end)=>
            {
                for(int i=first;i<end;i++)
                {
                    ref var q=ref samples[i];
                    float density=terrain.Density(q.uv);
                    q.weight=0;q.flatNormal=false;
                    if(density<=0)continue;
                    q.clump=SilkyGrassBaker.ClumpField(q.position,clumpSize,seed);
                    q.weight=Q8(density*Mathf.Lerp(1,q.clump,clumpDensity)*totalDensity*spacing*spacing/q.face.y);
                    if(q.weight!=0 && normals)q.flatNormal=flat || terrain.FlatNormalAt(q.uv);
                }
            },allowParallel);
        }
        sealed class TerrainCoverageBatch
        {
            const int Capacity=32768;
            readonly TerrainCoverageSample[] samples=new TerrainCoverageSample[Capacity];
            readonly GrassSurfaceField field;
            readonly GrassTerrainSource terrain;
            readonly GrassTerrainSource.FieldHeightGrid heights;
            readonly TerrainAttributeBatch attributes;
            readonly int mixture;
            readonly bool flat,normals;
            TerrainRasterSource source;
            int count;
            internal TerrainCoverageBatch(GrassSurfaceField field,GrassTerrainSource terrain,GrassTerrainSource.FieldHeightGrid heights,
                int mixture,TerrainRasterSource source,TerrainAttributeBatch attributes)
            {
                this.field=field;this.terrain=terrain;this.heights=heights;this.mixture=mixture;this.source=source;this.attributes=attributes;
                normals=source.inheritNormal || source.lightmap.directional;
                flat=normals && heights.Flat;
                if(heights.Flat)field.constantHeightSamples+=heights.Count;
                else field.bulkHeightSamples+=heights.Count;
            }
            internal void Add(int x,int z,float px,float pz,Vector3 face,float gx,float gz)
            {
                var p=new Vector3(px,0,pz);var uv=terrain.UV(p);
                if(!heights.TryHeight(x,z,out p.y))p.y=terrain.Height(uv);
                samples[count++]=new TerrainCoverageSample{x=x,z=z,position=p,uv=uv,face=face,gx=gx,gz=gz};
                if(count==Capacity)Flush();
            }
            internal void Flush()
            {
                if(count==0)return;
                var s=field.settings;
                EvaluateTerrainCoverage(samples,count,terrain,s.clumpSize,s.seed,s.clumpDensity,field.totalDensity,field.plan.spacing,normals,flat);
                // Retain original triangle and cell order, including duplicate
                // coverage at edges. The existing writer owns overlap detection,
                // sparse promotion, lightmap addresses and expected root totals.
                for(int i=0;i<count;i++)
                {
                    ref var q=ref samples[i];
                    if(q.weight==0)continue;
                    source.face=q.face;
                    int before=field.occupied;
                    field.CommitSample(q.x,q.z,0,0,q.gx,q.gz,mixture,source,
                        new Sample{p=q.position,uv=q.uv,vertex=Color.white,flatNormal=q.flatNormal},Color.white,q.weight,q.clump,attributes);
                    if(q.flatNormal && before!=field.occupied)field.flatNormalSamples++;
                }
                field.parallelCoverageSamples+=count;count=0;
            }
        }
        // Select geometry for field centres in bounded, independent worker
        // batches. Commit candidates in sample order on the editor thread;
        // all faces for a given sample retain their original source order.
        bool TryRasterTerrainSamples(GrassTerrainSource terrain,GrassTerrainSource.FieldHeightGrid heights,TerrainCoverageBatch coverage)
        {
            if(!terrain.TryFieldAxes(plan,heights,out var xs,out var zs))return false;
            const int Capacity=8192,FacesPerSample=8;
            var faces=new Vector3[Capacity*FacesPerSample];var counts=new byte[Capacity];
            float r=plan.resolution;var o=plan.origin;int width=heights.width;
            for(int start=0;start<heights.Count;start+=Capacity)
            {
                int size=Math.Min(Capacity,heights.Count-start),baseIndex=start;
                FieldRanges(size,1024,(first,end)=>
                {
                    for(int i=first;i<end;i++)
                    {
                        int ix=(baseIndex+i)%width,iz=(baseIndex+i)/width;
                        float px=o.x+(heights.x+ix+.5f)*r,pz=o.y+(heights.z+iz+.5f)*r;
                        counts[i]=(byte)terrain.FieldFaces(xs[ix],zs[iz],px,pz,slope,faces,i*FacesPerSample);
                    }
                });
                for(int i=0;i<size;i++)
                {
                    if(counts[i]==0)continue;
                    int x=heights.x+(start+i)%width,z=heights.z+(start+i)/width;
                    float px=o.x+(x+.5f)*r,pz=o.y+(z+.5f)*r;
                    for(int f=0;f<counts[i];f++)
                    {
                        var face=faces[i*FacesPerSample+f];coveredSamples++;
                        coverage.Add(x,z,px,pz,face,-face.x/face.y,-face.z/face.y);
                    }
                }
                if((start&65535)==0)progress?.Invoke("Sampling terrain surface field",.4f);
            }
            directTerrainSamples+=heights.Count;
            return true;
        }
        internal long directTerrainSamples;
        internal long bulkHeightSamples,constantHeightSamples,parallelCoverageSamples,flatNormalSamples;
        internal void Fill(MeshFilter[] filters,Terrain[] terrains,Dictionary<Terrain,GrassTerrainSource> terrainSnapshots=null,bool allowBulk=true,bool allowDirect=true)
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
                        Raster(a,b,c,face,mixture,new MeshRasterSource{
                            uv=uv,lightUV=lmUV,colors=vc,normals=normals,i0=i0,i1=i1,i2=i2,face=face,
                            hasUV=hasUV,hasVC=hasVC,inheritNormal=settings.inheritSurfaceNormal&&hasN,
                            hasColors=hasColors,sampler=sampler,source=source,lightmap=lm});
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
                // Only substantial terrain footprints with nontrivial attributes
                // benefit from staging. Avoid overhead for tiny or constant fields.
                double terrainSamples=(double)terrain.size.x*terrain.size.z/(plan.resolution*plan.resolution);
                var batch=terrainSamples>=65536 && plan.Samples>=65536 && Environment.ProcessorCount>2 &&
                    (hasColors || settings.clumpOrientation>0)?new TerrainAttributeBatch(this,terrain):null;
                // Paint uses a mutable scratch list and world-height tests. Keep
                // masked/painted surfaces on the exact scalar placement path.
                var bulk=allowBulk && !hasPlacementMask && paintSamples.Count==0 && Environment.ProcessorCount>2?
                    terrain.CaptureFieldHeights(plan):null;
                var terrainSource=new TerrainRasterSource{terrain=terrain,lightmap=lm,inheritNormal=settings.inheritSurfaceNormal,hasColors=hasColors&&batch==null};
                var coverage=bulk!=null?new TerrainCoverageBatch(this,terrain,bulk,mixture,terrainSource,batch):null;
                int i=0;
                if(!(allowDirect && coverage!=null && TryRasterTerrainSamples(terrain,bulk,coverage)))
                foreach(var tri in terrain.FieldTriangles(plan.origin,plan.resolution,plan.width,plan.height))
                {
                    if((++i&65535)==0)progress?.Invoke("Rasterizing "+t.name,.4f);
                    var cross=tri.Cross;float mag=cross.magnitude;if(!SilkyGrassBaker.AcceptTriangle(cross,mag,false,slope))continue;
                    var face=cross/mag;
                    terrainSource.face=face;
                    Raster(tri.a,tri.b,tri.c,face,mixture,terrainSource,batch,coverage);
                }
                coverage?.Flush();
                batch?.Flush();
            }
            foreach(var kv in paintSamples)if(!kv.Value.any)maxShare[kv.Key]=0;
            if(occupied==0 || !maxShare.Any(v=>v>0))throw new EmptyFieldException();
        }
    }
}
