# Getting started

Silky Grass targets Unity 2022.3 LTS, Built-in Render Pipeline, and PC VRChat worlds. Install the package as described in the [README](../README.md).

## 1. Create a Grass System

Choose one or more ground meshes, Terrain objects, or their parent objects in the Hierarchy. Select **GameObject → Silky Grass → Create Grass System**. You can also add the Grass System component via Add Component and assign surfaces manually.

For imported mesh planting sources, enable Read/Write in the mesh importer if necessary. A Unity Terrain does not need to be converted to a mesh or have a TerrainCollider.

Save the scene before building. The editor associates the generated assets with the scene and the system that created them.

## 2. Choose planting settings

| Inspector tab | Use it for |
|---|---|
| Placement | Surfaces, density, slope, clumps, texture and vertex masks, Terrain layers and exclusion models |
| Species | Editable presets, independent species density, per-species masks and custom plant templates |
| Wind | Exposure, shelter meshes and optional interaction receiver |
| Appearance | Colour, material lighting, deformation and surface detail |
| Rendering | Visibility distances, realtime shadows and optional Light Volumes |
| Output | Generated assets, counts, selecting or removing the scene grass |

Start with a single species and the default Camera-relative renderer. The default grass is intentionally dense; adjust density and visibility distances to suit your scene. Use lower densities for larger plants and flowers.

Planting preview is an editor illustration, not the exact final render. Use **Recheck sources** to refresh a stale preview or estimate. It does not continuously rebuild as you work.

## 3. Build

Click **Build Grass** and choose a path for a named data asset inside Assets. Later rebuilds reuse that asset. The system creates a generated child hierarchy and groups its meshes, textures and materials in the linked data asset.

Save your scene after building or rebuilding, so the editor can safely retire the old generated resources. Rebuild is not an Undo operation. Keep custom objects out of the generated hierarchy, which may be replaced on build.

Generated carrier meshes are excluded from Scene view picking and selection highlighting by default. Select the Grass System in the Hierarchy (or its component icon in the Scene view when icons are enabled); clicking on the grass can select the underlying ground. The Hierarchy picking controls can temporarily enable individual carriers again. No rebuild is required for existing grass, and Game view rendering is unchanged. Use **Hide built grass** / **Show built grass** in the Grass System inspector for a Scene-view-only comparison. These controls do not modify the saved grass renderers or player build.

Appearance edits in the system are retained in its recipe. Changing placement, species geometry, planting surface transforms or bake settings requires a rebuild.

## 4. Paint and exclude

- Under Placement, use Painted density to affect all species.
- In Species, select an entry and use **Paint selected species** for local flowers or a different grass type.
- Use texture or vertex-colour masks to author density; red controls density and optional green controls height.
- Assign static model hierarchies as grass blockers. Their projected geometry, rather than just their bounding box, excludes grass. Tiny edge details can be approximate in procedural placement modes.
- Terrain planting can be filtered by comma-separated Terrain Layer names. Terrain holes are respected; Unity's existing detail and tree instances are not replaced.

The brush stores world-space stamps without modifying the original surface. Use Remove Grass to clear an intentionally empty system.

## 5. Lighting, wind and interaction

Adjust the built-in appearance controls first. Enable or disable realtime shadow casting under Rendering and rebuild. Shadows follow the camera-relative coverage, not the entire world.

For VRC Light Volumes, install the compatible upstream 3.x package and enable receiving in Rendering. Use **Tools → Silky Grass → Utilities → Light Volumes → Generate or refresh shaders** after upgrading.

Normal grass does not require Udon. For optional player and vehicle interaction, import the **Interactive Grass (VRChat UdonSharp)** sample, follow its setup instructions and test the resulting behaviour in your target world.

## 6. Update and manage assets

Keep one copy of the package. Back up your project before updates and preserve package metadata. If upgrading the former World Grass package, follow the named-package migration instructions in the [detailed manual](Reference.md).

A copied Grass System has a new ownership relationship: build it into a separate data asset. Don't move the generated hierarchy independently of the source. Keep shared generated carrier assets in `Assets/SilkyGrassGeneratedCarriers` with the project.

Use **Output → Remove Grass** to remove generated output, and **Tools → Silky Grass → Clean Unused Grass Data** to review unused data. Save the scene before cleanup. Do not delete source assets just to remove the authoring component.

## 7. Test your world

Check near and far views, steep surfaces, dense mixed planting, realtime shadows, mirrors and stereo where applicable. Measure the same camera with grass enabled and disabled. Watch frame time, draw submissions and final bundle size rather than relying on the root estimate or editor asset size alone.

The current preview is not yet fully qualified in an actual VRChat build. See [Performance](Performance.md) for the distinction between measured and modelled results.
