using System;
using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace SilkyGrass.Editor
{
    // Optional interchange format for offline generators. FBX users can assign ordinary
    // Unity Mesh assets instead; both routes use the exact same template validation.
    [ScriptedImporter(1,new[]{"sgplant","wgplant"})]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "WorldGrass.Editor", "WorldGrass.Editor", "GrassPlantFileImporter")]
    public sealed class GrassPlantFileImporter : ScriptedImporter
    {
        [Serializable] sealed class Level { public Vector3[] positions,normals; public Color[] colors; public int[] indices; }
        [Serializable] sealed class FileData { public int version; public bool colorsAreSRGB; public Level[] lods; }
        public override void OnImportAsset(AssetImportContext ctx)
        {
            var data=JsonUtility.FromJson<FileData>(File.ReadAllText(ctx.assetPath));
            if(data==null || data.version!=1 || data.lods==null || data.lods.Length<1 || data.lods.Length>3)throw new InvalidDataException("The .sgplant file must use version 1 and contain one to three LODs.");
            var template=ScriptableObject.CreateInstance<GrassPlantTemplate>();template.name=Path.GetFileNameWithoutExtension(ctx.assetPath);template.colorsAreSRGB=data.colorsAreSRGB;
            var meshes=new Mesh[data.lods.Length];
            try
            {
                for(int i=0;i<meshes.Length;i++)
                {
                    var l=data.lods[i];
                    if(l==null || l.positions==null || l.normals==null || l.indices==null || l.positions.Length<3 || l.positions.Length>GrassCustomPlants.MaxVertices || l.normals.Length!=l.positions.Length || (l.colors!=null && l.colors.Length!=0 && l.colors.Length!=l.positions.Length))throw new InvalidDataException("LOD "+i+" has invalid vertex data.");
                    if(l.indices.Length<3 || l.indices.Length%3!=0 || Array.Exists(l.indices,x=>x<0||x>=l.positions.Length))throw new InvalidDataException("LOD "+i+" has invalid indices.");
                    var mesh=new Mesh{name=template.name+" LOD "+i,indexFormat=IndexFormat.UInt16};meshes[i]=mesh;
                    mesh.vertices=l.positions;mesh.normals=l.normals;if(l.colors!=null && l.colors.Length!=0)mesh.colors=l.colors;
                    mesh.SetIndices(l.indices,MeshTopology.Triangles,0);mesh.RecalculateBounds();
                }
                template.lod0=meshes[0];if(meshes.Length>1)template.lod1=meshes[1];if(meshes.Length>2)template.lod2=meshes[2];
                GrassCustomPlants.Load(template); // fail before registering any sub-assets
                for(int i=0;i<meshes.Length;i++)ctx.AddObjectToAsset("lod"+i,meshes[i]);
                ctx.AddObjectToAsset("template",template);ctx.SetMainObject(template);
            }
            catch
            {
                foreach(var m in meshes)if(m)Object.DestroyImmediate(m);
                if(template)Object.DestroyImmediate(template);
                throw;
            }
        }
    }
}
