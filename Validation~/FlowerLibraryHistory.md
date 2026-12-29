# Historical flower library refinements

Preview 13 compacts exact duplicate position/normal/colour tuples in lavender and spider lily. Indexed triangle attributes and triangle counts are unchanged. Lavender’s maximum 16-bit near-carrier root capacity increases from 32 to 64 (requested capacity 256); spider lily remains at 32. This is a vertex/packing improvement, not a measured frame-time gain.

Preview 14 collapses submillimetre floret and leaf end rings, tapered tepal roots and anther tips, and removes redundant straight pedicel subdivisions. All original organ components remain, with curved filaments and petal folds intact. Near carrier capacity remains 64 for lavender and increases from 32 to 64 for spider lily (requested capacity 256); runtime timing is unmeasured.

Preview 15 corrects lavender leaf phyllotaxis: opposite pairs alternate by 90 degrees, with modest variation between shoots and nodes. Roots follow the actual stem centerline at each LOD. Vertex and triangle counts, flower spikes and shader code remain unchanged.

Preview 16 corrects curved-parent leaf attachments across six species and makes cosmos leaves opposite in alternating node pairs. Five species keep their exact vertex and triangle counts; cosmos has two complete nodes at near/mid LOD and one at far LOD. Lower-LOD bounds remain contained by the near mesh. See the repository validation report for the remaining visual morphology issues.

Preview 18 replaces the five remaining broadleaf silhouettes with species-specific leaf laminae, including opposite pinnately lobed baby blue eyes, spoon-shaped daisy rosettes, broad ribbed plantain leaves, palmately incised buttercup blades and dissected poppy leaves. Flower geometry is retained and all 15 LOD meshes remain within the previous vertex and triangle budgets.
