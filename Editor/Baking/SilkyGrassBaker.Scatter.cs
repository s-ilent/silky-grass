using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;
using Object = UnityEngine.Object;

namespace SilkyGrass.Editor
{
    public static partial class SilkyGrassBaker
    {
        static int Quant(float x)=>Mathf.Clamp(Mathf.RoundToInt(x*65535),0,65535);
        static int FloorDiv(int x,int d)=>(int)Math.Floor((double)x/d);
        static uint Hash(uint x){unchecked{x^=x>>16;x*=0x7feb352dU;x^=x>>15;x*=0x846ca68bU;return x^(x>>16);}}
        static float Random01(uint x)=>(Hash(x)&0xffffffU)*(1f/16777216f);
        internal static float ClumpField(Vector3 p,float size,int seed)
        {
            float x=p.x/size,z=p.z/size;int ix=Mathf.FloorToInt(x),iz=Mathf.FloorToInt(z);
            float u=x-ix,v=z-iz;u=u*u*(3-2*u);v=v*v*(3-2*v);
            float At(int a,int b)=>Random01(unchecked((uint)a*0x9e3779b9u^(uint)b*0x85ebca6bu^(uint)seed));
            return Mathf.Lerp(Mathf.Lerp(At(ix,iz),At(ix+1,iz),u),Mathf.Lerp(At(ix,iz+1),At(ix+1,iz+1),u),v);
        }
        // Smooth world-space direction field, blending unit vectors rather than wrapped angles.
        internal static byte Orientation(Vector3 p,float size,int seed,float strength,float random)
        {
            float x=p.x/size,z=p.z/size;int ix=Mathf.FloorToInt(x),iz=Mathf.FloorToInt(z);
            float u=x-ix,v=z-iz;u=u*u*(3-2*u);v=v*v*(3-2*v);
            Vector2 At(int a,int b)=>OrientationCorner(a,b,seed);
            Vector2 field=Vector2.Lerp(Vector2.Lerp(At(ix,iz),At(ix+1,iz),u),Vector2.Lerp(At(ix,iz+1),At(ix+1,iz+1),u),v);
            return FinishOrientation(field,strength,random);
        }
        static Vector2 OrientationCorner(int a,int b,int seed)
        {
            float angle=Random01(unchecked((uint)a*0x9e3779b9u^(uint)b*0x85ebca6bu^(uint)seed^0x243f6a88u))*2*Mathf.PI;
            return new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
        }
        static byte FinishOrientation(Vector2 field,float strength,float random)
        {
            float a0=random*2*Mathf.PI;var r=new Vector2(Mathf.Cos(a0),Mathf.Sin(a0));
            Vector2 dir=Vector2.Lerp(r,field,strength);if(dir.sqrMagnitude<1e-8f)dir=r;
            return (byte)(Mathf.RoundToInt(Mathf.Atan2(dir.y,dir.x)*(256f/(2*Mathf.PI)))&255);
        }
        // A field visits many adjacent samples of the same world-space noise
        // cell. Cache only the deterministic corner vectors, never the
        // interpolated or quantised direction. One cache belongs to a single
        // worker range and seed; arbitrary jumps still use the exact corners.
        internal struct FieldOrientationCache
        {
            readonly int seed;
            int ix,iz;
            bool valid;
            Vector2 a,b,c,d;
            internal FieldOrientationCache(int seed)
            {this.seed=seed;ix=iz=0;valid=false;a=b=c=d=default;}
            internal byte Sample(Vector3 p,float size)
            {
                float x=p.x/size,z=p.z/size;int i=Mathf.FloorToInt(x),j=Mathf.FloorToInt(z);
                float u=x-i,v=z-j;u=u*u*(3-2*u);v=v*v*(3-2*v);
                if(!valid || i!=ix || j!=iz)
                {
                    if(valid && j==iz && i==unchecked(ix+1))
                    {a=b;c=d;b=OrientationCorner(unchecked(i+1),j,seed);d=OrientationCorner(unchecked(i+1),unchecked(j+1),seed);}
                    else
                    {
                        a=OrientationCorner(i,j,seed);b=OrientationCorner(unchecked(i+1),j,seed);
                        c=OrientationCorner(i,unchecked(j+1),seed);d=OrientationCorner(unchecked(i+1),unchecked(j+1),seed);
                    }
                    ix=i;iz=j;valid=true;
                }
                var field=Vector2.Lerp(Vector2.Lerp(a,b,u),Vector2.Lerp(c,d,u),v);
                return FinishOrientation(field,1,0);
            }
        }
        internal static bool Matches(string filter,string material)=>string.IsNullOrWhiteSpace(filter)||filter.Split(',').Any(t=>!string.IsNullOrWhiteSpace(t)&&material.IndexOf(t.Trim(),StringComparison.OrdinalIgnoreCase)>=0);
        static float SpeciesMaskRandom(Vector3 point,int seed)=>Random01(unchecked((uint)point.x.GetHashCode()*0x9e3779b9u^(uint)point.y.GetHashCode()*0x85ebca6bu^(uint)point.z.GetHashCode()*0xc2b2ae35u^(uint)seed^0x8427b61du));
        static int PickSpecies(double[] cumulative,double total,double random)
        {
            if(total<=0)throw new ArgumentException("No species are eligible for these surfaces. Check each species' material filter and density.");double target=random*total;
            for(int i=0;i<cumulative.Length;i++)if(target<cumulative[i])return i;
            return cumulative.Length-1;
        }
        static uint Morton(Root r,Vector3 origin,Vector3 size)
        {
            Vector3 p=r.p-origin;uint x=(uint)(Quant(p.x/size.x)>>6),y=(uint)(Quant(p.y/size.y)>>6),z=(uint)(Quant(p.z/size.z)>>6),key=0;
            for(int bit=0;bit<10;bit++){key|=((x>>bit)&1u)<<(3*bit);key|=((z>>bit)&1u)<<(3*bit+1);key|=((y>>bit)&1u)<<(3*bit+2);}return key;
        }
        static string Key(Transform t)=>t.parent?Key(t.parent)+"/"+t.GetSiblingIndex().ToString("D8"):t.GetSiblingIndex().ToString("D8");
        internal static MeshFilter[] OrderedSources(IEnumerable<MeshFilter> sources) => sources.Where(f=>f&&f.sharedMesh&&f.GetComponent<MeshRenderer>()&&!GrassPatch.IsGrass(f)).Distinct().OrderBy(f=>Key(f.transform),StringComparer.Ordinal).ToArray();
        internal static Terrain[] OrderedTerrains(IEnumerable<Terrain> sources) => (sources??Array.Empty<Terrain>()).Where(t=>t && t.terrainData).Distinct().OrderBy(t=>Key(t.transform),StringComparer.Ordinal).ToArray();
        internal static string[] MaterialTokens(string filter) => (filter??"").Split(',').Select(x=>x.Trim()).Where(x=>x.Length>0).ToArray();
        internal static bool MaterialAllowed(string[] tokens,Material material) => tokens.Length==0 || (material && tokens.Any(t=>material.name.IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0));
        internal static bool AcceptTriangle(Vector3 cross,float mag,bool flipped,float slope) => mag>1e-8f && (flipped?-cross.y:cross.y)>=slope*mag;
        public static GameObject Bake(IEnumerable<MeshFilter> sources,GrassSettings s) => Bake(sources,Array.Empty<Terrain>(),s);
        public static GameObject Bake(IEnumerable<MeshFilter> sources,IEnumerable<Terrain> terrainSources,GrassSettings s)
        {
            if(s==null)throw new ArgumentNullException(nameof(s));
            var filters=OrderedSources(sources??Array.Empty<MeshFilter>());var terrains=OrderedTerrains(terrainSources);
            if(filters.Length+terrains.Length==0)throw new InvalidOperationException("Select planting surfaces first.");
            if(!AssetDatabase.IsValidFolder(Folder))AssetDatabase.CreateFolder("Assets","Grass Patches");
            var objects=filters.Select(f=>f.gameObject).Concat(terrains.Select(t=>t.gameObject)).Distinct().ToArray();
            string name=objects.Length==1?objects[0].name+" Grass":"Grass Patch";
            foreach(char c in System.IO.Path.GetInvalidFileNameChars())name=name.Replace(c,'_');
            name=name.Replace('/','_').Replace('\\','_');
            string path=AssetDatabase.GenerateUniqueAssetPath(Folder+"/"+name+".asset");
            var patch=GrassPatch.Create(path,objects,s,false);
            try{return BakePatch(filters,s,patch,null,terrains);}catch{AssetDatabase.DeleteAsset(path);throw;}
        }
        internal static GrassSpecies[] ValidateProfiles(GrassSettings s)
        {
            if(s==null || !Enum.IsDefined(typeof(GrassPlacementStorage),s.placementStorage) || float.IsInfinity(s.TotalDensity) || s.surfaceTextureLimit<16 || s.surfaceTextureLimit>4096 || !(s.TotalDensity>0 && s.tileSize>=.25f && s.tileSize<=32 && s.verticalSlice>=.25f && s.verticalSlice<=32 && s.cameraCellSize>=1 && s.cameraCellSize<=128 && s.heightMin>=.01f && s.heightMax>=s.heightMin && s.heightMax<=4 && s.widthMin>0 && s.widthMax>=s.widthMin && s.widthMax<=1 && s.nearDistance>0 && s.midDistance>s.nearDistance && s.farDistance>s.midDistance && s.farDistance<=512 && s.capacity>=16 && s.capacity<=1024 && (s.capacity&(s.capacity-1))==0 && s.regionTiles>=1 && s.clumpSize>=.1f && s.clumpSize<=128 && s.clumpDensity>=0 && s.clumpDensity<=1 && s.clumpHeight>=0 && s.clumpHeight<=1 && s.maxBlades>0 && s.maxBlades<8000000 && s.maxLookupEntries>0 && s.maxSlope>=0 && s.maxSlope<=89 && Mathf.Abs(s.rootOffset)<=1 && s.backends!=0 && (s.backends&~GrassBackend.All)==0))throw new ArgumentException("The grass settings are invalid. Check the density, distances, block sizes and LOD limits.");
            if(s.aggregateLOD && !(s.aggregateDistance>s.farDistance && s.aggregateDistance<=1024 && s.aggregateCellSize>=.25f && s.aggregateCellSize<=8 && s.aggregateMinDensity>0 && s.aggregateMinDensity<=4096 && s.aggregateMinRoots>=3 && s.aggregateMinRoots<=4096 && s.aggregateHeight>=.1f && s.aggregateHeight<=1))throw new ArgumentException("The distant canopy settings are invalid. Check the canopy distance, footprint size, density and height.");
            if(s.bakeWindExposure && !(s.windShelterDistance>=.5f&&s.windShelterDistance<=128&&s.windExposureCellSize>=.1f&&s.windExposureCellSize<=4&&s.windSampleHeight>=.05f&&s.windSampleHeight<=4&&s.windShelterMinimum>=0&&s.windShelterMinimum<=1))throw new ArgumentException("The wind shelter settings are invalid. Check the shelter distance, sample spacing, sample height and minimum exposure.");
            var extraSpecies=s.species??Array.Empty<GrassSpecies>();
            if(extraSpecies.Length>255 || !(s.defaultBladeDetail>=0 && s.defaultBladeDetail<=1) || !(s.clumpOrientation>=0&&s.clumpOrientation<=1) || !(s.defaultSpeciesWeight>=0&&s.defaultSpeciesWeight<=10000))throw new ArgumentException("The species settings are invalid. A Grass Patch can have at most 255 additional species.");
            foreach(var p in extraSpecies)if(p==null || !Enum.IsDefined(typeof(GrassGeometryFamily),p.geometry) || !(p.weight>=0&&p.weight<=10000&&p.heightMin>=.01f&&p.heightMax>=p.heightMin&&p.heightMax<=4&&p.widthMin>0&&p.widthMax>=p.widthMin&&p.widthMax<=1&&p.bend>=0&&p.bend<=.45f&&p.windResponse>=0&&p.windResponse<=2&&p.bladeDetail>=0&&p.bladeDetail<=1))throw new ArgumentException("One species profile is invalid. Check its density, height, width, bend and wind response.");
            if(s.aggregateLOD && extraSpecies.Any(p=>p.weight>0 && p.geometry!=GrassGeometryFamily.Ribbon))throw new ArgumentException("The distant canopy only supports ribbon grass. Disable the canopy or remove whole-plant species.");
            return new[]{new GrassSpecies{name="Default",weight=s.defaultSpeciesWeight,paintFromEmpty=s.defaultSpeciesPaintFromEmpty,paintStamps=s.defaultSpeciesPaintStamps,heightMin=s.heightMin,heightMax=s.heightMax,widthMin=s.widthMin,widthMax=s.widthMax,bend=NaturalBend,windResponse=1,bladeDetail=s.defaultBladeDetail,rootColor=s.rootColor,tipColor=s.tipColor}}.Concat(extraSpecies.Where(p=>p.geometry!=GrassGeometryFamily.Custom || p.weight>0)).ToArray();
        }
        static Dictionary<Vector3Int,List<Root>> ScatterRoots(MeshFilter[] filters,Baker b,GrassSurfaceSampler sampler,GrassPlacementMask placement,GrassWindExposure wind,System.Random rng,System.Random maskRandom,Action<string,float> progress,double densityScale,int candidateLimit,out int visited,Terrain[] terrains=null)
        {
            var s=b.s;var profiles=b.profiles;
            var tiles=new Dictionary<Vector3Int,List<Root>>();visited=0;
            var tokens=MaterialTokens(s.materialFilter);
            int sourceIndex=0;
            foreach(var f in filters)
            {
                progress?.Invoke($"Planting surface {sourceIndex+1} of {filters.Length+(terrains?.Length??0)}: {f.name}",.1f+.4f*sourceIndex++/Mathf.Max(1,filters.Length+(terrains?.Length??0)));
                var mesh=f.sharedMesh;if(!mesh.isReadable)throw new InvalidOperationException("Mesh "+mesh.name+" is not readable. Enable Read/Write in its model import settings.");var verts=mesh.vertices;var matrix=f.transform.localToWorldMatrix;var mats=f.GetComponent<MeshRenderer>().sharedMaterials;
                for(int i=0;i<verts.Length;i++)verts[i]=matrix.MultiplyPoint3x4(verts[i]);
                var lmUV=mesh.uv2;var renderer=f.GetComponent<MeshRenderer>();var lm=candidateLimit==0?sampler.lightmaps.Get(renderer.lightmapIndex,renderer.lightmapScaleOffset,lmUV.Length==verts.Length,renderer):default;
                var uv=mesh.uv;var colors=mesh.colors;var normals=mesh.normals;
                bool hasUV=uv.Length==verts.Length,hasColors=colors.Length==verts.Length,hasNormals=normals.Length==verts.Length;
                var normalMatrix=matrix.inverse.transpose;
                if(s.inheritSurfaceNormal && hasNormals)for(int i=0;i<normals.Length;i++)normals[i]=normalMatrix.MultiplyVector(normals[i]).normalized;
                bool flipped=matrix.determinant<0;float slope=Mathf.Cos(s.maxSlope*Mathf.Deg2Rad);
                for(int sm=0;sm<mesh.subMeshCount;sm++)
                {
                    if(mesh.GetTopology(sm)!=MeshTopology.Triangles)continue;
                    var material=sm<mats.Length?mats[sm]:null;
                    if(!MaterialAllowed(tokens,material))continue;
                    var source=sampler.GetSource(material,hasUV);
                    var cumulative=new double[profiles.Length];double totalWeight=0;
                    for(int pi=0;pi<profiles.Length;pi++){if(Matches(profiles[pi].materialFilter,material?material.name:""))totalWeight+=profiles[pi].weight;cumulative[pi]=totalWeight;}
                    if(totalWeight<=0)continue;
                    GrassPlacementMask.ValidateMesh(s,mesh,hasUV,hasColors);
                    int[] ix=mesh.GetTriangles(sm);
                    for(int i=0;i<ix.Length;i+=3)
                    {
                        if((i&65535)==0)progress?.Invoke("Evaluating placement surface",.3f);
                        Vector3 a=verts[ix[i]],e=verts[ix[i+1]]-a,g=verts[ix[i+2]]-a,cross=Vector3.Cross(e,g);float mag=cross.magnitude;
                        if(!AcceptTriangle(cross,mag,flipped,slope))continue;
                        double expected=(double)mag*.5*(s.independentSpeciesDensities?totalWeight:s.density);expected*=densityScale;
                        if(candidateLimit==0 && expected>=int.MaxValue-1d)throw new InvalidOperationException("Too many roots fall on one triangle. Use automatic placement or lower the density.");
                        if(candidateLimit>0)expected=Math.Min(expected,candidateLimit);
                    int n=(int)expected;if(rng.NextDouble()<expected-n)n++;

                        if(candidateLimit>0)n=Math.Min(n,candidateLimit-visited);
                        var aggregateSamples=b.aggregate!=null?new List<GrassAggregateBuilder.Sample>():null;
                        Vector3 face=(flipped?-cross:cross)/mag;
                        for(int j=0;j<n;j++)
                        {
                            if(candidateLimit>0)visited++;
                            else if((j&65535)==65535)progress?.Invoke("Evaluating placement masks",.4f);
                            float u=(float)rng.NextDouble(),v=(float)rng.NextDouble();if(u+v>1){u=1-u;v=1-v;}
                            Vector3 surfacePoint=a+e*u+g*v,p=surfacePoint;p.y+=s.rootOffset;
                            float clump=ClumpField(p,s.clumpSize,s.seed);
                            // Density is the maximum candidate density; thinning creates open pockets.
                            if(rng.NextDouble()>Mathf.Lerp(1,clump,s.clumpDensity))continue;
                            float height01=Mathf.Lerp((float)rng.NextDouble(),clump,s.clumpHeight);
                            var k=new Vector3Int(Mathf.FloorToInt(p.x/s.tileSize),Mathf.FloorToInt(p.y/s.verticalSlice),Mathf.FloorToInt(p.z/s.tileSize));
                            int i0=ix[i],i1=ix[i+1],i2=ix[i+2];float w0=1-u-v;
                            Vector2 texUV=hasUV?uv[i0]*w0+uv[i1]*u+uv[i2]*v:Vector2.zero;
                            Color vc=hasColors?colors[i0]*w0+colors[i1]*u+colors[i2]*v:Color.white;
                            Vector3 surfaceNormal=s.inheritSurfaceNormal&&hasNormals?(normals[i0]*w0+normals[i1]*u+normals[i2]*v).normalized:face;
                            if(surfaceNormal.sqrMagnitude<.5f)surfaceNormal=face;else if(Vector3.Dot(surfaceNormal,face)<0)surfaceNormal=-surfaceNormal;
                            int species=profiles.Length>1?PickSpecies(cumulative,totalWeight,rng.NextDouble()):0;
                            var profile=profiles[species];
                            byte angle=b.useTraits?Orientation(p,s.clumpSize,s.seed,s.clumpOrientation,(float)rng.NextDouble()):(byte)0;
                            Color mask=placement.Active?placement.Sample(texUV,vc):Color.white;
                            if(placement.Active && !placement.Allows(surfacePoint,mask,maskRandom.NextDouble()))continue;
                            if(GrassPlacementMask.HasSpeciesPaint(profile) && SpeciesMaskRandom(surfacePoint,s.seed)>=placement.SpeciesDensity(profile,surfacePoint))continue;
                            if(candidateLimit==0 && b.total>=s.maxBlades)throw new InvalidOperationException("The root limit was reached. For a large landscape, use the Camera renderer with automatic placement, or reduce density.");
                            if(!tiles.TryGetValue(k,out var list))tiles.Add(k,list=new List<Root>());
                            var root=new Root{p=p,h=Mathf.Lerp(profile.heightMin,profile.heightMax,height01)*placement.HeightScale(mask),surface=sampler.Sample(source,texUV,vc),bakedLight=lm.Valid?lm.Sample(lmUV[i0]*w0+lmUV[i1]*u+lmUV[i2]*v,surfaceNormal):default,normal=GrassSurfaceSampler.EncodeNormal(surfaceNormal),species=(byte)species,angle=angle,exposure=wind!=null?wind.Sample(p):GrassWindExposure.Open};
                            list.Add(root);b.total++;
                            if(aggregateSamples!=null)aggregateSamples.Add(new GrassAggregateBuilder.Sample{p=root.p,height=root.h,color=root.surface,exposure=root.exposure,rootTint=GrassSurfaceSampler.WorkingColor(profile.rootColor),tipTint=GrassSurfaceSampler.WorkingColor(profile.tipColor)});
                        }
                        if(aggregateSamples!=null)b.aggregate.AddTriangle(aggregateSamples,face);
                        if(candidateLimit>0 && visited>=candidateLimit)return tiles;
                    }
                }
            }
            foreach(var t in terrains??Array.Empty<Terrain>())
            {
                progress?.Invoke($"Planting terrain {t.name}",.1f+.4f*sourceIndex++/Mathf.Max(1,filters.Length+terrains.Length));
                var terrain=new GrassTerrainSource(t,s,sampler);if(!terrain.Eligible(s))continue;
                var lm=candidateLimit==0?sampler.lightmaps.Get(t.lightmapIndex,t.lightmapScaleOffset,true):default;
                var material=terrain.Material;var cumulative=new double[profiles.Length];double totalWeight=0;
                for(int pi=0;pi<profiles.Length;pi++){if(Matches(profiles[pi].materialFilter,material?material.name:""))totalWeight+=profiles[pi].weight;cumulative[pi]=totalWeight;}
                if(totalWeight<=0)continue;
                float slope=Mathf.Cos(s.maxSlope*Mathf.Deg2Rad);
                int triangleIndex=0;
                foreach(var tri in terrain.Triangles())
                {
                    if((++triangleIndex&65535)==0)progress?.Invoke($"Planting terrain {t.name}",.1f+.4f*(sourceIndex-1)/Mathf.Max(1,filters.Length+terrains.Length));
                    Vector3 cross=tri.Cross;float mag=cross.magnitude;if(!AcceptTriangle(cross,mag,false,slope))continue;
                    double expected=(double)mag*.5*(s.independentSpeciesDensities?totalWeight:s.density)*densityScale;
                    if(candidateLimit==0 && expected>=int.MaxValue-1d)throw new InvalidOperationException("Too many roots fall on one triangle. Use automatic placement or lower the density.");
                    if(candidateLimit>0)expected=Math.Min(expected,candidateLimit);
                    int n=(int)expected;if(rng.NextDouble()<expected-n)n++;

                    if(candidateLimit>0)n=Math.Min(n,candidateLimit-visited);
                    if(n==0)continue;
                    var aggregateSamples=b.aggregate!=null?new List<GrassAggregateBuilder.Sample>():null;
                    Vector3 face=cross/mag;
                    for(int j=0;j<n;j++)
                    {
                        if(candidateLimit>0)visited++;
                        else if((j&65535)==65535)progress?.Invoke("Evaluating placement masks",.4f);
                        float u=(float)rng.NextDouble(),v=(float)rng.NextDouble();if(u+v>1){u=1-u;v=1-v;}
                        Vector3 surfacePoint=tri.a+(tri.b-tri.a)*u+(tri.c-tri.a)*v;
                        Vector2 texUV=terrain.UV(surfacePoint);surfacePoint.y=terrain.Height(texUV);
                        Vector3 p=surfacePoint;p.y+=s.rootOffset;
                        float clump=ClumpField(p,s.clumpSize,s.seed);
                        if(rng.NextDouble()>Mathf.Lerp(1,clump,s.clumpDensity))continue;
                        float height01=Mathf.Lerp((float)rng.NextDouble(),clump,s.clumpHeight);
                        float layerDensity=terrain.Density(texUV);if(layerDensity<=0 || (layerDensity<1 && maskRandom.NextDouble()>=layerDensity))continue;
                        Color mask=placement.Active?placement.Sample(texUV,Color.white):Color.white;
                        if(placement.Active && !placement.Allows(surfacePoint,mask,maskRandom.NextDouble()))continue;
                        var k=new Vector3Int(Mathf.FloorToInt(p.x/s.tileSize),Mathf.FloorToInt(p.y/s.verticalSlice),Mathf.FloorToInt(p.z/s.tileSize));
                        Vector3 surfaceNormal=s.inheritSurfaceNormal?terrain.Normal(texUV):face;
                        int species=profiles.Length>1?PickSpecies(cumulative,totalWeight,rng.NextDouble()):0;var profile=profiles[species];
                        byte angle=b.useTraits?Orientation(p,s.clumpSize,s.seed,s.clumpOrientation,(float)rng.NextDouble()):(byte)0;
                        if(GrassPlacementMask.HasSpeciesPaint(profile) && SpeciesMaskRandom(surfacePoint,s.seed)>=placement.SpeciesDensity(profile,surfacePoint))continue;
                        if(candidateLimit==0 && b.total>=s.maxBlades)throw new InvalidOperationException("The root limit was reached. For a large landscape, use the Camera renderer with automatic placement, or reduce density.");
                        if(!tiles.TryGetValue(k,out var list))tiles.Add(k,list=new List<Root>());
                        var root=new Root{p=p,h=Mathf.Lerp(profile.heightMin,profile.heightMax,height01)*placement.HeightScale(mask),surface=terrain.ColorAt(texUV),bakedLight=lm.Sample(texUV,surfaceNormal),normal=GrassSurfaceSampler.EncodeNormal(surfaceNormal),species=(byte)species,angle=angle,exposure=wind!=null?wind.Sample(p):GrassWindExposure.Open};
                        list.Add(root);b.total++;
                        if(aggregateSamples!=null)aggregateSamples.Add(new GrassAggregateBuilder.Sample{p=root.p,height=root.h,color=root.surface,exposure=root.exposure,rootTint=GrassSurfaceSampler.WorkingColor(profile.rootColor),tipTint=GrassSurfaceSampler.WorkingColor(profile.tipColor)});
                    }
                    if(aggregateSamples!=null)b.aggregate.AddTriangle(aggregateSamples,face);
                    if(candidateLimit>0 && visited>=candidateLimit)return tiles;
                }
            }
            return tiles;
        }
        // The preview uses exactly the same scatter rules as the bake, but does not
        // construct blocks, atlas textures, scene objects or wind shelter data.
        internal const int PreviewCandidateLimit=8192;
        internal struct PreviewBlade
        {
            internal Vector3 root;
            internal float height,width,bend,angle;
            internal Color baseColor,tipColor,bloomColor;
            internal GrassGeometryFamily family;
            internal GrassPlantGeometry.Template custom;
            internal Color ground;
            internal bool inheritGround;
        }
        internal static List<PreviewBlade> PreviewRoots(IEnumerable<MeshFilter> sources,GrassSettings s,double candidates,out double densityScale,out int visited,IEnumerable<Terrain> terrains=null)
        {
            var profiles=ValidateProfiles(s);
            if(double.IsNaN(candidates)||double.IsInfinity(candidates)||candidates<0)throw new ArgumentException("The preview estimate is invalid. Recheck the sources.");
            // Leave headroom for stochastic rounding on the reduced-density path.
            var b=new Baker{s=s,profiles=profiles,useTraits=profiles.Length>1||s.clumpOrientation>0};
            int candidateLimit=Math.Min(PreviewCandidateLimit,65535/profiles.Where(p=>p.weight>0).Select(b.PreviewVertexCount).DefaultIfEmpty(7).Max());
            densityScale=candidates<=candidateLimit*.75?1d:candidateLimit*.75/candidates;
            var sampler=new GrassSurfaceSampler(s);var placement=new GrassPlacementMask(s,sampler);
            var tiles=ScatterRoots(OrderedSources(sources),b,sampler,placement,null,new System.Random(s.seed),new System.Random(unchecked(s.seed^0x3f2985a1)),null,densityScale,candidateLimit,out visited,OrderedTerrains(terrains));
            var result=new List<PreviewBlade>(b.total);uint id=0;
            foreach(var tile in tiles.OrderBy(t=>t.Key.x).ThenBy(t=>t.Key.y).ThenBy(t=>t.Key.z))
                foreach(var root in tile.Value)
                {
                    var profile=profiles[root.species];float rnd=Random01(id),r2=Random01(id^0x9e3779b9u);id++;
                    var ground=(Color)root.surface;
                    var baseColor=GrassSurfaceSampler.WorkingColor(profile.rootColor);
                    var tipColor=GrassSurfaceSampler.WorkingColor(profile.tipColor);
                    if(s.inheritGroundColor){baseColor=Color.Lerp(baseColor,ground,.65f);tipColor=Color.Lerp(tipColor,ground,.15f);}
                    result.Add(new PreviewBlade{root=root.p,height=root.h,width=Mathf.Lerp(profile.widthMin,profile.widthMax,r2),bend=profile.bend*Mathf.Lerp(.4f,1,r2),angle=(b.useTraits?root.angle/256f:rnd)*2*Mathf.PI,baseColor=baseColor,tipColor=tipColor,family=profile.geometry,custom=profile.geometry==GrassGeometryFamily.Custom?b.Custom(profile)[0]:null,ground=ground,inheritGround=s.inheritGroundColor,bloomColor=GrassSurfaceSampler.WorkingColor(profile.bloomColor)});
                }
            return result;
        }
    }
}
