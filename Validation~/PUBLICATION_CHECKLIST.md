# Publication checklist

This is a private preparation checkout, not a published release. The repository root is now the installable package. Do not publish the private Git archive as-is.

## Required before publication

- Approve a project-level licence. The existing Crispy Foliage, TreeGen and Three.js notices do not establish a licence for Silky Grass itself.
- Approve a history sanitization strategy or a clean public source export. The preserved development history contains identifying metadata, workstation details, local paths and conversation-derived attribution. See [relocation validation](REPOSITORY_LAYOUT.md). Preserve a private archival copy before any approved rewrite; review all refs, tags, author/committer metadata and reachable blobs, not just the latest tree. Recheck credentials and external asset redistribution rights before publishing.
- Import the root manifest in a clean Unity 2022.3 Built-in project, run EditMode tests and exercise normal editing/baking without Node or Python. Qualify optional UdonSharp and Light Volumes imports separately. Verify upgrade compatibility and the retained sample program references.
- Perform an authorized PC VRChat test build and validate authoring stripping, bundle dependencies, shadows/depth, stereo, mirrors, interaction and representative frame times and world size. Maintain the preview warning until these results exist.
- Review benchmark reports for redistribution rights and unavailable raw evidence. The retained summary data and historical observations are not current performance certification.
- Add actual approved Unity screenshots for the README and inspector. Generated or CPU study images are not runtime evidence. Publish a real Git URL or package listing only once it exists.

The intended first release is a development preview, not a stable release. Suggested repository description: Procedural opaque grass and groundcover for Unity Built-in Render Pipeline and PC VRChat, with scene authoring, paintable species and script-free camera-relative rendering.
