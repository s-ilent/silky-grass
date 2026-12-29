"""Shared forward/shadow geometry contracts. Unity rendering still needs testing."""
from source_view import read_source
import unittest
from pathlib import Path
from plant_variant import raw_forward_only as forward_only
from source_view import NAMES, SHADERS, read_shader

class ShadowPasses(unittest.TestCase):
    def test_every_grass_shader_has_shared_caster(self):
        for name in NAMES:
            shader=read_source((SHADERS/(name+'.shader')))
            raw=(SHADERS/(name+'.shader')).read_text()
            wrapper=(SHADERS/(name+'Shadow.cginc')).read_text()
            inc=read_shader(SHADERS/(name+'Shadow.cginc'))
            program=(SHADERS/(name+'Program.cginc')).read_text()
            # Both passes include the same authoritative deformation program.
            self.assertIn('#include "'+name+'Program.cginc"',raw)
            self.assertIn('#include "'+name+'Program.cginc"',wrapper)
            self.assertIn('#define SG_SHADOW_PASS 1',wrapper)
            self.assertEqual(program.count('v2f vert(appdata v)'),1)
            self.assertNotIn('v2f vert(appdata v)',raw)
            self.assertNotIn('v2f vert(appdata v)',wrapper)
            self.assertEqual(shader.count('"LightMode"="ShadowCaster"'),1,name)
            self.assertIn('#pragma multi_compile_shadowcaster',shader)
            self.assertIn('Cull Off ZWrite On ZTest LEqual',shader)
            self.assertIn('V2F_SHADOW_CASTER;',inc)
            self.assertIn('SHADOW_CASTER_FRAGMENT(i)',inc)
            self.assertIn('o.vec=world-_LightPositionRange.xyz',inc)
            self.assertIn('UnityApplyLinearShadowBias(o.pos)',inc)
            self.assertIn('UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o)',inc)
            self.assertNotIn('GrassLighting.cginc',inc)
            self.assertNotIn('GrassAmbient(',inc)
            self.assertNotIn('SHADOW_ATTENUATION(',inc)
            self.assertNotIn('WG_SPECULAR',shader[len(forward_only(shader).split('    CustomEditor')[0]):])
            self.assertNotIn('WG_GROUND_LIGHTMAP',raw.split('// SG_SHADOW_PASS_BEGIN',1)[1])
            self.assertIn('ReferenceCamera()',inc)
            self.assertIn('o.pos=float4(2,2,2,1)',inc)
            if not name.endswith('Aggregate'):
                for snippet in ('LODWeight(', 'ApplyProjectedLOD(', 'Shape(root,angle,r2,profile,exposure)', 'ApplyGrassInteraction(s,root)', 'EvaluateDeformedBlade(', 'CompensateProjectedWidthFromInverse('):
                    self.assertIn(snippet,inc,name)
    def test_renderer_uses_authored_shadow_setting(self):
        p=SHADERS.parent
        self.assertIn('public bool castShadows=true;', read_source((p/'Runtime/Settings/GrassSettings.cs')))
        self.assertIn('r.shadowCastingMode=s.castShadows?ShadowCastingMode.On:ShadowCastingMode.Off;', read_source((p/'Editor/Baking/SilkyGrassBaker.cs')))
        self.assertIn('Field("castShadows","Cast realtime shadows"', read_source((p/'Editor/Inspector/GrassPatchEditor.cs')))
        # Generated LV shaders must resolve the caster include in the package.
        for name in NAMES:
            self.assertIn('#include "Packages/com.silent.silky-grass/Shaders/'+name+'Shadow.cginc"',read_source((SHADERS/(name+'.shader'))))
if __name__=='__main__':unittest.main(verbosity=2)
