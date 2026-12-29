# Preview 13 validation

Baseline: preview 12, commit `5fbf422`. Changes are confined to editor recipes, documentation, tests and two bundled custom plant mesh payloads. The runtime, shaders, baker and original grass template files are unchanged.

- `python -m unittest discover -s Checks -p 'check_*.py'`: **213 passed**, including all previous shader hash checks and all six indexed triangle-attribute hashes for the two compacted hero templates.
- `compact.py`: second execution retained byte-identical payloads for both compacted plants.
- Six curated mixtures have valid unique member names, positive weights and nominal candidate/vertex budgets. The source-contract tests cover opt-in replacement, Undo registration and resolution before modification.
- Added `CuratedMixturesAreIndependentAndPreserveOtherSettings` Unity EditMode test for resolution, atomic failure, mixed bake and scene reload. Not executed here; no Unity compilation, rendering or VRChat test is claimed.
- Original geometry generator dependencies were not supplied in this archive. Compaction uses the shipped payloads and is reproducible without those dependencies; full procedural regeneration was not run.
