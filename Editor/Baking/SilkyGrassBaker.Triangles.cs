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
        static GameObject BakeTriangles(Baker b,MeshFilter[] filters,Terrain[] terrains,GrassPatch patch,GameObject previous,
            GrassSourceAnalysis analysis,GrassSurfaceSampler sampler,GrassPlacementMask placement,Action<string,float> progress)
        {
            var s=b.s;string unsupported=GrassTrianglePlacement.Unsupported(s);if(unsupported!=null)throw new InvalidOperationException(unsupported);
            if(s.useLightVolumes)GrassLightVolumes.Generate(false,false,true);
            var shader=GrassLightVolumes.GetTriangleShader(s.useLightVolumes);
            var triangles=new GrassTrianglePlacement(s,b.profiles,sampler,placement,progress);
            progress?.Invoke("Preparing procedural triangle records",.2f);triangles.Fill(filters,terrains);
            bool committed=false;
            try
            {
                b.root=new GameObject(patch.name);b.root.SetActive(false);b.useTraits=false;b.shareProjectCarriers=patch.SceneManaged;
                var group=b.Group("Triangle Records",b.root.transform);
                var packed=triangles.PackRecords();
                var records=b.FloatTexture(packed.records,"triangleRecords");
                long bytes=(long)records.width*records.height*16,totalSlots=0,legacyDraws=0,logicalVertices=0;int index=0;
                Texture2D bakedLight=null;if(packed.bakedLight!=null){int w=Mathf.Min(AtlasWidth,Mathf.NextPowerOfTwo(Mathf.Max(1,packed.triangleCount))),h=(packed.triangleCount+w-1)/w;var data=packed.bakedLight;Array.Resize(ref data,w*h);bakedLight=b.Save(sampler.lightmaps.Texture(w,h,data,"triangleLightmapAddress"),"triangleLightmapAddress");bytes+=(long)w*h*sampler.lightmaps.BytesPerReference;}
                uint seed=unchecked((uint)s.seed);
                int VertexLimit(int pi)=>GrassSurfaceField.ProductionVertexLimit(b.profiles[pi].geometry==GrassGeometryFamily.Ribbon?GrassSurfaceField.TriangleVertexLimit:GrassSurfaceField.FieldPlantVertexLimit);
                var windowMaps=new Dictionary<string,Texture2D>();
                foreach(var bucket in triangles.Pack(pi=>GrassSpeciesVisibility.Distances(s,b.profiles[pi]),
                    (pi,lod)=>b.profiles[pi].geometry==GrassGeometryFamily.Custom?b.Custom(b.profiles[pi])[lod].vertices.Count:GrassPlantGeometry.VertexCount(b.profiles[pi].geometry,lod),
                    VertexLimit,pi=>b.profiles[pi].geometry!=GrassGeometryFamily.Ribbon && b.profiles[pi].geometry!=GrassGeometryFamily.FoldedBlade && b.profiles[pi].geometry!=GrassGeometryFamily.Tuft))
                {
                    progress?.Invoke("Packing triangle work blocks",.65f);
                    var headers=b.PairTexture(bucket.headers,"triangleTileHeaders_"+index);
                    var works=b.PairTexture(bucket.works,"triangleWork_"+index);
                    bytes+=(headers.format==TextureFormat.RGFloat?8L:16L)*headers.width*headers.height+(works.format==TextureFormat.RGFloat?8L:16L)*works.width*works.height;
                    var profile=b.profiles[bucket.profile];b.family=profile.geometry;b.customId=b.CustomId(profile);
                    var distances=GrassSpeciesVisibility.Distances(s,profile);var windows=bucket.windows;
                    // Every work block references a triangle within one tile of its
                    // centroid. Bounds contain the actual geometry (not the carrier codes).
                    float tile=GrassTrianglePlacement.TileSize,pad=b.HeightMax+2*b.WidthMax+.1f;
                    var lo=new Vector3((bucket.origin.x-1)*tile-pad,analysis.bounds.min.y-Mathf.Abs(s.rootOffset)-pad,(bucket.origin.y-1)*tile-pad);
                    var hi=new Vector3((bucket.origin.x+bucket.width+1)*tile+pad,analysis.bounds.max.y+Mathf.Abs(s.rootOffset)+pad,(bucket.origin.y+bucket.height+1)*tile+pad);
                    var bounds=new Bounds((lo+hi)*.5f,hi-lo);var pivot=bounds.center;bounds.center=Vector3.zero;
                    var prototype=b.Save(new Material(shader),"triangleTemplate");
                    prototype.EnableKeyword("WG_SPECULAR");prototype.SetFloat("_Specular",1);
                    if(s.useLightVolumes)GrassLightVolumes.SpecializeMode(prototype);
                    if(s.interactiveDeformation)prototype.EnableKeyword("WG_INTERACTION");
                    if(s.inheritSurfaceNormal)prototype.EnableKeyword("WG_NORMALS");
                    if(GrassSurfaceField.UsesSurfaceColor(s))prototype.EnableKeyword("WG_SURFACE");
                    if(b.family==GrassGeometryFamily.Custom)prototype.EnableKeyword("WG_FIELD_CUSTOM");
                    else if(b.family!=GrassGeometryFamily.Ribbon)prototype.EnableKeyword("WG_PLANT");
                    sampler.lightmaps.Bind(prototype,bakedLight);
                    prototype.SetTexture("_TriRecords",records);prototype.SetTexture("_TriHeaders",headers);prototype.SetTexture("_TriWork",works);
                    prototype.SetVector("_TriGrid",new Vector4(bucket.origin.x,bucket.origin.y,bucket.width,bucket.height));
                    prototype.SetVector("_TriAtlas",new Vector4(records.width,headers.width,works.width,bucket.peak));
                    prototype.SetVector("_TriControl",new Vector4(bucket.capacity,s.rootOffset,s.clumpSize,s.clumpDensity));
                    prototype.SetVector("_FieldLattice",new Vector4(-packed.speciesOffset,seed&65535u,seed>>16,profile.heightMin));
                    prototype.SetVector("_FieldClump",new Vector4(s.clumpHeight,s.clumpOrientation,0,0));
                    prototype.SetVector("_Distances",GrassSpeciesVisibility.Uniform(distances));
                    prototype.SetFloat("_BoundsWidthMax",b.WidthMax);prototype.SetFloat("_HeightMax",profile.heightMax);
                    prototype.SetVector("_WidthRange",new Vector4(profile.widthMin,profile.widthMax,0,0));
                    prototype.SetColor("_RootColor",profile.rootColor);prototype.SetColor("_TipColor",profile.tipColor);prototype.SetFloat("_Bend",profile.bend);
                    prototype.SetFloat("_FieldWindResponse",profile.windResponse);prototype.SetColor("_FieldBloom",profile.bloomColor);
                    prototype.SetFloat("_GroundColorInfluence",s.inheritGroundColor ? .65f : 0);
                    // Tiny regions are cheaper to enumerate directly than to scan a
                    // large camera window. Each LOD still uses exactly the same rank IDs.
                    var bucketWindows=GrassTrianglePlacement.BucketWindows(bucket.width,bucket.height,windows);
                    foreach(var ring in GrassTrianglePlacement.DispatchGroups(bucketWindows,bucket.peak,bucket.capacity))
                    {
                        var window=ring[0];
                        bool direct=GrassTrianglePlacement.DirectWindow(bucket.width,bucket.height,windows.Where(w=>w.lod==window.lod));
                        long slots=ring.Sum(w=>w.Slots)*bucket.peak*(bucket.capacity>>(2*window.lod));
                        if(slots>=GrassTrianglePlacement.MaxExactIndex)throw new InvalidOperationException("Triangle camera window exceeds its candidate precision budget. Reduce density or visibility distances.");
                        totalSlots+=slots;
                        int vpb=b.VerticesPerRoot(window.lod),oldCap=MaxCarrierVertices/vpb;
                        long perTile=(long)bucket.peak*(bucket.capacity>>(2*window.lod));
                        legacyDraws+=ring.Sum(w=>(w.Slots*perTile+oldCap-1)/oldCap);logicalVertices+=slots*vpb;
                        // Tight windows may contain many strips. Concatenate their
                        // tile coordinates, not their root candidates. Single rects
                        // (including fixed local regions) still need no offset texture.
                        Texture2D map=null;
                        if(ring.Length>1)
                        {
                            string key=string.Join(";",ring.Select(w=>$"{w.x},{w.z},{w.width},{w.height}"));
                            if(!windowMaps.TryGetValue(key,out map))
                            {
                                var offsets=new Color[checked((int)ring.Sum(w=>w.Slots))];int cursor=0;
                                foreach(var w in ring)for(int z=0;z<w.height;z++)for(int x=0;x<w.width;x++)
                                    offsets[cursor++]=new Color(w.x+x,w.z+z,0,0);
                                map=b.PairTexture(offsets,"triangleWindow_"+windowMaps.Count);windowMaps.Add(key,map);
                                bytes+=(map.format==TextureFormat.RGFloat?8L:16L)*map.width*map.height;
                            }
                        }
                        int count=GrassSurfaceField.CarrierSlots(slots,vpb,VertexLimit(bucket.profile));
                        var mesh=b.SharedCarrier(window.lod,count,true);
                        for(long start=0;start<slots;start+=count)
                        {
                            var mat=b.Save(new Material(prototype),"triangleMaterial_"+index);
                            Baker.BindBladeDetail(mat,profile.bladeDetail,0,b.family==GrassGeometryFamily.Ribbon && window.lod==0);
                            mat.enableInstancing=false;
                            mat.SetVector("_TriWindow",new Vector4(window.x,window.z,direct?-window.width:window.width,start));
                            mat.SetVector("_TriDispatch",new Vector4(map?map.width:0,slots,0,0));
                            if(map)mat.SetTexture("_TriWindowMap",map);
                            b.Renderer(group.transform,profile.name+" L"+window.lod+" / "+index++,mesh,mat,pivot,bounds.size);
                        }
                    }
                    b.pending.Remove(prototype);Object.DestroyImmediate(prototype);
                }
                progress?.Invoke("Saving generated triangle placement",.95f);
                GrassMaterialGUI.CopyLiveSettings(patch,b.pending.OfType<Material>());
                patch.Commit(b.root,b.pending,previous,(int)Math.Min(int.MaxValue,Math.Round(triangles.expectedRoots)),packed.triangleCount,(int)b.rendererCount,analysis.fingerprint);committed=true;
                patch.RememberBuildAnalysis(analysis,s);
                patch.RememberAppearance();if(!patch.SceneManaged)AssetDatabase.SaveAssetIfDirty(patch);
                Debug.Log($"Silky Grass triangles: {packed.triangleCount:N0} stored surface records / {triangles.ProfileRecordCount:N0} profile records; {triangles.workCount:N0} work blocks; ~{triangles.expectedRoots:N0} world roots (procedural); {bytes/1048576.0:F2} MiB placement atlases; {totalSlots:N0} total allocated camera slots across regions; {b.rendererCount:N0} renderers.",b.root);
                LogDispatch(b,patch,legacyDraws,logicalVertices);
                return b.root;
            }
            catch
            {
                if(committed){Debug.LogWarning("Silky Grass: triangle bake committed, but a later diagnostic failed.",b.root);return b.root;}
                Rollback(b,patch);throw;
            }
        }
    }
}
