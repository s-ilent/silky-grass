# Editor acceptance checklist — 0.26

Run in a disposable Unity 2022.3 Built-in project first. The new inspector has not been rendered or compiled in Unity in the offline development environment.

- Import the package and verify clean C# and shader compilation (including optional generated Light Volumes shader variants).
- Create example surfaces; save the scene; create a Grass Patch via the Hierarchy context menu. Confirm all six tabs fit a normal and narrow Inspector, in light/dark skins, and tooltips appear. Build action stays above tabs. Try Undo on density, species, and surface-reference edits.
- Confirm source mesh bounds are drawn only while the inspector's Show Bounds option is enabled. Change Hierarchy selection and reopen the asset; source/shelter references should persist. Test child mesh inclusion and a missing source reference. A non-readable source should give an actionable error.
- Add and edit a species preset and copy it into two patches. Verify copying does not link subsequent edits. Build mixed species and compare against v0.23 with the same settings.
- Inspect the Project asset: generated meshes, textures and materials should be sub-assets of the selected named Grass Patch; verify one active rendering backend and no required scene authoring component. Verify patch-wide material changes affect every applicable material; verify independent canopy settings and matching action.
- Rebuild after changing density. Before scene save, old sub-assets should still exist. Save the scene, wait for the normal editor delay call, verify only current generated assets remain and scene still renders after reopening. Repeat rebuild and discard scene changes instead; the prior saved grass must still render and rebuilding must reconcile the patch. Confirm failures before commit preserve old output, and no unrelated assets are touched. Repeated rebuild without scene save may temporarily retain earlier generations.
- Test generated root moved into a hierarchy with unrelated meshes/components and duplicate scene usage; rebuild should refuse ambiguous ownership. Keep custom objects outside generated roots. Avoid reusing generated assets in other scenes; closed-scene references are not tracked.
- Rebuild with each renderer and optional canopy, switch Light Volumes receiver modes, toggle interaction and precision options, and confirm old v0.23 grass continues to render with the new material inspector. Run the existing benchmark sample if desired.
- Build a PC player / VRChat test world. Verify sub-asset mesh/material/texture references survive the build and the editor-only authoring asset does not require a runtime behaviour. Test stereo, shadows and mirrors.

## Transmission

- With Transmission off, compare against v0.24 in the same scene. Enable it in Appearance > Lighting and orbit around a directional light; the backlit side should brighten, while the grass remains opaque. Compare both sides of a single blade, including in stereo and mirrors.
- Adjust shadow strength between zero and one under a building; diffuse shadows must remain unchanged. Test coloured sunlight, orthographic Scene view, and mixed-precision/relative geometry variants.
- Enable the distant canopy, use Match blade settings and traverse the far transition. Check for distracting brightness changes; individual blade normals and aggregate geometry are not identical.
- Rebuild and reopen the patch, verify colour, strength and keyword persist. Try an older material, generated Light Volumes shaders, and multi-material editing.

## Coverage and specular

- Create a new patch on the same test plane using the old and new defaults (128 vs 512 candidates/m²). Compare top-down and eye-height views, both sides of blade planes, root colour, silhouette and GPU frame time. Use Placement > Use dense grass defaults on an older patch; verify other settings survive rebuild. Save/reopen.
- Switch specular off/on in Appearance > Lighting. Orbit the main light: highlights should be untinted, appear on the viewing side, respond to roughness, and be absent in full shadow. Check front/back illumination separately from Transmission. Test combined transmission and specular, FP16 and camera-relative projection.
- Test stereo, mirrors, orthographic editor view and 12–48 m default LOD transitions. Distant highlights should broaden/fade rather than flashing; the aggregate canopy must not acquire a glossy sheet. Check shader variant stripping in a real VRChat build.
