using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace SilkyGrass.Editor
{
    internal sealed class GrassSourceAnalysis
    {
        internal string fingerprint;
        internal double area, candidates, placementBytes;
        internal int meshes, terrains, bytesPerRoot;
        internal Bounds bounds;
        internal bool hasBounds;
        internal float minUp=1;
        void AddTriangle(Vector3 a,Vector3 b,Vector3 c,float mag,float up)
        {
            area+=(double)mag*.5;minUp=Mathf.Min(minUp,up/mag);
            if(!hasBounds){bounds=new Bounds(a,Vector3.zero);hasBounds=true;}
            bounds.Encapsulate(a);bounds.Encapsulate(b);bounds.Encapsulate(c);
        }
        internal void AddTerrainSummary(double terrainArea,float terrainMinUp,Vector3 lo,Vector3 hi)
        {
            area+=terrainArea;minUp=Mathf.Min(minUp,terrainMinUp);
            if(hasBounds){lo=Vector3.Min(lo,bounds.min);hi=Vector3.Max(hi,bounds.max);}
            bounds.SetMinMax(lo,hi);hasBounds=true;
        }
        internal bool ExceedsCandidateBudget(GrassSettings s) => candidates > s.maxBlades;

        // The estimate is an expectation before stochastic rounding and clump thinning.
        // Only root/attribute payload is estimated; headers, lookup tables, geometry,
        // texture row padding and Unity's CPU copies depend on the actual bake.
        internal static int BytesPerRoot(GrassSettings s, bool rg8)
        {
            bool surface=s.inheritGroundColor || s.vertexColors==GrassVertexColorMode.AmbientOcclusionRGB ||
                s.vertexColors==GrassVertexColorMode.AmbientOcclusionAlpha || s.vertexColors==GrassVertexColorMode.AlbedoAndAmbientOcclusionAlpha;
            bool traits=(s.species??Array.Empty<GrassSpecies>()).Any(p=>p!=null&&(p.geometry!=GrassGeometryFamily.Custom||p.weight>0)) || s.clumpOrientation>0;
            int normalTraits=s.packAttributes && s.inheritSurfaceNormal && traits ? 4 :
                ((s.inheritSurfaceNormal?1:0)+(traits?1:0))*(rg8?2:4);
            return 8+(surface?4:0)+(s.bakeWindExposure?4:0)+normalTraits;
        }
        static void Write(BinaryWriter w, Vector3 v){w.Write(v.x);w.Write(v.y);w.Write(v.z);}
        static void Write(BinaryWriter w, Vector2 v){w.Write(v.x);w.Write(v.y);}
        static void Write(BinaryWriter w, Color c){w.Write(c.r);w.Write(c.g);w.Write(c.b);w.Write(c.a);}
        static void WriteTransform(BinaryWriter w,Matrix4x4 matrix){for(int i=0;i<16;i++)w.Write(matrix[i]);}
        static void WriteTexture(BinaryWriter w,Texture2D texture)
        {
            w.Write(texture.width);w.Write(texture.height);w.Write((int)texture.wrapModeU);w.Write((int)texture.wrapModeV);
            w.Write((int)texture.filterMode);w.Write(texture.imageContentsHash.ToString());
            string path=AssetDatabase.GetAssetPath(texture);
            w.Write(string.IsNullOrEmpty(path)?"":AssetDatabase.GetAssetDependencyHash(path).ToString());
            // Procedurally created readable textures can change without a reimport.
            // Imported readable textures also benefit from detecting unsaved edits.
            w.Write(texture.isReadable);
            if(texture.isReadable)
            {
                var raw=texture.GetRawTextureData<byte>();w.Write(raw.Length);
                var chunk=new byte[Math.Min(65536,Math.Max(1,raw.Length))];
                for(int offset=0;offset<raw.Length;offset+=chunk.Length)
                {
                    int count=Math.Min(chunk.Length,raw.Length-offset);
                    Unity.Collections.NativeArray<byte>.Copy(raw,offset,chunk,0,count);w.Write(chunk,0,count);
                }
            }
        }
        // Only hash lightmap dependencies, not read back atlas pixels during estimates.
        static bool WriteLightmap(BinaryWriter w,int index,Vector4 st,bool subtractive)
        {
            var data=GrassGroundLightmap.Find(index);
            if(data==null || !data.lightmapColor)return false;
            w.Write("Baked ground light 1");w.Write(index);w.Write(st.x);w.Write(st.y);w.Write(st.z);w.Write(st.w);
            w.Write((int)LightmapSettings.lightmapsMode);w.Write(subtractive);
            foreach(var texture in new[]{data.lightmapColor,data.lightmapDir})
            {
                w.Write(texture!=null);if(!texture)continue;
                w.Write(texture.width);w.Write(texture.height);w.Write((int)texture.format);w.Write(texture.imageContentsHash.ToString());
                bool persistent=AssetDatabase.TryGetGUIDAndLocalFileIdentifier(texture,out string guid,out long localId);
                w.Write(persistent);if(persistent){w.Write(guid);w.Write(localId);}
                string path=AssetDatabase.GetAssetPath(texture);w.Write(string.IsNullOrEmpty(path)?"":AssetDatabase.GetAssetDependencyHash(path).ToString());
            }
            return true;
        }
        static void WriteMaterial(BinaryWriter w, Material material, GrassSettings s,bool hasUV,Dictionary<Texture2D,string> textures)
        {
            w.Write(material!=null);if(!material)return;
            w.Write(material.name);
            if(!s.inheritGroundColor)return;
            string tint=material.HasProperty("_BaseColor")?"_BaseColor":material.HasProperty("_Color")?"_Color":null;
            w.Write(tint??"");if(tint!=null)Write(w,material.GetColor(tint));
            string property=string.IsNullOrWhiteSpace(s.albedoTextureProperty)?(material.HasProperty("_BaseMap")?"_BaseMap":material.HasProperty("_MainTex")?"_MainTex":null):s.albedoTextureProperty.Trim();
            var texture=s.sampleAlbedoTexture && hasUV && property!=null && material.HasProperty(property)?material.GetTexture(property) as Texture2D:null;
            w.Write(texture!=null);if(!texture)return;
            Write(w,material.GetTextureScale(property));Write(w,material.GetTextureOffset(property));
            if(!textures.TryGetValue(texture,out var digest))
            {
                using(var hash=SHA256.Create())
                using(var crypto=new CryptoStream(Stream.Null,hash,CryptoStreamMode.Write))
                using(var tw=new BinaryWriter(new BufferedStream(crypto,65536)))
                {
                    WriteTexture(tw,texture);tw.Flush();crypto.FlushFinalBlock();
                    digest=BitConverter.ToString(hash.Hash).Replace("-","");
                }
                textures.Add(texture,digest);
            }
            w.Write(digest);
        }
        internal static GrassSourceAnalysis Capture(IEnumerable<MeshFilter> sources, GrassSettings s, IEnumerable<Terrain> terrains=null,Dictionary<Terrain,GrassTerrainSource> terrainSnapshots=null,GrassSurfaceField.PackedCache verifiedCandidate=null)
        {
            if(s==null || !(s.TotalDensity>0) || float.IsInfinity(s.TotalDensity) || !(s.maxSlope>=0 && s.maxSlope<=89))
                throw new InvalidOperationException("Enter a density greater than 0 and a maximum slope below 90°.");
            GrassPlacementMask.Validate(s);
            var boxes=GrassPlacementMask.Boxes(s);
            var filters=SilkyGrassBaker.OrderedSources(sources);
            var orderedTerrains=SilkyGrassBaker.OrderedTerrains(terrains);
            var result=new GrassSourceAnalysis{meshes=filters.Length,terrains=orderedTerrains.Length};
            bool fingerprintOnly=verifiedCandidate!=null;
            var tokens=SilkyGrassBaker.MaterialTokens(s.materialFilter);
            var textures=new Dictionary<Texture2D,string>();
            long cachedTerrainBytes=0;
            const long TerrainSnapshotBudget=256L*1024*1024;
            float slope=Mathf.Cos(s.maxSlope*Mathf.Deg2Rad);
            bool subtractive=GrassGroundLightmap.IsSubtractive();
            using(var hash=SHA256.Create())
            using(var crypto=new CryptoStream(Stream.Null,hash,CryptoStreamMode.Write))
            using(var w=new BinaryWriter(new BufferedStream(crypto,65536)))
            {
                w.Write("SilkyGrass source 1");w.Write((int)QualitySettings.activeColorSpace);w.Write(filters.Length);
                foreach(var template in (s.species??Array.Empty<GrassSpecies>()).Where(p=>p!=null&&p.weight>0&&p.geometry==GrassGeometryFamily.Custom).Select(p=>p.plantTemplate).Distinct())
                {
                    w.Write("Custom plant");w.Write(GrassCustomPlants.AssetId(template));
                    foreach(var t in GrassCustomPlants.Load(template))
                    {
                        w.Write(t.vertices.Count);for(int i=0;i<t.vertices.Count;i++){var v=t.vertices[i];Write(w,(Vector3)v);w.Write(v.w);Write(w,t.normals[i]);Write(w,t.colors[i]);}
                        w.Write(t.indices.Count);foreach(int index in t.indices)w.Write(index);
                    }
                }
                // Order matters: the baker consumes one deterministic RNG stream.
                foreach(var f in filters)
                {
                    var mesh=f.sharedMesh;if(!mesh.isReadable)throw new InvalidOperationException("Mesh "+mesh.name+" is not readable.");
                    var matrix=f.transform.localToWorldMatrix;WriteTransform(w,matrix);
                    var vertices=mesh.vertices;w.Write(vertices.Length);foreach(var v in vertices)Write(w,v);
                    var uv=mesh.uv;w.Write(uv.Length);foreach(var v in uv)Write(w,v);
                    var renderer=f.GetComponent<MeshRenderer>();
                    if(WriteLightmap(w,renderer.lightmapIndex,renderer.lightmapScaleOffset,subtractive)){var uv2=mesh.uv2;w.Write(uv2.Length);foreach(var v in uv2)Write(w,v);}
                    if(s.inheritSurfaceNormal){var normals=mesh.normals;w.Write(normals.Length);foreach(var v in normals)Write(w,v);}
                    if(s.vertexColors!=GrassVertexColorMode.Ignore || s.maskSource==GrassMaskSource.VertexColors){var colors=mesh.colors;w.Write(colors.Length);foreach(var c in colors)Write(w,c);}
                    if(!fingerprintOnly)for(int i=0;i<vertices.Length;i++)vertices[i]=matrix.MultiplyPoint3x4(vertices[i]);
                    bool flipped=matrix.determinant<0;
                    var materials=f.GetComponent<MeshRenderer>().sharedMaterials;w.Write(mesh.subMeshCount);
                    for(int sm=0;sm<mesh.subMeshCount;sm++)
                    {
                        var topology=mesh.GetTopology(sm);w.Write((int)topology);
                        if(topology!=MeshTopology.Triangles)continue;
                        var mat=sm<materials.Length?materials[sm]:null;
                        WriteMaterial(w,mat,s,uv.Length==vertices.Length,textures);
                        var ix=mesh.GetTriangles(sm);w.Write(ix.Length);foreach(int i in ix)w.Write(i);
                        if(!SilkyGrassBaker.MaterialAllowed(tokens,mat) || !HasSpecies(s,mat))continue;
                        GrassPlacementMask.ValidateMesh(s,mesh,uv.Length==vertices.Length,s.maskSource!=GrassMaskSource.VertexColors || mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color));
                        if(fingerprintOnly)continue;
                        for(int i=0;i<ix.Length;i+=3)
                        {
                            Vector3 a=vertices[ix[i]],cross=Vector3.Cross(vertices[ix[i+1]]-a,vertices[ix[i+2]]-a);
                            float mag=cross.magnitude;
                            if(SilkyGrassBaker.AcceptTriangle(cross,mag,flipped,slope))result.AddTriangle(a,vertices[ix[i+1]],vertices[ix[i+2]],mag,flipped?-cross.y:cross.y);
                        }
                    }
                }
                if(orderedTerrains.Length>0)
                {
                    w.Write("Terrain sources 1");w.Write(orderedTerrains.Length);
                    foreach(var t in orderedTerrains)
                    {
                        var terrain=new GrassTerrainSource(t,s);
                        // Bound temporary managed memory for multi-terrain worlds.
                        if(terrainSnapshots!=null && cachedTerrainBytes+terrain.SnapshotBytes<=TerrainSnapshotBudget)
                        {terrainSnapshots.Add(t,terrain);cachedTerrainBytes+=terrain.SnapshotBytes;}
                        terrain.WriteFingerprint(w,WriteTexture);
                        WriteLightmap(w,t.lightmapIndex,t.lightmapScaleOffset,subtractive);
                        if(!terrain.Eligible(s))continue;
                        if(!fingerprintOnly)terrain.Analyze(result,slope);
                    }
                }
                if(s.bakeWindExposure)
                {
                    var wind=GrassWindExposure.OccluderFilters(s);w.Write(wind.Length);
                    foreach(var f in wind)
                    {
                        var mesh=f.sharedMesh;if(!mesh.isReadable)throw new InvalidOperationException("Wind occluder mesh "+mesh.name+" is not readable. Enable Read/Write in its model import settings.");
                        WriteTransform(w,f.transform.localToWorldMatrix);
                        var vertices=mesh.vertices;w.Write(vertices.Length);foreach(var v in vertices)Write(w,v);
                        w.Write(mesh.subMeshCount);
                        for(int sm=0;sm<mesh.subMeshCount;sm++)
                        {
                            var topology=mesh.GetTopology(sm);w.Write((int)topology);if(topology!=MeshTopology.Triangles)continue;
                            var ix=mesh.GetTriangles(sm);w.Write(ix.Length);foreach(int i in ix)w.Write(i);
                        }
                    }
                }
                if(GrassPaintMask.Active(s))
                {
                    w.Write("Painted density");w.Write(s.paintFromEmpty);
                    var stamps=s.paintStamps??Array.Empty<GrassPaintStamp>();w.Write(stamps.Length);
                    foreach(var stamp in stamps){Write(w,stamp.center);w.Write(stamp.radius);w.Write(stamp.strength);w.Write(stamp.erase);}
                }
                if(GrassPlacementMask.HasSpeciesPaint(s))
                {
                    w.Write("Species paint 1");
                    var profiles=SilkyGrassBaker.ValidateProfiles(s);w.Write(profiles.Length);
                    foreach(var p in profiles)
                    {
                        w.Write(p.paintFromEmpty);var stamps=p.paintStamps??Array.Empty<GrassPaintStamp>();w.Write(stamps.Length);
                        foreach(var stamp in stamps){Write(w,stamp.center);w.Write(stamp.radius);w.Write(stamp.strength);w.Write(stamp.erase);}
                    }
                }
                if(s.maskSource!=GrassMaskSource.None)
                {
                    w.Write("Placement mask");w.Write((int)s.maskSource);
                    if(s.maskSource==GrassMaskSource.Texture){WriteTexture(w,s.placementMask);Write(w,s.maskScale);Write(w,s.maskOffset);}
                    w.Write(s.maskHeight);w.Write(s.maskMinimumHeight);
                }
                if(boxes.Length!=0)
                {
                    w.Write("Exclusion boxes");w.Write(boxes.Length);
                    foreach(var box in boxes){WriteTransform(w,box.worldToLocal);Write(w,box.center);Write(w,box.size);}
                }
                new GrassModelBlockers(s,false).WriteFingerprint(w);
                w.Flush();crypto.FlushFinalBlock();result.fingerprint=BitConverter.ToString(hash.Hash).Replace("-","");
            }
            if(fingerprintOnly)
            {
                // The recipe was already checked by the caller. A changed source
                // requires new area/bounds, never stale cached geometry.
                if(result.fingerprint!=verifiedCandidate.fingerprint)
                {
                    terrainSnapshots?.Clear();
                    return Capture(filters,s,orderedTerrains,terrainSnapshots);
                }
                verifiedCandidate.RestoreAnalysis(result);
            }
            result.candidates=result.area*s.TotalDensity;
            result.bytesPerRoot=BytesPerRoot(s,GrassTextureFormats.SupportsSampling(GraphicsFormat.R8G8_UNorm));
            result.placementBytes=result.candidates*result.bytesPerRoot;
            return result;
        }
        static bool HasSpecies(GrassSettings s,Material mat) => s.defaultSpeciesWeight>0 ||
            (s.species??Array.Empty<GrassSpecies>()).Any(p=>p!=null && p.weight>0 && SilkyGrassBaker.Matches(p.materialFilter,mat?mat.name:""));
    }
}
