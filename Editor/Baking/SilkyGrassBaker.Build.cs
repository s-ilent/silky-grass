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
        internal static GameObject BakePatch(IEnumerable<MeshFilter> sources,GrassSettings s,GrassPatch patch,Action<string,float> progress=null,IEnumerable<Terrain> terrainSources=null)
        {
            var bakeClock=System.Diagnostics.Stopwatch.StartNew();
            progress?.Invoke("Checking settings and scene",0);
            var previous=patch.FindOutput();
            var profiles=ValidateProfiles(s);
            var wind=s.bakeWindExposure?new GrassWindExposure(s):null;
            var extraSpecies=s.species??Array.Empty<GrassSpecies>();
            if(s.useLightVolumes)GrassLightVolumes.Generate(extraSpecies.Any(p=>p.weight>0&&p.geometry==GrassGeometryFamily.Custom));
            var shader=GrassLightVolumes.GetShader(false,s.useLightVolumes);
            if(!shader || !shader.isSupported)throw new InvalidOperationException("Grass shaders are not supported by the current editor graphics device.");
            if(!SystemInfo.SupportsTextureFormat(TextureFormat.RGBAFloat))throw new InvalidOperationException("This graphics device does not support the texture format required for grass data.");
            var b=new Baker{s=s,shader=shader,profiles=profiles,HeightMax=profiles.Max(p=>p.heightMax),WidthMax=profiles.Max(p=>p.widthMax),useTraits=profiles.Length>1||s.clumpOrientation>0,aggregate=s.aggregateLOD?new GrassAggregateBuilder(s):null};var sampler=new GrassSurfaceSampler(s);b.lightmaps=sampler.lightmaps;var maskRandom=new System.Random(unchecked(s.seed^0x3f2985a1));var rng=new System.Random(s.seed);
            foreach(var p in profiles)if(p.weight>0&&p.geometry==GrassGeometryFamily.Custom){if(!p.plantTemplate || !AssetDatabase.Contains(p.plantTemplate))throw new InvalidOperationException("Save the custom plant template for "+p.name+" as a project asset.");b.Custom(p);}
            var filters=OrderedSources(sources);var terrains=OrderedTerrains(terrainSources);
            if(terrains.Any(t=>t.gameObject.scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene()))throw new InvalidOperationException("All Terrain sources must be in the active scene.");
            if(filters.Any(f=>f.gameObject.scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene()))throw new InvalidOperationException("All planting sources must be in the active scene.");
            double setupSeconds=bakeClock.Elapsed.TotalSeconds;
            progress?.Invoke("Analysing planting surfaces",.08f);
            var terrainSnapshots=GrassSurfaceField.Unsupported(s)==null && s.placementStorage!=GrassPlacementStorage.ExplicitRoots && s.placementStorage!=GrassPlacementStorage.TriangleRecords
                ?new Dictionary<Terrain,GrassTerrainSource>():null;
            var candidate=patch.fieldCache;
            var sourceAnalysis=terrainSnapshots!=null && candidate!=null && candidate.CanVerify(patch,previous)
                ?GrassSourceAnalysis.Capture(filters,s,terrains,terrainSnapshots,candidate)
                :GrassSourceAnalysis.Capture(filters,s,terrains,terrainSnapshots);
            GrassPlacementMask placement=null;
            GrassPlacementMask Placement()=>placement??(placement=new GrassPlacementMask(s,sampler));
            double analysisSeconds=bakeClock.Elapsed.TotalSeconds-setupSeconds;
            if(s.placementStorage==GrassPlacementStorage.TriangleRecords || (s.placementStorage==GrassPlacementStorage.Auto && GrassSurfaceField.Unsupported(s)!=null && GrassTrianglePlacement.Unsupported(s)==null))
                return BakeTriangles(b,filters,terrains,patch,previous,sourceAnalysis,sampler,Placement(),progress);
            if(GrassSurfaceField.Requested(s,sourceAnalysis))
            {
                // Prefer fields for ordinary lawns regardless of candidate count.
                // If a single-valued field cannot represent stacked geometry, use
                // procedural triangles, never the oversized explicit-root path.
                try{return BakeField(b,filters,terrains,patch,previous,sourceAnalysis,sampler,progress,bakeClock,setupSeconds,analysisSeconds,terrainSnapshots);}
                catch(GrassSurfaceField.OverlappingSurfacesException) when(s.placementStorage==GrassPlacementStorage.Auto)
                {
                    terrainSnapshots?.Clear();
                    return BakeTriangles(b,filters,terrains,patch,previous,sourceAnalysis,sampler,Placement(),progress);
                }
                catch(GrassSurfaceField.FieldExtentException) when(s.placementStorage==GrassPlacementStorage.Auto)
                {
                    terrainSnapshots?.Clear();
                    return BakeTriangles(b,filters,terrains,patch,previous,sourceAnalysis,sampler,Placement(),progress);
                }
                catch(GrassSurfaceField.EmptyFieldException) when(s.placementStorage==GrassPlacementStorage.Auto)
                {
                    // Sub-texel verges or painted islands may contain eligible triangle area
                    // even if they miss every field sample. Try the geometry representation.
                    terrainSnapshots?.Clear();
                    return BakeTriangles(b,filters,terrains,patch,previous,sourceAnalysis,sampler,Placement(),progress);
                }
            }
            var tiles=ScatterRoots(filters,b,sampler,Placement(),wind,rng,maskRandom,progress,1d,0,out _,terrains);
            if(wind!=null)Debug.Log($"Silky Grass wind exposure: {wind.TriangleCount:N0} occluder triangles, {wind.SampleCount:N0} shared directional samples.");
            if(b.total==0)throw new InvalidOperationException("No grass roots were planted. Check the planting surfaces, material filter, maximum slope, placement mask, painted density and grass blockers.");
            progress?.Invoke("Organising planted roots",.5f);
            int first=0;
            foreach(var tile in tiles.OrderBy(t=>t.Key.x).ThenBy(t=>t.Key.y).ThenBy(t=>t.Key.z))
            {
                foreach(var familyGroup in tile.Value.GroupBy(r=>(family:profiles[r.species].geometry,customId:b.CustomId(profiles[r.species]))).OrderBy(g=>g.Key.family).ThenBy(g=>g.Key.customId))
                {
                var list=familyGroup.ToList();
                if(s.spatialLODOrder)
                {
                    Vector3 origin=b.Origin(tile.Key);
                    list=list.OrderBy(r=>Morton(r,origin,b.Size)).ToList();
                    // Each consecutive group of 16 occupies a local spatial stratum. Strides 4/16 sample every stratum.
                    for(int start=0;start<list.Count;start+=16)for(int i=Mathf.Min(start+15,list.Count-1);i>start;i--){int j=rng.Next(start,i+1);var tmp=list[i];list[i]=list[j];list[j]=tmp;}
                }
                else for(int i=list.Count-1;i>0;i--){int j=rng.Next(i+1);var tmp=list[i];list[i]=list[j];list[j]=tmp;}
                int capacity=b.GroupCapacity(familyGroup.Key.family,familyGroup.Key.customId);
                for(int i=0;i<list.Count;i+=capacity)
                { int n=Mathf.Min(capacity,list.Count-i);b.blocks.Add(new Block{family=familyGroup.Key.family,customId=familyGroup.Key.customId,key=tile.Key,page=i/capacity,id=b.blocks.Count,first=first,roots=list.GetRange(i,n).ToArray()});first+=n; }
                }
            }
            bool committed=false;
            try
            {
                b.root=new GameObject(patch.name);b.root.SetActive(false);
                progress?.Invoke("Packing placement textures",.6f);b.Pack();bool active=true;
                int built=0,backendCount=new[]{GrassBackend.Camera,GrassBackend.Native,GrassBackend.Regional,GrassBackend.Baked}.Count(mode=>(s.backends&mode)!=0);
                void Build(GrassBackend mode,Action<Transform> build)
                {
                    if((s.backends&mode)==0)return;
                    progress?.Invoke("Building "+mode+" renderer",.7f+.2f*built++/Mathf.Max(1,backendCount));
                    var go=b.Group(mode.ToString(),b.root.transform);
                    long oldV=b.carrierVertices,oldI=b.carrierIndices,oldR=b.rendererCount,oldL=b.lookupTexels,oldS=b.submittedSlots;
                    build(go.transform);go.SetActive(active);active=false;
                    Debug.Log($"Silky Grass {mode}: {b.rendererCount-oldR:N0} renderers; {b.carrierVertices-oldV:N0} unique mesh vertices; {b.carrierIndices-oldI:N0} indices; {b.lookupTexels-oldL:N0} camera lookup texels; {b.submittedSlots-oldS:N0} total renderer vertex capacity (before culling/instancing)",go);
                }
                void Families(Transform parent,Action<Transform,List<Block>,string> emit)
                {
                    var groups=b.blocks.GroupBy(x=>(family:x.family,customId:x.customId)).OrderBy(g=>g.Key.family).ThenBy(g=>g.Key.customId).ToArray();
                    foreach(var group in groups)
                    {
                        b.family=group.Key.family;b.customId=group.Key.customId;string label=b.family==GrassGeometryFamily.Ribbon?"global":b.family==GrassGeometryFamily.Custom?"Custom_"+b.customId:b.family.ToString();
                        var destination=groups.Length==1&&b.family==GrassGeometryFamily.Ribbon?parent:b.Group(label,parent).transform;
                        emit(destination,group.ToList(),label);
                    }
                    b.family=GrassGeometryFamily.Ribbon;b.customId=0;
                }
                Build(GrassBackend.Camera,t=>Families(t,(p,g,label)=>b.Camera(p,g,label)));
                Build(GrassBackend.Native,t=>Families(t,(p,g,label)=>b.Native(p,g)));
                Build(GrassBackend.Regional,t=>Families(t,(p,bs,label)=>{int region=0;foreach(var g in bs.GroupBy(x=>new Vector2Int(FloorDiv(x.key.x,s.regionTiles),FloorDiv(x.key.z,s.regionTiles))))b.Camera(b.Group(g.Key.ToString(),p).transform,g.ToList(),(label=="global"?"":label+"_")+"region"+region++,true);}));
                Build(GrassBackend.Baked,t=>Families(t,(p,g,label)=>b.Baked(p,g)));
                if(b.aggregate!=null && b.aggregate.patches.Count>0){progress?.Invoke("Building distant canopy",.9f);b.Aggregate(b.Group("Shared distant aggregate (optional)",b.root.transform).transform);}
                progress?.Invoke("Saving generated assets",.95f);
                // Carry live material settings forward; only bake-dependent fields come from the recipe.
                GrassMaterialGUI.CopyLiveSettings(patch,b.pending.OfType<Material>());
                patch.Commit(b.root,b.pending,previous,b.total,b.blocks.Count,(int)b.rendererCount,sourceAnalysis.fingerprint);committed=true;
                patch.RememberBuildAnalysis(sourceAnalysis,s);
                patch.RememberAppearance();
                if(!patch.SceneManaged)AssetDatabase.SaveAssetIfDirty(patch);
                Debug.Log($"Silky Grass: {b.total:N0} roots, {b.blocks.Count:N0} blocks, raw root payload {b.total*8/1048576.0:F2} MiB ({(b.wideRoots?"RGBA16 UNorm":"2x RGBA8")}), assets {AssetDatabase.GetAssetPath(patch)}",b.root);
                int normalTraitBytes=b.packedNormalTraits?4:
                    (b.traits?(b.traits.graphicsFormat==GraphicsFormat.R8G8_UNorm?2:4):0)+
                    (b.normals?(b.normals.graphicsFormat==GraphicsFormat.R8G8_UNorm?2:4):0);
                int surfaceExposureBytes=b.packedSurfaceExposure?8:(b.surface?4:0)+(b.exposure?4:0);
                int extra=normalTraitBytes+surfaceExposureBytes+(b.bakedLight?b.lightmaps.BytesPerReference:0);
                Debug.Log($"Silky Grass packed attributes: normal/traits {b.packedNormalTraits}, surface/exposure {b.packedSurfaceExposure}.",b.root);
                if(b.useTraits)Debug.Log("Silky Grass species counts: "+string.Join(", ",b.blocks.SelectMany(x=>x.roots).GroupBy(r=>r.species).OrderBy(g=>g.Key).Select(g=>$"{profiles[g.Key].name}: {g.Count():N0}")),b.root);
                Debug.Log($"Silky Grass optional root data: {extra} additional bytes/root, {b.total*extra/1048576.0:F2} MiB raw; color space {QualitySettings.activeColorSpace}.",b.root);return b.root;
            }
            catch
            {
                if(committed){Debug.LogWarning("Silky Grass: bake committed, but a later diagnostic failed.",b.root);return b.root;}
                if(b.root)Object.DestroyImmediate(b.root);
                var retained=new HashSet<Object>(patch.AllGenerated);
                foreach(var o in b.pending)if(o && !retained.Contains(o))
                {
                    // Pending objects are newly allocated. Never destroy an unexpected foreign persistent asset.
                    string objectPath=AssetDatabase.GetAssetPath(o);
                    string patchPath=AssetDatabase.GetAssetPath(patch);
                    // A failed attachment may not yet be classified as a sub-asset.
                    // Pending objects are newly allocated; never touch the container or a foreign asset.
                    if(!string.IsNullOrEmpty(patchPath) && objectPath==patchPath && o!=patch && !AssetDatabase.IsMainAsset(o))Object.DestroyImmediate(o,true);
                    else if(string.IsNullOrEmpty(objectPath) && !EditorUtility.IsPersistent(o))Object.DestroyImmediate(o);
                    else Debug.LogWarning("Silky Grass: kept an unexpected persistent object during rollback: "+o.name,patch);
                }
                AssetDatabase.SaveAssets();throw;
            }
        }
    }
}
