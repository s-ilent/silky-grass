# Historical custom plant fixture sources

`groundcover_demo.mjs` describes the original tussock, rosette and poppy procedural study. `native_brush.mjs` is the recovered Plant Lab adapter. Both are retained as authoring references, not a required asset pipeline. The original export depended on a Plant Lab context (`T`, `api`, `imp`, `recipe`, `parameters`) and a glTF-to-Unity conversion. The exact historical invocation and conversion settings were not retained in this repository. Reproduction of the three sample fixtures has not been verified.

The authoritative sample inputs are the checked-in `Samples~/TestRange/Custom Plants/*.sgplant` files. Edit these directly or replace them with manually authored templates using the documented public format. The sample scene and importer need neither Node nor Plant Lab. For a fully reproducible native-brush asset pipeline, use the bundled flower library tools instead.
