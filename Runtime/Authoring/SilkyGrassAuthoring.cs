using System;
using UnityEngine;
using SilkyGrass.Editor;

namespace SilkyGrass
{
    // Serialized scene recipe only. No execution methods, Udon or renderer dependency.
    [AddComponentMenu("Silky Grass/Grass System")]
    [DisallowMultipleComponent]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "WorldGrass", "WorldGrass.Authoring", "WorldGrassAuthoring")]
    public sealed class SilkyGrassAuthoring : MonoBehaviour
    {
        [SerializeField] internal GrassSettings settings = new GrassSettings();
        [SerializeField, HideInInspector] internal GrassAppearance appearance = new GrassAppearance();
        [SerializeField] internal bool includeChildren = true;
        [SerializeField] internal GameObject[] surfaces = Array.Empty<GameObject>();
        [SerializeField] internal GameObject[] shelters = Array.Empty<GameObject>();
        [SerializeField] internal GameObject[] exclusions = Array.Empty<GameObject>();
        // The editor-only GrassPatch asset holds the grouped generated sub-assets.
        [SerializeField, HideInInspector] internal ScriptableObject outputAsset;
#if UNITY_EDITOR
        void Reset()
        {
            settings.MakeSpeciesDensitiesIndependent();
            // Adding the component to a mesh is the shortest planting workflow.
            if (GetComponentInChildren<MeshFilter>() || GetComponentInChildren<Terrain>()) surfaces = new[] {gameObject};
        }
#endif
    }
}
