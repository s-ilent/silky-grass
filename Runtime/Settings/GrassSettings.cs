using System;
using UnityEngine;

// Serialized recipe field layout remains compatible with the previous package.
namespace SilkyGrass.Editor
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "WorldGrass.Editor", "WorldGrass.Authoring", "GrassVertexColorMode")]
    public enum GrassVertexColorMode
    {
        Ignore,
        Albedo,
        [InspectorName("Ambient occlusion (RGB)")] AmbientOcclusionRGB,
        [InspectorName("Ambient occlusion (alpha)")] AmbientOcclusionAlpha,
        [InspectorName("Albedo and ambient occlusion (alpha)")] AlbedoAndAmbientOcclusionAlpha
    }
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "WorldGrass.Editor", "WorldGrass.Authoring", "GrassGeometryFamily")]
    public enum GrassGeometryFamily
    {
        Ribbon=0,
        [InspectorName("Folded blade")] FoldedBlade=1,
        Tuft=2,
        [InspectorName("Seed head")] SeedHead=3,
        Flower=4,
        Rosette=5,
        Custom=6
    }
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "WorldGrass.Editor", "WorldGrass.Authoring", "GrassMaskSource")]
    public enum GrassMaskSource { None, Texture, [InspectorName("Vertex colours")] VertexColors }
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "WorldGrass.Editor", "WorldGrass.Authoring", "GrassPlacementStorage")]
    public enum GrassPlacementStorage { Auto=0, ExplicitRoots=1, SurfaceField=2, TriangleRecords=3 }
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "WorldGrass.Editor", "WorldGrass.Authoring", "GrassBackend")]
    [Flags] public enum GrassBackend { Camera=1, Native=2, Regional=4, Baked=8, All=15 }
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "WorldGrass.Editor", "WorldGrass.Authoring", "GrassPaintStamp")]
    [Serializable] public struct GrassPaintStamp
    {
        public Vector3 center;
        public float radius, strength;
        public bool erase;
    }
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "WorldGrass.Editor", "WorldGrass.Authoring", "GrassSettings")]
    [Serializable] public sealed class GrassSettings
    {
        public GrassBackend backends=GrassBackend.Camera;
        [HideInInspector] public GrassPlacementStorage placementStorage=GrassPlacementStorage.Auto;
        [HideInInspector, Range(.125f,2)] public float fieldResolution=.25f;
        internal const float DenseDensity=512, DenseWidthMin=.016f, DenseWidthMax=.034f, DenseClumpDensity=.20f;
        public float density=DenseDensity, tileSize=2, verticalSlice=2, cameraCellSize=8;
        public float heightMin=.09f, heightMax=.30f, widthMin=DenseWidthMin, widthMax=DenseWidthMax;
        public float maxSlope=50, rootOffset=-.005f;
        public float nearDistance=12, midDistance=24, farDistance=48;
        public int capacity=256, seed=1978, maxBlades=3000000, maxLookupEntries=4000000;
        public int regionTiles=32;
        public bool compactRoots=true, splitPartialBlocks=true, spatialLODOrder=true;
        [Tooltip("Fit carrier capacity to the actual root count at each LOD. Compare with legacy allocation if needed.")] public bool adaptiveCarrierCapacity=true;
        [Tooltip("Split regional carriers by spatial bounds when it substantially reduces view work.")] public bool partitionRegionalViews=true;
        [Tooltip("Build conservative bounds for each draw from the blocks it references.")] public bool tightCarrierBounds=true;
        [Tooltip("Combine compatible optional attributes without losing data. Disable for A/B comparison.")] public bool packAttributes=true;
        [Tooltip("Use specialised shaders for compatible packed data. Disable for comparison or legacy variants.")] public bool specializeDataFormats=true;
        [Tooltip("Share identical camera lists, store single entries inline and use compact lookup maps where supported.")] public bool compactCameraLists=true;
        [Range(0,1)] public float clumpDensity=DenseClumpDensity, clumpHeight=.35f;
        public float clumpSize=1.2f;
        [Range(0,1)] public float clumpOrientation=.35f;
        // Weights select species among the existing candidate roots; density remains global.
        // Legacy recipes use relative weights until converted in the Species editor.
        [HideInInspector] public bool independentSpeciesDensities;
        public float defaultSpeciesWeight=1;
        [HideInInspector] public bool defaultSpeciesPaintFromEmpty;
        [HideInInspector] public GrassPaintStamp[] defaultSpeciesPaintStamps=Array.Empty<GrassPaintStamp>();
        public float TotalDensity => independentSpeciesDensities ? TotalWeight : density;
        public float TotalWeight { get { float total=defaultSpeciesWeight; foreach(var p in species??Array.Empty<GrassSpecies>())if(p!=null)total+=p.weight;return total; } }
        public void MakeSpeciesDensitiesIndependent()
        {
            if(independentSpeciesDensities)return;
            float total=TotalWeight,scale=total>0?density/total:0;
            defaultSpeciesWeight*=scale;
            foreach(var p in species??Array.Empty<GrassSpecies>())if(p!=null)p.weight*=scale;
            independentSpeciesDensities=true;
        }
        public GrassSpecies[] species=Array.Empty<GrassSpecies>();
        // Optional distant canopy; disabled by default until visual validation.
        public bool castShadows=true;
        public bool aggregateLOD=false;
        public bool useLightVolumes=false;
        // Opt in to Unity's per-renderer SH interpolation (including realtime GI).
        public bool receiveLightProbes=false;
        public bool interactiveDeformation=false;
        public bool bakeWindExposure=false;
        public GameObject[] windOccluders=Array.Empty<GameObject>();
        public float windShelterDistance=12, windExposureCellSize=.5f, windSampleHeight=.35f;
        [Range(0,1)] public float windShelterMinimum=.15f;
        public float aggregateDistance=96, aggregateCellSize=1.5f, aggregateMinDensity=48;
        public int aggregateMinRoots=12;
        [Range(.1f,1)] public float aggregateHeight=.55f;
        public bool paintFromEmpty;
        public GrassPaintStamp[] paintStamps=Array.Empty<GrassPaintStamp>();
        public GrassMaskSource maskSource;
        public Texture2D placementMask;
        public Vector2 maskScale=Vector2.one, maskOffset=Vector2.zero;
        public bool maskHeight;
        [Range(.1f,1)] public float maskMinimumHeight=.25f;
        [NonSerialized] public GameObject[] exclusionVolumes=Array.Empty<GameObject>();
        public string materialFilter="";
        public string terrainLayerFilter="";
        public bool inheritGroundColor=true, inheritSurfaceNormal=true, sampleAlbedoTexture=true;
        public GrassVertexColorMode vertexColors=GrassVertexColorMode.Ignore;
        public bool vertexColorsAreSRGB=false;
        public string albedoTextureProperty="";
        public int surfaceTextureLimit=1024;
        [Range(0,1)] public float defaultBladeDetail;
        public Color rootColor=new Color(.18f,.27f,.07f), tipColor=new Color(.53f,.64f,.22f);
    }
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "WorldGrass.Editor", "WorldGrass.Authoring", "GrassSpecies")]
    [Serializable] public sealed class GrassSpecies
    {
        public string name="Long grass", materialFilter="";
        public GrassGeometryFamily geometry;
        public GrassPlantTemplate plantTemplate;
        public Color bloomColor=new Color(.95f,.85f,.55f);
        [HideInInspector] public bool paintFromEmpty;
        [HideInInspector] public GrassPaintStamp[] paintStamps=Array.Empty<GrassPaintStamp>();
        public float weight=1, heightMin=.25f, heightMax=.55f, widthMin=.012f, widthMax=.026f;
        [Range(0,.45f)] public float bend=.27f;
        [Range(0,2)] public float windResponse=1.2f;
        [Range(0,1)] public float bladeDetail;
        public Color rootColor=new Color(.19f,.29f,.09f), tipColor=new Color(.62f,.69f,.31f);
    }
}
