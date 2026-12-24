# Flower and groundcover library (preview 18)

Thirteen custom templates are available under **Species → Add built-in preset…** in the existing Grass System inspector. They use ordinary `.wgplant` importer assets in `Editor/Flower Library`, the same public format available to any modeller, not hardcoded shader geometry. They are data-only; do not need to import a sample. Adding a preset creates an independent species recipe, sharing its template asset, and does not change existing density or weights. Set default grass weight to zero for a pure bed. Adjust height and spread as required.

| Species | Height / spread (metres) | Vertices LOD 0/1/2 | Triangles LOD 0/1/2 | Starting pure-bed density (roots/m²) |
|---|---|---|---|---|
| Field Poppy | .312 / .141 | 269/99/77 | 352/96/70 | 36 |
| Baby Blue Eyes | .130 / .084 | 343/185/120 | 400/168/106 | 90 |
| Common Daisy | .111 / .082 | 352/225/107 | 388/208/86 | 115 |
| Meadow Buttercup | .242 / .099 | 323/186/138 | 374/170/122 | 64 |
| White Clover | .118 / .120 | 588/272/160 | 656/244/134 | 55 |
| Garden Cosmos | .488 / .224 | 562/328/208 | 656/300/188 | 16 |
| English Lavender | .360 / .114 | 579/306/168 | 744/336/174 | 12 |
| Sweet Violet | .128 / .134 | 408/173/122 | 510/168/108 | 50 |
| Red Spider Lily | .480 / .270 | 866/466/309 | 950/474/282 | 10 |
| Woodland Fern | .327 / .531 | 805/485/345 | 670/370/260 | 4 |
| Meadow Foxtail | .468 / .400 | 579/264/168 | 688/318/172 | 8 |
| Cotton Grass | .365 / .206 | 753/456/261 | 818/456/274 | 18 |
| Broadleaf Plantain | .095 / .279 | 266/161/140 | 322/154/126 | 15 |

These densities are authoring starting points, not benchmark results. The relatively detailed near meshes prioritize recognisable shape; they are not the final performance-selected variants. Default mixture weights remain low for scattered flowers in ordinary grass. Pigment is linear vertex RGB; foliage has a little ground-colour influence while blooms have none. The actual flower shapes and all three LODs are generated offline from Plant Lab's native surface primitives. Generation and inspection source live in `Tools/FlowerLibrary` at repository root. No runtime dependency on Plant Lab, Three.js or the modelling recipe.

Inspect by adding the presets to a Grass System, enabling planting preview and building. Use the existing saved test range plots if desired. The new Unity integration test loads the actual package templates, checks the decreasing LOD counts and bakes a mixed custom field. It must still be executed in Unity. Offline inspection is static mesh geometry, not a simulation of the material or wind. No shader, runtime, baker, root-placement or carrier change is made in this release.

Collection 02 introduces three-part clover leaves and clustered florets, divided cosmos foliage, clustered lavender spikes, a tilted asymmetric violet corolla, and a leafless spider-lily scape with a multi-flower umbel and filament geometry. LOD simplification reduces organ tessellation first and then some leaflet/floret/stamen counts. Lavender and spider lily are relatively expensive hero groundcover; their recommended density is deliberately low. The flower library remains a data-only extension, not a new renderer.

Collection 03 adds five-frond pinnate ferns, foxtail with three tapered seed spikes, cotton grass with three opaque wool-like seed clusters, and seven-leaf broadleaf plantain rosettes. Their dominant organ axes remain across LODs; pinnae, spikelet details and tuft detail decrease. The cotton grass is a stylized opaque approximation of fibres, not a fine-hair model. For these relatively large templates, use low mixture weights and density; actual carrier costs remain to be measured in Unity.

Preview 13 compacts exact duplicate position/normal/colour tuples in lavender and spider lily. Indexed triangle attributes and triangle counts are unchanged. Lavender’s maximum 16-bit near-carrier root capacity increases from 32 to 64 (requested capacity 256); spider lily remains at 32. This is a vertex/packing improvement, not a measured frame-time gain.

Preview 14 collapses submillimetre floret and leaf end rings, tapered tepal roots and anther tips, and removes redundant straight pedicel subdivisions. All original organ components remain, with curved filaments and petal folds intact. Near carrier capacity remains 64 for lavender and increases from 32 to 64 for spider lily (requested capacity 256); runtime timing is unmeasured.

Preview 15 corrects lavender leaf phyllotaxis: opposite pairs alternate by 90 degrees, with modest variation between shoots and nodes. Roots follow the actual stem centerline at each LOD. Vertex and triangle counts, flower spikes and shader code remain unchanged.

Preview 16 corrects curved-parent leaf attachments across six species and makes cosmos leaves opposite in alternating node pairs. Five species keep their exact vertex and triangle counts; cosmos has two complete nodes at near/mid LOD and one at far LOD. Lower-LOD bounds remain contained by the near mesh. See the repository validation report for the remaining visual morphology issues.

Preview 18 replaces the five remaining broadleaf silhouettes with species-specific leaf laminae, including opposite pinnately lobed baby blue eyes, spoon-shaped daisy rosettes, broad ribbed plantain leaves, palmately incised buttercup blades and dissected poppy leaves. Flower geometry is retained and all 15 LOD meshes remain within the previous vertex and triangle budgets.
