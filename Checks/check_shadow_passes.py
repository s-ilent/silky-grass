"""Source contracts for depth/caster generation. Unity rendering still needs testing."""
import unittest
from pathlib import Path
from plant_variant import raw_forward_only as forward_only
from generate_shadow_passes import NAMES, SHADERS, outputs

class ShadowPasses(unittest.TestCase):
    def test_every_grass_shader_has_matching_generated_caster(self):
        for name in NAMES:
            shader=(SHADERS/(name+'.shader')).read_text()
            expected,inc=outputs(name,shader)
            self.assertEqual(expected,shader,name)
            self.assertEqual(inc,(SHADERS/(name+'Shadow.cginc')).read_text(),name)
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
            self.assertNotIn('WG_GROUND_LIGHTMAP',shader.split('// SG_GENERATED_SHADOW_BEGIN',1)[1])
            self.assertIn('ReferenceCamera()',inc)
            self.assertIn('o.pos=float4(2,2,2,1)',inc)
            if not name.endswith('Aggregate'):
                for snippet in ('LODWeight(', 'ApplyProjectedLOD(', 'Shape(root,angle,r2,profile,exposure)', 'ApplyGrassInteraction(s,root)', 'EvaluateDeformedBlade(', 'CompensateProjectedWidthFromInverse('):
                    self.assertIn(snippet,inc,name)
    def test_renderer_uses_authored_shadow_setting(self):
        p=SHADERS.parent
        self.assertIn('public bool castShadows=true;', (p/'Runtime/GrassSettings.cs').read_text())
        self.assertIn('r.shadowCastingMode=s.castShadows?ShadowCastingMode.On:ShadowCastingMode.Off;', (p/'Editor/SilkyGrassBaker.cs').read_text())
        self.assertIn('Field("castShadows","Cast realtime shadows"', (p/'Editor/GrassPatchEditor.cs').read_text())
        # Generated LV shaders must resolve the caster include in the package.
        for name in NAMES:
            self.assertIn('#include "Packages/com.silent.silky-grass/Shaders/'+name+'Shadow.cginc"',(SHADERS/(name+'.shader')).read_text())
if __name__=='__main__':unittest.main(verbosity=2)
