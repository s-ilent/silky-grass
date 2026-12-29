"""Repository-root UPM layout, serialized references and include resolution.

Unity's built-in assets and the optional Udon program are external by design.
This test is a static package check, not a Unity dependency import.
"""
import json
import re
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PACKAGE = "Packages/com.silent.silky-grass/"
ASSET_DIRS = ("Editor", "Runtime", "Shaders", "Tests", "Samples~", "Third Party Notices")
BUILTINS = {"0000000000000000e000000000000000", "0000000000000000f000000000000000"}
OPTIONAL_UDON = {"c333ccfdd0cbdbc4ca30cef2dd6e6b9b", "4e1b5683397718944b6db7a3dcf4c498"}
UNITY_INCLUDES = {"UnityCG.cginc", "Lighting.cginc", "AutoLight.cginc"}
GUID = re.compile(r"(?:guid:\s*|GUID:)([0-9a-f]{32})")


def assets():
    for folder in ASSET_DIRS:
        yield from (ROOT / folder).rglob("*")


class PackageLayout(unittest.TestCase):
    def test_root_manifest_and_sample_paths(self):
        manifest = json.loads((ROOT / "package.json").read_text())
        self.assertEqual(manifest["name"], "com.silent.silky-grass")
        self.assertEqual(manifest["unity"], "2022.3")
        self.assertFalse((ROOT / "Packages/com.silent.silky-grass/package.json").exists())
        for entry in manifest["samples"]:
            p = ROOT / entry["path"]
            self.assertTrue(p.is_dir(), entry["path"])
            self.assertTrue(p.is_relative_to(ROOT / "Samples~"))
        self.assertTrue((ROOT / manifest["icon"]).is_file())

    def test_license_and_third_party_notices(self):
        manifest = json.loads((ROOT / "package.json").read_text())
        self.assertEqual(manifest["license"], "MIT")
        self.assertIn("Permission is hereby granted", (ROOT / "LICENSE.md").read_text())
        for notice in ("Third Party Notices/Crispy Foliage.txt", "Tools~/FlowerLibrary/vendor/treegen/LICENSE", "Tools~/FlowerLibrary/vendor/three-LICENSE.txt"):
            self.assertTrue((ROOT / notice).is_file(), notice)

    def test_asset_metadata_and_unique_guids(self):
        files = list(assets())
        files += [ROOT / n for n in ("package.json", "README.md", "CHANGELOG.md", "LICENSE.md")]
        files += [ROOT / f for f in ASSET_DIRS if not f.endswith("~")]
        # Imported sample contents keep metadata; the sample container is ignored.
        for p in files:
            if p.name.endswith(".meta") or p.name.startswith("."):
                continue
            if p.parent == ROOT / "Samples~" and p.is_dir():
                # Unity sample roots are copied to a new project folder.
                continue
            self.assertTrue(Path(str(p) + ".meta").is_file(), str(p.relative_to(ROOT)))
        seen = {}
        for p in set(f for f in files if f.suffix == ".meta") | {Path(str(f) + ".meta") for f in files if Path(str(f) + ".meta").is_file()}:
            match = re.search(r"^guid: ([0-9a-f]{32})$", p.read_text(), re.M)
            self.assertIsNotNone(match, p.name)
            self.assertNotIn(match[1], seen, (p.name, seen.get(match[1])))
            seen[match[1]] = p.name

    def test_serialized_reference_resolution(self):
        paths = list(assets())
        known = {m[1] for p in paths if p.suffix == ".meta" and (m := re.search(r"^guid: ([0-9a-f]{32})$", p.read_text(), re.M))}
        # Root and folder metadata can also be referenced by imported assets.
        for p in ROOT.glob("*.meta"):
            known.update(GUID.findall(p.read_text()))
        for p in paths:
            if not p.is_file() or p.suffix not in (".meta", ".unity", ".mat", ".asset", ".prefab", ".asmdef", ".controller", ".anim"):
                continue
            for guid in GUID.findall(p.read_text(errors="replace")):
                if guid in OPTIONAL_UDON:
                    self.assertEqual(p.relative_to(ROOT).as_posix(), "Samples~/InteractiveGrass/SilkyGrassInteraction.asset")
                else:
                    self.assertTrue(guid in known or guid in BUILTINS, (str(p.relative_to(ROOT)), guid))

    def test_shader_include_resolution(self):
        for p in (ROOT / "Shaders").iterdir():
            if p.suffix not in (".shader", ".cginc"):
                continue
            for include in re.findall(r'^\s*#include\s+"([^"]+)"', p.read_text(), re.M):
                if include in UNITY_INCLUDES:
                    continue
                target = ROOT / include[len(PACKAGE):] if include.startswith(PACKAGE) else p.parent / include
                self.assertTrue(target.is_file(), (p.name, include))
