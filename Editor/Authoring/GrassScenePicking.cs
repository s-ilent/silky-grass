using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SilkyGrass.Editor
{
    // Carriers describe procedural work, not selectable mesh geometry. Keep the
    // Scene view's ID buffer and selection outline off these very large meshes.
    // Scene visibility is editor-local; do not change renderer or material assets.
    [InitializeOnLoad]
    internal static class GrassScenePicking
    {
        static readonly HashSet<MeshRenderer> seen = new HashSet<MeshRenderer>();
        static bool queued;

        static GrassScenePicking()
        {
            EditorApplication.hierarchyChanged += QueueRefresh;
            EditorSceneManager.sceneOpened += (_, __) => QueueRefresh();
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode)
                {
                    seen.Clear();
                    QueueRefresh();
                }
            };
            Selection.selectionChanged += HideSelection;
            QueueRefresh();
        }

        internal static void QueueRefresh()
        {
            if (queued || EditorApplication.isPlayingOrWillChangePlaymode) return;
            queued = true;
            EditorApplication.delayCall += Refresh;
        }

        static bool IsCarrier(MeshRenderer renderer)
        {
            if (!renderer || !renderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh ||
                renderer.GetComponent<SilkyGrassAuthoring>()) return false;
            var materials = renderer.sharedMaterials;
            if (materials.Length == 0) return false;
            foreach (var material in materials)
            {
                if (!material || !material.shader) return false;
                string name = material.shader.name;
                if (!name.StartsWith("Silky Grass/Opaque ", StringComparison.Ordinal) &&
                    !name.StartsWith("World Grass/Opaque ", StringComparison.Ordinal)) return false;
            }
            return true;
        }

        // Explicit Scene visibility only; never modify activeSelf, Renderer.enabled
        // or shader properties. Scene visibility does not affect player builds.
        internal static void SetOutputVisibility(GameObject output,bool hidden)
        {
            if(!output || EditorApplication.isPlayingOrWillChangePlaymode)return;
            var visibility=SceneVisibilityManager.instance;
            if(hidden)visibility.Hide(output,true);
            else visibility.Show(output,true);
            SceneView.RepaintAll();
        }

        // Only hierarchy changes trigger a coalesced renderer scan. No mesh data,
        // source analysis, per-frame traversal, shader replacement or runtime work.
        // Register a new generation before returning to the selected Inspector.
        // Do not wait for the next delayed full-scene scan to suppress selection.
        internal static void RegisterOutput(GameObject output)
        {
            if(!output || EditorApplication.isPlayingOrWillChangePlaymode)return;
            RegisterRenderers(output.GetComponentsInChildren<MeshRenderer>(true));
        }

        static void RegisterRenderers(IEnumerable<MeshRenderer> renderers)
        {
            var unpickable=new List<GameObject>();
            var visibility=SceneVisibilityManager.instance;
            foreach(var renderer in renderers)
            {
                if(!renderer || seen.Contains(renderer) || !IsCarrier(renderer))continue;
                seen.Add(renderer);
                EditorUtility.SetSelectedRenderState(renderer,EditorSelectedRenderState.Hidden);
                if(!visibility.IsPickingDisabled(renderer.gameObject,false))unpickable.Add(renderer.gameObject);
            }
            // Respect explicit Hierarchy picking overrides for already seen carriers.
            if(unpickable.Count!=0)visibility.DisablePicking(unpickable.ToArray(), false);
        }

        internal static void Refresh()
        {
            queued = false;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            seen.RemoveWhere(renderer => !renderer);
            RegisterRenderers(SceneRenderers());
        }

        static IEnumerable<MeshRenderer> SceneRenderers()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                    yield return renderer;
            }
        }

        static void HideSelection()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            // Reapply the selected display mode for already known carriers when the
            // Inspector changes selection; this is independent of picking state.
            foreach (var renderer in seen)
                if (renderer) EditorUtility.SetSelectedRenderState(renderer, EditorSelectedRenderState.Hidden);
        }
    }
}
