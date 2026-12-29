# Silky Grass v0.31.0-preview.31 — Full rename

The package identity is now `com.silent.silky-grass`. The repository, C# namespaces and branded classes, assembly definitions, shader filenames and include paths, internal shader macros, generated shader output paths, sample names and plant templates (`.sgplant`) use Silky Grass. The active architecture ledger uses SG issue prefixes with unchanged issue numbers. Historical benchmark outputs and Git history remain intact.

The PNG icon is assigned to the authoring MonoScript; the original SVG is included in Documentation~ so it does not depend on a Unity vector importer.

Upgrade with Unity closed. Replace the previous package, rather than installing both; update manifest and custom assembly/API references. Existing generated Light Volumes shaders need an explicit refresh, which migrates recognized files with AssetDatabase.MoveAsset to retain their GUIDs. The previous `.wgplant` extension remains accepted for user-authored files. Serialized shader material keywords retain their previous identifiers so existing materials and appearance recipes continue to use the same feature bits. No placement data layout or shader computation has changed.

## Validation

- All 32 existing offline check scripts and 5 new branding contracts pass (33 scripts in total).
- All 121 existing imported asset GUIDs retained, except the newly introduced SVG source is moved out of Unity's imported asset tree into Documentation~; no assets referenced its GUID.
- All 17 shader/include files exactly match preview.30 after reversing the identifier and path renames.
- All five generated shadow passes match their forward sources.
- Historical shader digest values remain unchanged; historical comparisons normalize the renamed tokens only.
- Native Unity migration, compilation, Package Manager display, optional UdonSharp sample compilation and actual Light Volumes shader asset migration remain unverified.
