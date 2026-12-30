"""Read checked-in source for offline assertions; never write or generate Unity assets.

The pass view expands only the shared program include and its pass selector. All
other HLSL directives remain verbatim. Partial-class views join source sections
for historical contracts that span more than one source file.
"""
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[1]
SHADERS = ROOT / "Shaders"
NAMES = ("SilkyGrass", "SilkyGrassCustomPlant", "SilkyGrassField", "SilkyGrassTriangles", "SilkyGrassAggregate")
PARTS = {
    'Editor/Baking/SilkyGrassBaker.cs': [
        'Editor/Baking/SilkyGrassBaker.Buffers.cs',
        'Editor/Baking/SilkyGrassBaker.Scatter.cs',
        'Editor/Baking/SilkyGrassBaker.Build.cs',
        'Editor/Baking/SilkyGrassBaker.Field.cs',
        'Editor/Baking/SilkyGrassBaker.Triangles.cs',
        'Editor/Baking/SilkyGrassBaker.Diagnostics.cs',
    ],
    'Editor/Placement/GrassSurfaceField.cs': [
        'Editor/Placement/GrassSurfaceField.SparseStorage.cs',
        'Editor/Placement/GrassSurfaceField.Compression.cs',
        'Editor/Placement/GrassSurfaceField.Raster.cs',
        'Editor/Placement/GrassSurfaceField.Textures.cs',
        'Editor/Placement/GrassSurfaceField.Cache.cs',
    ],
    'Editor/Inspector/GrassPatchEditor.cs': [
        'Editor/Inspector/GrassPatchEditor.Placement.cs',
        'Editor/Inspector/GrassPatchEditor.Species.cs',
        'Editor/Inspector/GrassPatchEditor.Appearance.cs',
        'Editor/Inspector/GrassPatchEditor.Rendering.cs',
    ],
}


def _program(path, shadow):
    lines = path.read_text().splitlines(keepends=True)[1:]
    stack = []
    active = True
    out = []
    for line in lines:
        t = line.strip()
        if t.startswith(("#if ", "#ifdef ", "#ifndef ")):
            select = t in ("#if defined(SG_SHADOW_PASS)", "#if !defined(SG_SHADOW_PASS)")
            if select:
                stack.append((True, active))
                active = active and (shadow == (t == "#if defined(SG_SHADOW_PASS)"))
                continue
            stack.append((False, active))
        elif t == "#else" and stack and stack[-1][0]:
            active = stack[-1][1] and not active
            continue
        elif t.startswith("#endif"):
            select, parent = stack.pop()
            if select:
                active = parent
                continue
        if active:
            out.append(line)
    assert not stack, path
    return "".join(out)


def read_shader(path):
    """Expand the shared per-family program for source checks / compiler extraction."""
    path = Path(path)
    text = path.read_text()
    shadow = path.name.endswith("Shadow.cginc")
    text = re.sub(r'^\s*#define SG_SHADOW_PASS 1\n', "", text, flags=re.M) if shadow else text
    return re.sub(r'^ *#include "([^"/]+Program\.cginc)"\n',
                  lambda m: _program(path.parent / m[1], shadow), text, flags=re.M)


def forward_only(text):
    """Strip the independently declared ShadowCaster pass for historical hashes."""
    return re.sub(r'^ *// SG_(?:GENERATED_SHADOW|SHADOW_PASS)_BEGIN\n.*?^ *// SG_(?:GENERATED_SHADOW|SHADOW_PASS)_END\n', "", text, flags=re.M | re.S)


def read_source(path, *args, **kwargs):
    path = Path(path)
    # A few historical assertions address a C# type by filename, rather than folder.
    if not path.exists() and path.suffix == ".cs" and path.parent.name in ("Editor", "Runtime"):
        matches = list(path.parent.rglob(path.name))
        if len(matches) == 1:
            path = matches[0]
    if path.suffix == ".shader" or path.name.endswith("Shadow.cginc"):
        return read_shader(path)
    text = path.read_text(*args, **kwargs)
    try:
        rel = str(path.resolve().relative_to(ROOT))
    except ValueError:
        return text
    if rel in PARTS:
        # Read partial declarations in their previous logical order; do not hide source changes.
        fragments = [(ROOT / part).read_text().split("namespace SilkyGrass.Editor\n{\n", 1)[1].split("\n    {\n", 1)[1].rsplit("    }\n}\n", 1)[0] for part in PARTS[rel]]
        if path.name == "GrassPatchEditor.cs":
            pos = text.index("    }\n    [CustomEditor(typeof(SilkyGrassAuthoring))]")
        else:
            pos = text.rindex("    }\n}\n")
        text = text[:pos] + "".join(fragments) + text[pos:]
    return text
