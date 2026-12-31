using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SilkyGrass.Editor
{
    // Only large, immutable procedural ribbon meshes. The key is a versioned
    // vertex/index protocol, not a patch or material identity. One asset per
    // mesh keeps unused cache entries out of scene dependency graphs.
    internal static class GrassCarrierCache
    {
        internal const string Folder="Assets/SilkyGrassGeneratedCarriers";
        const string Version="ribbon-v1";
        // Cache validation per imported asset hash. No Mesh references are held here.
        static readonly Dictionary<string,Hash128> verified=new Dictionary<string,Hash128>(StringComparer.Ordinal);
        internal static bool IsShared(Mesh mesh) => mesh && AssetDatabase.IsMainAsset(mesh) && AssetDatabase.GetAssetPath(mesh).StartsWith(Folder+"/"+Version+"/",StringComparison.Ordinal);
        // Identity must survive a user moving/renaming a cached asset. The only
        // main Mesh assets a committed generation can reference are external carriers.
        internal static bool IsExternal(Mesh mesh) => mesh && AssetDatabase.IsMainAsset(mesh);
        internal static bool Eligible(int lod,int slots) => (long)slots*(7-2*lod)>65535;
        internal static string Key(int lod,int slots,bool half) => $"{SilkyGrassBaker.SharedCarrierPrefix}{Version}_{(half?"half4":"float3")}_{lod}_{slots}";
        static bool Valid(Mesh mesh,string name,int lod,int slots,bool half)
        {
            int count=slots*(7-2*lod);
            if(!mesh || mesh.name!=name || mesh.vertexCount!=count || mesh.subMeshCount!=1 ||
                mesh.indexFormat!=(count>65535?IndexFormat.UInt32:IndexFormat.UInt16) ||
                mesh.vertexBufferCount!=1 || mesh.GetVertexBufferStride(0)!=(half?8:12) ||
                !mesh.HasVertexAttribute(VertexAttribute.Position) ||
                mesh.GetVertexAttributeFormat(VertexAttribute.Position)!=(half?VertexAttributeFormat.Float16:VertexAttributeFormat.Float32) ||
                mesh.GetVertexAttributeDimension(VertexAttribute.Position)!=(half?4:3) ||
                mesh.GetIndexCount(0)!=(uint)(slots*(5-2*lod)*3) || mesh.GetTopology(0)!=MeshTopology.Triangles ||
                mesh.bounds.center!=Vector3.zero || mesh.bounds.size!=Vector3.one)return false;
            var sub=mesh.GetSubMesh(0);
            return sub.baseVertex==0 && sub.indexStart==0 && sub.firstVertex==0 && sub.vertexCount==count &&
                sub.bounds.center==Vector3.zero && sub.bounds.size==Vector3.one;
        }
        static bool ExactPayload(Mesh mesh,string path,int lod,int slots,bool half)
        {
            if(!mesh.isReadable)return false;
            var hash=AssetDatabase.GetAssetDependencyHash(path);
            if(hash.isValid && verified.TryGetValue(path,out var previous) && previous==hash)return true;
            // Check the real native vertex/index streams on the first use after an
            // import or edit. Avoid allocating float vertices or a copied index array.
            try
            {
                int v=7-2*lod,sections=3-lod;
                var pattern=new List<int>();
                for(int j=0;j<sections-1;j++){int a=j*2;pattern.Add(a);pattern.Add(a+2);pattern.Add(a+1);pattern.Add(a+1);pattern.Add(a+2);pattern.Add(a+3);}
                pattern.Add(v-3);pattern.Add(v-1);pattern.Add(v-2);
                using(var data=Mesh.AcquireReadOnlyMeshData(mesh))
                {
                    var m=data[0];var indices=m.GetIndexData<uint>();
                    if(indices.Length!=slots*pattern.Count)return false;
                    if(half)
                    {
                        var codes=m.GetVertexData<ushort>(0);
                        if(codes.Length!=slots*v*4)return false;
                        var zs=new ushort[v];for(int j=0;j<v;j++)zs[j]=Mathf.FloatToHalf((j+lod*8)/32f);
                        ushort w=Mathf.FloatToHalf(1);
                        for(int i=0;i<slots;i++)
                        {
                            ushort x=Mathf.FloatToHalf((i%256)/256f),y=Mathf.FloatToHalf((i/256)/256f);
                            for(int j=0;j<v;j++){int k=(i*v+j)*4;if(codes[k]!=x || codes[k+1]!=y || codes[k+2]!=zs[j] || codes[k+3]!=w)return false;}
                        }
                    }
                    else
                    {
                        var codes=m.GetVertexData<float>(0);
                        if(codes.Length!=slots*v*3)return false;
                        for(int i=0;i<slots;i++)
                        {
                            float x=(i%256)/256f,y=(i/256)/256f;
                            for(int j=0;j<v;j++){int k=(i*v+j)*3;if(codes[k]!=x || codes[k+1]!=y || codes[k+2]!=(j+lod*8)/32f)return false;}
                        }
                    }
                    for(int i=0;i<slots;i++)for(int j=0;j<pattern.Count;j++)if(indices[i*pattern.Count+j]!=(uint)(i*v+pattern[j]))return false;
                }
                if(hash.isValid)verified[path]=hash;
                return true;
            }
            catch(Exception ex){Debug.LogWarning("Silky Grass: could not verify the cached carrier mesh: "+ex.Message);return false;}
        }
        static bool EnsureFolder(string parent,string name)
        {
            string path=parent+"/"+name;
            if(AssetDatabase.IsValidFolder(path))return true;
            // Never replace an unrelated or unloadable asset/folder.
            if(File.Exists(path) || File.Exists(path+".meta") || Directory.Exists(path) || !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path)))return false;
            return !string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent,name)) && AssetDatabase.IsValidFolder(path);
        }
        internal static Mesh[] CleanupCandidates()
        {
            string folder=Folder+"/"+Version;
            if(!AssetDatabase.IsValidFolder(folder))return Array.Empty<Mesh>();
            var meshes=new List<Mesh>();
            foreach(string guid in AssetDatabase.FindAssets("t:Mesh",new[]{folder}))
            {
                string path=AssetDatabase.GUIDToAssetPath(guid);
                if(Path.GetDirectoryName(path)?.Replace('\\','/')!=folder)continue;
                var mesh=AssetDatabase.LoadMainAssetAtPath(path) as Mesh;
                if(!mesh || EditorUtility.IsDirty(mesh))continue;
                string name=mesh.name;var parts=name.Split('_');
                if(parts.Length!=6 || !int.TryParse(parts[4],out int lod) || !int.TryParse(parts[5],out int slots) ||
                    lod<0 || lod>2 || slots<=0 || slots>524288/(7-2*lod) || !Eligible(lod,slots))continue;
                bool half=parts[3]=="half4";
                if(name!=Key(lod,slots,half) || path!=folder+"/"+name+".asset" || !Valid(mesh,name,lod,slots,half))continue;
                if(AssetDatabase.LoadAllAssetsAtPath(path).Any(o=>o && o!=mesh) || !ExactPayload(mesh,path,lod,slots,half))continue;
                meshes.Add(mesh);
            }
            return meshes.Distinct().ToArray();
        }
        // Returns a transient private mesh on an incompatible or occupied cache
        // path. Cache entries are never overwritten, modified, or retired by a bake.
        internal static Mesh GetOrCreate(int lod,int slots,Func<Mesh> create,out bool reused)
        {
            reused=false;
            bool half=SystemInfo.SupportsVertexAttributeFormat(VertexAttributeFormat.Float16,4);
            string name=Key(lod,slots,half),path=Folder+"/"+Version+"/"+name+".asset";
            var existing=AssetDatabase.LoadMainAssetAtPath(path);
            if(existing || File.Exists(path) || File.Exists(path+".meta") || !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path)))
            {
                if(existing is Mesh mesh && Valid(mesh,name,lod,slots,half) && !EditorUtility.IsDirty(mesh) && ExactPayload(mesh,path,lod,slots,half) && !AssetDatabase.LoadAllAssetsAtPath(path).Any(o=>o && o!=mesh)) {reused=true;return mesh;}
                Debug.LogWarning("Silky Grass: incompatible cached carrier mesh; using a one-off mesh: "+path);
                return create();
            }
            var fresh=create();
            if(!EnsureFolder("Assets","SilkyGrassGeneratedCarriers") || !EnsureFolder(Folder,Version))return fresh;
            fresh.name=name;
            if(!Valid(fresh,name,lod,slots,half))return fresh;
            // Do not regenerate or edit an existing asset: older saved scenes may reference it.
            // The creation is independent of the patch transaction. A cancelled bake may
            // leave an unused cache entry, but cannot invalidate any saved output.
            if(File.Exists(path) || File.Exists(path+".meta") || !string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path)))return fresh;
            try
            {
                AssetDatabase.CreateAsset(fresh,path);
                if(AssetDatabase.GetAssetPath(fresh)!=path || AssetDatabase.LoadMainAssetAtPath(path)!=fresh)
                    throw new InvalidOperationException("Could not save the shared carrier mesh.");
                AssetDatabase.SaveAssetIfDirty(fresh);
                // Validate on the next use after serialization, rather than trusting
                // a pre-save buffer view. New meshes came directly from BuildMesh.
                return fresh;
            }
            catch(Exception ex)
            {
                // Never delete or overwrite a persistent mesh on a failed cache write.
                // If it is still transient, the patch can safely own it instead.
                if(!EditorUtility.IsPersistent(fresh) && string.IsNullOrEmpty(AssetDatabase.GetAssetPath(fresh)))
                {
                    Debug.LogWarning("Silky Grass: could not save the cached carrier mesh; using a one-off mesh: "+ex.Message);
                    return fresh;
                }
                throw;
            }
        }
    }
}
