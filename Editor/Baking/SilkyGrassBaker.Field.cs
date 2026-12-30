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
        static GameObject BakeField(Baker b,MeshFilter[] filters,Terrain[] terrains,GrassPatch patch,GameObject previous,GrassSourceAnalysis analysis,GrassSurfaceSampler sampler,Action<string,float> progress,System.Diagnostics.Stopwatch bakeClock,double setupSeconds,double analysisSeconds,Dictionary<Terrain,GrassTerrainSource> terrainSnapshots)
        {
            double begin=bakeClock.Elapsed.TotalSeconds;
            var s=b.s;var plan=GrassSurfaceField.MakePlan(s,analysis);
            if(s.useLightVolumes)GrassLightVolumes.Generate(false,true);
            var fieldShader=GrassLightVolumes.GetFieldShader(s.useLightVolumes);
            var cache=patch.fieldCache;
            // An explicit rebuild of an unchanged recipe is still a full rebuild.
            // Never reuse data from an older/discarded generation or a missing output.
            bool reuse=cache!=null && cache.CanVerify(patch,previous) && cache.Matches(patch,analysis,plan,fieldShader,b.profiles.Length);
            var field=reuse?null:new GrassSurfaceField(plan,s,sampler,new GrassPlacementMask(s,sampler),progress);
            double fieldSetupSeconds=bakeClock.Elapsed.TotalSeconds-begin;
            double rasterBegin=bakeClock.Elapsed.TotalSeconds;
            if(reuse)progress?.Invoke("Reusing verified packed surface field",.2f);
            else{progress?.Invoke("Rasterizing compact surface field",.2f);field.Fill(filters,terrains,terrainSnapshots);}
            terrainSnapshots?.Clear();
            double rasterSeconds=bakeClock.Elapsed.TotalSeconds-rasterBegin;
            bool committed=false;
            try
            {
                b.root=new GameObject(patch.name);b.root.SetActive(false);b.shareProjectCarriers=patch.SceneManaged;
                double packBegin=bakeClock.Elapsed.TotalSeconds;
                Texture2D[] textures=null;
                if(!reuse){progress?.Invoke("Packing surface field textures",.6f);textures=field.Textures(b.pending);}
                double packSeconds=bakeClock.Elapsed.TotalSeconds-packBegin;
                double rendererBegin=bakeClock.Elapsed.TotalSeconds;
                var group=b.Group("Surface Field",b.root.transform);
                var bounds=plan.bounds;bounds.Expand(new Vector3(2*(b.HeightMax+2*b.WidthMax+plan.resolution+.1f),2*(b.HeightMax+Mathf.Abs(s.rootOffset)+plan.resolution*plan.gradient+.1f),2*(b.HeightMax+2*b.WidthMax+plan.resolution+.1f)));
                // World-space carrier bounds cover only the represented field. The same
                // fixed mesh is shared by all draw chunks of a particular size and LOD.
                b.useTraits=false;
                var prototype=reuse?new Material(cache.prototype):new Material(fieldShader);b.Save(prototype,"fieldMaterialTemplate");prototype.hideFlags=HideFlags.None;
                prototype.EnableKeyword("WG_SPECULAR");prototype.SetFloat("_Specular",1);
                if(s.useLightVolumes)GrassLightVolumes.SpecializeMode(prototype);
                if(s.interactiveDeformation)prototype.EnableKeyword("WG_INTERACTION");else prototype.DisableKeyword("WG_INTERACTION");
                if(s.inheritSurfaceNormal)prototype.EnableKeyword("WG_NORMALS");
                if(!reuse){field.BindStorage(prototype,textures);field.BindLightmap(prototype,textures[5]);}
                prototype.SetVector("_FieldGrid",new Vector4(plan.origin.x,plan.origin.y,plan.resolution,1/plan.resolution));
                prototype.SetVector("_FieldSize",new Vector4(plan.width,plan.height,0,0));
                prototype.SetVector("_FieldHeight",new Vector4(plan.baseY,plan.rangeY,plan.gradient,s.rootOffset));
                uint seed=unchecked((uint)s.seed);
                if(!reuse && field.Mixed){prototype.EnableKeyword("WG_FIELD_MIXTURE");prototype.SetTexture("_FieldMixture",textures[3]);prototype.SetTexture("_FieldWeights",textures[4]);}
                prototype.SetVector("_FieldClump",new Vector4(s.clumpHeight,s.clumpOrientation,0,0));
                prototype.SetVector("_Distances",new Vector4(s.nearDistance,s.midDistance,s.farDistance,0));
                prototype.SetFloat("_BoundsWidthMax",b.WidthMax);
                prototype.SetFloat("_GroundColorInfluence",s.inheritGroundColor ? .65f : 0);
                if(!reuse)
                {
                    // Keep the cached material a normal persistent sub-asset.
                    // The authoring UI excludes it by reference, not HideFlags.
                    cache=field.CapturePacked(patch,analysis,prototype,b.pending);
                }
                var maxShare=reuse?cache.maxShare:field.maxShare;
                var paintTextures=reuse?cache.Paint():field.paintTextures;
                var sparse=reuse?cache.Sparse():field.Sparse;
                int index=0;long totalSlots=0,legacyDraws=0,logicalVertices=0;
                int ribbonLimit=GrassSurfaceField.ProductionVertexLimit(GrassSurfaceField.FieldRibbonVertexLimit);
                int positionStride=SystemInfo.SupportsVertexAttributeFormat(VertexAttributeFormat.Float16,4)?8:12;
                long ribbonOldBytes=0,ribbonNewBytes=0;
                long sparseBytes=0,sparseOldSlots=0,sparseOldVertices=0;
                var speciesWindows=new List<(int profile,float spacing,Vector3 distances,GrassSurfaceField.Window[] windows)>();
                for(int pi=0;pi<b.profiles.Length;pi++)
                {
                    float share=maxShare[pi];if(share<=0)continue;
                    float spacing=plan.spacing/Mathf.Sqrt(share);
                    var distances=GrassSpeciesVisibility.Distances(s,b.profiles[pi]);
                    var windows=GrassSurfaceField.PlacementWindows(plan,distances,spacing);totalSlots+=windows.Sum(w=>w.Slots);
                    speciesWindows.Add((pi,spacing,distances,windows));
                }
                int ribbonSpecies=speciesWindows.Count(e=>b.profiles[e.profile].geometry==GrassGeometryFamily.Ribbon);
                if(totalSlots>GrassSurfaceField.MaxSlots)throw new InvalidOperationException("Species mixtures exceed 4 million camera candidate slots. Reduce species densities or shorten Rendering > Visibility distances.");
                // Build one exact logical range per species and LOD before
                // creating renderers. Pair only compatible unpainted ribbons.
                var ranges=new List<(int profile,float spacing,Vector3 distances,GrassSurfaceField.Window window,Vector2Int shape,int total,GrassSparseDispatch.Work work)>();
                foreach(var entry in speciesWindows)
                {
                    var profile=b.profiles[entry.profile];b.family=profile.geometry;b.customId=b.CustomId(profile);
                    foreach(var lodGroup in entry.windows.GroupBy(w=>w.lod))
                    {
                        var ring=lodGroup.ToArray();var window=ring[0];
                        var shape=GrassSurfaceField.RingDimensions(ring);int total=checked((int)ring.Sum(w=>w.Slots));
                        int vpb=b.VerticesPerRoot(window.lod),oldCap=MaxCarrierVertices/vpb;
                        legacyDraws+=ring.Sum(w=>(w.Slots+oldCap-1)/oldCap);logicalVertices+=(long)total*vpb;
                        sparseOldSlots+=total;sparseOldVertices+=(long)total*vpb;
                        if(b.family==GrassGeometryFamily.Ribbon && ribbonSpecies==1)
                            ribbonOldBytes+=GrassFieldDispatch.MeshBytes(GrassSurfaceField.CarrierSlots(total,vpb,ribbonLimit),window.lod,positionStride);
                        GrassSparseDispatch.Work work=null;
                        if(sparse!=null && (ribbonSpecies<=1 || b.family!=GrassGeometryFamily.Ribbon) &&
                            GrassTextureFormats.SupportsSampling(GraphicsFormat.R32_UInt))
                        {
                            float inner=window.lod==0?0:entry.distances[window.lod-1];
                            work=GrassSparseDispatch.Choose(sparse,plan.width,plan.height,plan.resolution,entry.spacing,
                                window.lod,inner,entry.distances[window.lod],total,SystemInfo.maxTextureSize,GrassSparseDispatch.MaxFieldBytes-sparseBytes);
                            if(work!=null)
                            {
                                sparseBytes+=work.Bytes;totalSlots-=total-work.slots;
                                logicalVertices-=(long)(total-work.slots)*vpb;total=work.slots;
                            }
                        }
                        if(b.family==GrassGeometryFamily.Ribbon && ribbonSpecies==1)
                            ribbonNewBytes+=GrassFieldDispatch.MeshBytes(GrassSurfaceField.CarrierSlots(total,vpb,ribbonLimit),window.lod,positionStride)+(work?.Bytes??0);
                        ranges.Add((entry.profile,entry.spacing,entry.distances,window,shape,total,work));
                    }
                }
                // A reduced draw count may make the remaining unique carrier larger.
                // Reject a ribbon plan that increases its raw referenced mesh + work
                // payload across the three LODs. Other systems may still share old meshes.
                if(ribbonNewBytes>ribbonOldBytes)
                {
                    for(int ri=0;ri<ranges.Count;ri++)
                    {
                        var r=ranges[ri];if(r.work==null || b.profiles[r.profile].geometry!=GrassGeometryFamily.Ribbon)continue;
                        int old=checked((int)speciesWindows.First(e=>e.profile==r.profile).windows.Where(w=>w.lod==r.window.lod).Sum(w=>w.Slots));
                        totalSlots+=old-r.total;logicalVertices+=(long)(old-r.total)*(7-2*r.window.lod);sparseBytes-=r.work.Bytes;
                        r.total=old;r.work=null;ranges[ri]=r;
                    }
                }
                foreach(var r in ranges)if(r.work!=null)r.work.Save(b.pending);
                var rangeLookup=ranges.ToDictionary(r=>(r.profile,r.window.lod));
                int previousDraws=0,pairedDraws=0;
                Vector4 Lattice(int pi,float spacing)
                {
                    uint speciesSeed=pi==0?seed:unchecked(seed^(uint)pi*0x9e3779b9u);
                    return new Vector4(spacing,speciesSeed&65535u,speciesSeed>>16,b.profiles[pi].heightMin);
                }
                Vector4 Window(GrassSurfaceField.Window w,int start)=>new Vector4(w.x,w.z,w.direct?-w.width:w.width,start);
                void Emit(int pi,int lod,int start,int slots,int second=-1,int split=0)
                {
                    var entry=rangeLookup[(pi,lod)];var profile=b.profiles[pi];
                    b.family=profile.geometry;b.customId=b.CustomId(profile);
                    var mat=b.Save(new Material(prototype),"fieldMaterial_"+index);mat.hideFlags=HideFlags.None;mat.enableInstancing=false;
                    mat.SetVector("_Distances",GrassSpeciesVisibility.Uniform(entry.distances));
                    mat.SetVector("_FieldLattice",Lattice(pi,entry.spacing));
                    mat.SetFloat("_HeightMax",profile.heightMax);
                    mat.SetVector("_WidthRange",new Vector4(profile.widthMin,profile.widthMax,0,0));
                    mat.SetColor("_RootColor",profile.rootColor);mat.SetColor("_TipColor",profile.tipColor);mat.SetFloat("_Bend",profile.bend);
                    mat.SetFloat("_FieldWindResponse",profile.windResponse);mat.SetColor("_FieldBloom",profile.bloomColor);
                    mat.SetFloat("_FieldSpecies",pi);
                    if(paintTextures.TryGetValue(pi,out var paintData))
                    {
                        mat.EnableKeyword("WG_FIELD_PAINT");mat.SetTexture("_FieldPaint",paintData.texture);
                        mat.SetVector("_FieldPaintRect",paintData.rect);mat.SetFloat("_FieldPaintInitial",paintData.initial);
                    }
                    if(b.family==GrassGeometryFamily.Custom)mat.EnableKeyword("WG_FIELD_CUSTOM");
                    else if(b.family!=GrassGeometryFamily.Ribbon)mat.EnableKeyword("WG_PLANT");
                    mat.SetVector("_FieldWindow",Window(entry.window,start));
                    mat.SetVector("_FieldDispatch",new Vector4(entry.shape.x,entry.shape.y,entry.total,0));
                    if(entry.work!=null)entry.work.Bind(mat);
                    if(second>=0)
                    {
                        var other=rangeLookup[(second,lod)];var p=b.profiles[second];
                        mat.EnableKeyword("WG_FIELD_PAIR");
                        mat.SetVector("_FieldPairLattice",Lattice(second,other.spacing));
                        mat.SetVector("_FieldPairWindow",Window(other.window,0));
                        mat.SetVector("_FieldPairDispatch",new Vector4(other.shape.x,other.shape.y,other.total,0));
                        mat.SetVector("_FieldPairInfo",new Vector4(p.heightMax,second,split,0));
                        mat.SetVector("_FieldPairProfile",new Vector4(p.widthMin,p.widthMax,p.bend,p.windResponse));
                        mat.SetColor("_FieldPairRootColor",p.rootColor);mat.SetColor("_FieldPairTipColor",p.tipColor);
                        pairedDraws++;
                    }
                    Baker.BindBladeDetail(mat,profile.bladeDetail,second>=0?b.profiles[second].bladeDetail:0,b.family==GrassGeometryFamily.Ribbon && lod==0);
                    var mesh=b.SharedCarrier(lod,slots,true);
                    string label=second<0?profile.name:profile.name+" + "+b.profiles[second].name;
                    b.Renderer(group.transform,label+" L"+lod+" / "+index++,mesh,mat,bounds.center,bounds.size);
                }
                // Ribbon LOD distances are identical, but lattice spacing, seed,
                // height, colour and shape remain per species. No mask sharing.
                foreach(var lodGroup in ranges.Where(r=>b.profiles[r.profile].geometry==GrassGeometryFamily.Ribbon).GroupBy(r=>r.window.lod))
                {
                    int lod=lodGroup.Key,v=7-2*lod;
                    var items=lodGroup.Select(r=>new GrassFieldDispatch.Range{profile=r.profile,slots=r.total,pairable=r.work==null && !paintTextures.ContainsKey(r.profile)}).ToArray();
                    previousDraws+=items.Sum(r=>GrassSurfaceField.CarrierDraws(r.slots,v,ribbonLimit));
                    foreach(var draw in GrassFieldDispatch.Plan(items,lod,ribbonLimit,positionStride))
                        Emit(draw.profile,lod,draw.start,draw.slots,draw.secondProfile,draw.split);
                }
                foreach(var entry in ranges.Where(r=>b.profiles[r.profile].geometry!=GrassGeometryFamily.Ribbon))
                {
                    b.family=b.profiles[entry.profile].geometry;b.customId=b.CustomId(b.profiles[entry.profile]);
                    int lod=entry.window.lod,v=b.VerticesPerRoot(lod),limit=GrassSurfaceField.ProductionVertexLimit(GrassSurfaceField.FieldPlantVertexLimit);
                    int slots=GrassSurfaceField.CarrierSlots(entry.total,v,limit);
                    previousDraws+=GrassSurfaceField.CarrierDraws(entry.total,v,limit);
                    for(int start=0;start<entry.total;start+=slots)Emit(entry.profile,lod,start,slots);
                }
                if(sparseBytes>0)Debug.Log($"Silky Grass sparse dispatch: {sparseOldSlots:N0} -> {totalSlots:N0} logical candidate slots; {sparseOldVertices:N0} -> {logicalVertices:N0} logical vertices; {sparseBytes/1048576.0:F2} MiB work lookup.",b.root);
                if(pairedDraws>0)Debug.Log($"Silky Grass species dispatch: {previousDraws:N0} -> {index:N0} field renderers; {pairedDraws:N0} paired draws.",b.root);
                if(reuse || cache==null){b.pending.Remove(prototype);Object.DestroyImmediate(prototype);}
                double rendererSeconds=bakeClock.Elapsed.TotalSeconds-rendererBegin;
                double saveBegin=bakeClock.Elapsed.TotalSeconds;
                progress?.Invoke("Saving generated surface field",.95f);
                GrassMaterialGUI.CopyLiveSettings(patch,b.pending.OfType<Material>().Where(m=>m!=prototype));
                int occupied=reuse?cache.occupied:field.occupied;
                int estimated=(int)Math.Min(int.MaxValue,Math.Round(reuse?cache.expectedRoots:field.expectedRoots));
                patch.Commit(b.root,b.pending,previous,estimated,occupied,(int)b.rendererCount,analysis.fingerprint,cache,reuse);committed=true;
                patch.RememberBuildAnalysis(analysis,s,plan);
                patch.RememberAppearance();if(!patch.SceneManaged)AssetDatabase.SaveAssetIfDirty(patch);
                Debug.Log($"Silky Grass bake timing: {bakeClock.Elapsed.TotalSeconds:F2}s total; setup {setupSeconds:F2}s, source analysis {analysisSeconds:F2}s, field setup {fieldSetupSeconds:F2}s, raster {rasterSeconds:F2}s, texture packing {packSeconds:F2}s, carriers {rendererSeconds:F2}s, save {bakeClock.Elapsed.TotalSeconds-saveBegin:F2}s. Grid {plan.width}x{plan.height} at {plan.resolution:0.###}m.",b.root);
                if(reuse)Debug.Log($"Silky Grass incremental field: reused {cache.assets.Length-1} placement textures; {(cache.baseBytes+cache.lightmapBytes+cache.paintBytes)/1048576.0:F2} MiB; skipped rasterization and compression; {b.rendererCount:N0} renderers.",b.root);
                else
                {
                    Debug.Log($"Silky Grass field: {field.occupied:N0}/{plan.Samples:N0} occupied samples, {field.StorageSamples:N0} stored cells; ~{field.expectedRoots:N0} world roots (procedural); {(field.BaseTextureBytes+field.PaintBytes+field.LightmapBytes+sparseBytes)/1048576.0:F2} MiB field data; {totalSlots:N0} camera candidate slots; {b.rendererCount:N0} renderers.",b.root);
                    Debug.Log($"Silky Grass terrain coverage: {field.bulkHeightSamples:N0} bulk height samples; {field.constantHeightSamples:N0} constant height cells; {field.parallelCoverageSamples:N0} candidate coverage evaluations in batches; {field.directTerrainSamples:N0} directly addressed field centres; {field.flatNormalSamples:N0} accepted flat normals without native queries.",b.root);
                    Debug.Log($"Silky Grass terrain attribute batches: {field.parallelAttributeSamples:N0} samples prepared from snapshots.",b.root);
                    Debug.Log($"Silky Grass raster sampling: {field.coveredSamples:N0} triangle-covered samples, {field.occupied:N0} evaluated surface attributes; {field.coveredSamples-field.occupied:N0} skipped shading attribute evaluations (masked, zero weight or duplicate).",b.root);
                    Debug.Log($"Silky Grass raster staging: {field.RasterCells:N0}/{plan.Samples:N0} allocated payload cells; {field.RasterPayloadBytes/1048576.0:F2} MiB before packing (managed sample arrays only, not peak process memory).",b.root);
                }
                LogDispatch(b,patch,legacyDraws,logicalVertices);
                return b.root;
            }
            catch
            {
                if(committed){Debug.LogWarning("Silky Grass: field bake committed, but a later diagnostic failed.",b.root);return b.root;}
                Rollback(b,patch);throw;
            }
        }
    }
}
