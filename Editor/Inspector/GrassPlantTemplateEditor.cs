using System;
using UnityEditor;
using UnityEngine;

namespace SilkyGrass.Editor
{
    [CustomEditor(typeof(GrassPlantTemplate))]
    internal sealed class GrassPlantTemplateEditor : UnityEditor.Editor
    {
        UnityEditor.Editor meshPreview;
        Mesh previewMesh;
        int previewLod;
        void OnDisable(){if(meshPreview)DestroyImmediate(meshPreview);}
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();var asset=(GrassPlantTemplate)target;
            EditorGUILayout.HelpBox("Use one opaque triangle submesh with +Y up and the root at the origin. Enable Read/Write and include normals. RGB is pigment; alpha controls ground colour influence. Missing LODs reuse the previous mesh.",MessageType.Info);
            try
            {
                var templates=GrassCustomPlants.Load(asset);
                for(int i=0;i<3;i++)EditorGUILayout.LabelField("LOD "+i,$"{templates[i].vertices.Count:N0} vertices / {templates[i].indices.Count/3:N0} triangles");
                EditorGUILayout.LabelField("Capacity at 256 roots",GrassCustomPlants.Capacity(256,templates).ToString());
            }
            catch(Exception ex){EditorGUILayout.HelpBox(ex.Message,MessageType.Warning);}
            previewLod=EditorGUILayout.Popup("Preview LOD",previewLod,new[]{"LOD 0","LOD 1","LOD 2"});
            var selected=asset.MeshFor(previewLod);
            if(previewMesh!=selected){if(meshPreview)DestroyImmediate(meshPreview);previewMesh=selected;meshPreview=previewMesh?CreateEditor(previewMesh):null;}
            if(meshPreview&&meshPreview.HasPreviewGUI())meshPreview.OnInteractivePreviewGUI(GUILayoutUtility.GetRect(100,220,GUILayout.ExpandWidth(true)),EditorStyles.helpBox);
        }
    }
}
