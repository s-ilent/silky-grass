# Silky Grass v0.31.0-preview.30

Branding pass.

## Changes

- Renamed the user-facing package brand from **World Grass** to **Silky Grass**.
- Added the Silky Grass icon to the package and set it as the Package Manager icon.
- Updated user-facing menu paths, dialogs, shader display names and documentation to use the new brand.
- Preserved internal namespaces and the package identifier `com.silent.world-grass` to avoid breaking existing integrations.
- No shader logic, placement data formats or rendering behaviour changes.

## Notes

- Existing generated materials continue to reference the same shader assets by GUID. Rebuilds are not required for functional correctness.
- Sample import paths now use `Assets/Samples/Silky Grass/...` in new imports.
