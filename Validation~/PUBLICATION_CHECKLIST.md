# Publication checklist

The repository root is an installable UPM package. This checkout has been prepared for publication but has not been published.

## Completed preparation

- The project uses the MIT License; existing third-party licenses and attribution are retained.
- Development history has been rewritten to remove private machine metadata, identifying paths and conversation-derived attribution. The original history is retained separately as a private archive. See [history review](HISTORY_REVIEW.md).

## Outstanding validation

- Import the root manifest in a clean Unity 2022.3 Built-in project, run EditMode tests and exercise normal editing/baking without Node or Python. Qualify optional UdonSharp and Light Volumes imports separately. Verify upgrade compatibility and the retained sample program references.
- Perform a PC VRChat test build and validate authoring stripping, bundle dependencies, shadows/depth, stereo, mirrors, interaction and representative frame times and world size. Maintain the preview warning until these results exist.
- Review third-party asset redistribution rights and benchmark evidence before publishing. The privacy scan does not guarantee complete confidentiality or establish legal clearance.
- Add actual approved Unity screenshots for the README and inspector. Generated or CPU study images are not runtime evidence. Publish a real Git URL or package listing only once it exists.

The intended first release is a development preview, not a stable release. Suggested repository description: Procedural opaque grass and groundcover for Unity Built-in Render Pipeline and PC VRChat, with scene authoring, paintable species and script-free camera-relative rendering.
