"""Reference checks for BC surface colour policy and padding, not Unity codec execution."""
from source_view import read_source
from pathlib import Path
import random
import unittest

P = Path(__file__).resolve().parents[1]

def extent(n): return (n + 3) & ~3

def size(w, h, fmt): return extent(w)//4 * (extent(h)//4) * (8 if fmt == 'BC1' else 16)

def format_for(occupied, rgba):
    return 'BC1' if all(c[3] == 255 for present, c in zip(occupied, rgba) if present) else 'BC7'

def pad(w, h, occupied, rgba):
    stride = extent(w)
    out = [(0,0,0,255)] * (stride * extent(h))
    for z in range(0, extent(h), 4):
        for x in range(0, stride, 4):
            used = []
            for j in range(16):
                sx, sy = x+j%4, z+j//4
                if sx < w and sy < h and occupied[sy*w+sx]:
                    used.append(j)
                    out[sy*stride+sx] = rgba[sy*w+sx]
            if not used: continue
            for k in range(16):
                if k in used: continue
                best = min(used, key=lambda j: abs(k%4-j%4)+abs(k//4-j//4))
                out[(z+k//4)*stride+x+k%4] = out[(z+best//4)*stride+x+best%4]
    return out

class SurfaceCompression(unittest.TestCase):
    def test_ao_and_empty_cells(self):
        self.assertEqual(format_for([True,False],[(5,6,7,255),(0,0,0,0)]),'BC1')
        for a in range(255):
            self.assertEqual(format_for([True,False],[(5,6,7,a),(0,0,0,255)]),'BC7')
    def test_block_payload(self):
        self.assertEqual(size(5,6,'BC1'),32)
        self.assertEqual(size(5,6,'BC7'),64)
        self.assertGreaterEqual(size(1,1,'BC1'),4)
        n=2400**2
        self.assertEqual(size(2400,2400,'BC1'),n//2)
        self.assertEqual(size(2400,2400,'BC7'),n)
        self.assertAlmostEqual((n*12+size(2400,2400,'BC1'))/2**20,68.66455078125)
        self.assertAlmostEqual((n*12+size(2400,2400,'BC7'))/2**20,71.4111328125)
    def test_random_occupied_values_and_nearest_block_fill(self):
        r=random.Random(44)
        for _ in range(500):
            w,h=r.randrange(1,40),r.randrange(1,40)
            occ=[r.random()<.45 for i in range(w*h)]
            rgba=[tuple(r.randrange(256) for j in range(3))+(255,) if p else (0,0,0,0) for p in occ]
            out=pad(w,h,occ,rgba)
            pw,ph=extent(w),extent(h)
            self.assertEqual(len(out),pw*ph)
            self.assertTrue(all(p[3]==255 for p in out))
            for z in range(ph):
                for x in range(pw):
                    if x<w and z<h and occ[z*w+x]:
                        self.assertEqual(out[z*pw+x],rgba[z*w+x]);continue
                    candidates=[(abs(x-sx)+abs(z-sz),sz*w+sx) for sz in range(z//4*4,min(h,z//4*4+4)) for sx in range(x//4*4,min(w,x//4*4+4)) if occ[sz*w+sx]]
                    expected=rgba[min(candidates)[1]] if candidates else (0,0,0,255)
                    self.assertEqual(out[z*pw+x],expected)
    def test_no_ao_change_in_staging(self):
        rgba=[(15,20,25,50),(32,40,50,230),(0,0,0,0)]
        out=pad(3,1,[True,True,False],rgba)
        self.assertEqual(out[:4],[rgba[0],rgba[1],rgba[1],rgba[1]])
        self.assertEqual(out[12:],out[:4])
    def test_source_contract(self):
        s=read_source((P/'Editor/Placement/GrassSurfaceField.cs'))
        for token in ('color[i].a!=255','(geom[i*4+3]&255)!=0','OpaqueSurface(geom,color)?TextureFormat.DXT1:TextureFormat.BC7','GraphicsFormatUtility.GetGraphicsFormat(format,false)','TextureCompressionQuality.Fast','new Texture2D(w,h,TextureFormat.RGBA32,false,true)','tex.GetRawTextureData<byte>().Length!=bytes','bytes>=(long)width*height*originalBytes','if(packedColors!=null && !UniformColor)','else surface=Attr(packedColors,"fieldSurface")','BaseTextureBytes+=SurfaceBlockBytes','if(!accepted && tex)Object.DestroyImmediate(tex)'):
            self.assertIn(token,s)
        self.assertIn('color=_FieldColor.Load(int3(texel,0));',read_source((P/'Shaders/GrassField.cginc')))
        self.assertIn('prototype.SetVector("_FieldSize",new Vector4(plan.width,plan.height,0,0))',read_source((P/'Editor/Baking/SilkyGrassBaker.cs')))
        self.assertEqual(s.count('EditorUtility.CompressTexture('),1)
        self.assertIn('if(!fieldAttr)fieldAttr=Attr(packedAttributes,"fieldAttributes")',s)
        self.assertIn('ids=Attr(packedMixtures,"fieldMixtureIds")',s)

if __name__=='__main__': unittest.main(verbosity=2)
