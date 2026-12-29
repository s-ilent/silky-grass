# Publication history review

The pre-publication repository was reconstructed into a fresh Git object database after the history rewrite was approved. The original archive and old-to-new commit mapping are retained separately, outside this repository. Neither is part of the publication candidate.

## Scope

- All 110 pre-existing commits, six branches and 52 tags were retained, preserving commit ancestry and timestamps. Thirty annotated tag objects were reconstructed; one validation branch was renamed to use a technical description. Author, committer and tagger identities were normalized to the project contributor identity, with timestamps expressed in UTC.
- Historical text was reviewed for private workstation specifications, local paths and conversation-derived attribution. The rewrite changed 141 text-blob variants and removed historical compiled Python caches that could embed absolute source paths. Benchmark numbers and test outcomes were retained. Existing third-party copyright and licence notices were not rewritten.
- A follow-up pass reviewed references to historical revisions in the current tree and updated five optional plant comparison tools to load templates from both the current and earlier package layouts. Historical snapshots may still contain references to pre-rewrite commit IDs; those IDs are not intended to resolve in this repository.
- A targeted scan of reachable text, commit and tag metadata checked for private machine descriptions, local paths, direct conversation attribution and common credential patterns. The three remaining binary blobs from the original history are package image assets. This is a scoped review rather than a guarantee that all private or restricted material has been detected.

## Verification

The runtime, editor, shader, sample and Unity test files in the current tree are byte-for-byte identical to the relocation baseline. Existing metadata and serialized identities are preserved. New licence documents have their own metadata. The package-layout and branding suites passed all ten targeted checks. Each of the five optional comparison tools successfully resolved a representative historical plant template; the two historical Unity result XML files parse successfully. The complete offline rerun exceeded the execution budget and is not claimed as a fresh pass; the prior relocation's regression evidence is retained. No new Unity import, GPU run or VRChat build was performed.

The project is not published. Remaining release gates are listed in [publication checklist](PUBLICATION_CHECKLIST.md).
