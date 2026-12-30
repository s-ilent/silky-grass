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

        // Only hierarchy changes trigger a coalesced renderer scan. No mesh data,
        // source analysis, per-frame traversal, shader replacement or runtime work.
        internal static void Refresh()
        {
            queued = false;
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            seen.RemoveWhere(renderer => !renderer);
            var unpickable = new List<GameObject>();
            var visibility = SceneVisibilityManager.instance;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (var root in scene.GetRootGameObjects())
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (seen.Contains(renderer) || !IsCarrier(renderer)) continue;
                    seen.Add(renderer);
                    EditorUtility.SetSelectedRenderState(renderer, EditorSelectedRenderState.Hidden);
                    if (!visibility.IsPickingDisabled(renderer.gameObject, false))
                        unpickable.Add(renderer.gameObject);
                }
            }
            // Respect explicit Hierarchy picking overrides for already seen carriers.
            // Never disable a whole subtree: it may contain user-authored objects.
            if (unpickable.Count != 0) visibility.DisablePicking(unpickable.ToArray(), false);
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
