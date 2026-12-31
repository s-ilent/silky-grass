using System;
using System.Collections.Generic;
using UnityEngine;

namespace SilkyGrass.Editor
{
    // Unit templates: XZ are fractions of plant spread, Y of plant height.
    // All species in a family share these meshes, independent of pigment or dimensions.
    internal static class GrassPlantGeometry
    {
        internal sealed class Template
        {
            internal readonly List<Vector4> vertices=new List<Vector4>(); // xyz, bloom tint weight
            internal readonly List<Vector3> normals=new List<Vector3>();
            internal readonly List<int> indices=new List<int>();
            internal List<Color> colors; // custom geometry only; alpha = ground influence
            internal int Add(Vector3 p,float bloom=0){vertices.Add(new Vector4(p.x,p.y,p.z,bloom));return vertices.Count-1;}
            internal void Tri(int a,int b,int c){indices.Add(a);indices.Add(b);indices.Add(c);}
            internal void Finish()
            {
                for(int i=0;i<vertices.Count;i++)normals.Add(Vector3.zero);
                for(int i=0;i<indices.Count;i+=3)
                {
                    int a=indices[i],b=indices[i+1],c=indices[i+2];
                    var n=Vector3.Cross((Vector3)vertices[b]-(Vector3)vertices[a],(Vector3)vertices[c]-(Vector3)vertices[a]);
                    normals[a]+=n;normals[b]+=n;normals[c]+=n;
                }
                for(int i=0;i<normals.Count;i++)normals[i]=normals[i].normalized;
            }
        }
        static readonly Dictionary<GrassGeometryFamily,Template> cache=new Dictionary<GrassGeometryFamily,Template>();
        internal static int VertexCount(GrassGeometryFamily family,int lod)=>family==GrassGeometryFamily.Ribbon?7-2*lod:Get(family,lod).vertices.Count;
        internal static Template Get(GrassGeometryFamily family,int lod)
        {
            if(family==GrassGeometryFamily.Ribbon||lod<0||lod>2)throw new ArgumentException("The plant template is invalid. Assign a LOD 0 mesh.");
            // Keep organ count and orientation identical across LOD boundaries.
            // The existing stable root thinning reduces work at distance; topology
            // decimation for these larger templates needs visual validation first.
            if(cache.TryGetValue(family,out var existing))return existing;
            var m=new Template();
            // A folded leaf has a raised midrib and a tapered outline; its two faces
            // are opaque triangles, not crossed alpha cards.
            void Leaf(float angle,float startY,float endY,float reach,float halfWidth,float ridge,float bloom=0)
            {
                var d=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));var side=new Vector3(-d.z,0,d.x);
                var start=Vector3.up*startY;var mid=d*(reach*.50f)+Vector3.up*Mathf.Lerp(startY,endY,.60f);
                int a=m.Add(start,bloom),b=m.Add(mid-side*halfWidth,bloom),c=m.Add(mid+Vector3.up*ridge,bloom),e=m.Add(mid+side*halfWidth,bloom),f=m.Add(d*reach+Vector3.up*endY,bloom);
                m.Tri(a,c,b);m.Tri(a,e,c);m.Tri(b,c,f);m.Tri(c,e,f);
            }
            void Stem(float top)
            {
                // A tapered four-sided tube, not alpha cards. Eight shared vertices.
                int first=m.vertices.Count;
                for(int ring=0;ring<2;ring++)for(int i=0;i<4;i++)
                {
                    float a=i*Mathf.PI*.5f, radius=ring==0?.018f:.012f;
                    m.Add(new Vector3(Mathf.Cos(a)*radius,ring==0?0:top,Mathf.Sin(a)*radius));
                }
                for(int i=0;i<4;i++)
                {
                    int a=first+i,b=first+(i+1)%4,c=a+4,d=b+4;
                    m.Tri(a,c,b);m.Tri(b,c,d);
                }
            }
            void Disc(float y,float radius,int sides)
            {
                int c=m.Add(Vector3.up*y,1);int first=m.vertices.Count;
                for(int i=0;i<sides;i++){float a=i*2*Mathf.PI/sides;m.Add(new Vector3(Mathf.Cos(a)*radius,y,Mathf.Sin(a)*radius),1);}
                for(int i=0;i<sides;i++)m.Tri(c,first+(i+1)%sides,first+i);
            }
            switch(family)
            {
                case GrassGeometryFamily.FoldedBlade:
                    // Vertical midrib with width folded backwards along local X.
                    const int sections=3;
                    for(int i=0;i<sections;i++)
                    {
                        float t=i/(float)sections,w=.5f*(1-t*t);
                        m.Add(new Vector3(-w*.35f,t,-w));m.Add(new Vector3(w*.18f,t,0));m.Add(new Vector3(-w*.35f,t,w));
                    }
                    int tip=m.Add(Vector3.up);
                    for(int i=0;i<sections-1;i++)for(int j=0;j<2;j++){int a=i*3+j;m.Tri(a,a+3,a+1);m.Tri(a+1,a+3,a+4);}
                    for(int j=0;j<2;j++)m.Tri(tip-3+j,tip,tip-2+j);
                    break;
                case GrassGeometryFamily.Tuft:
                    const int leaves=5;
                    for(int i=0;i<leaves;i++)Leaf(i*2.3999632f,0,i==0?1f:.64f+.29f*(i%3)/2f,i==0?.16f:.46f,.075f,.035f);
                    break;
                case GrassGeometryFamily.SeedHead:
                    Stem(.96f);Leaf(0,.12f,.57f,.45f,.085f,.025f);Leaf(2.4f,.28f,.65f,.36f,.07f,.025f);
                    // Alternating folded spikelets on the central stem.
                    for(int i=0;i<3;i++)for(int j=0;j<2;j++)
                    {
                        float y=.66f+i*.09f;Leaf(i*2.4f+j*Mathf.PI,y,Mathf.Min(1,y+.18f),.24f*(1-i*.17f),.10f,.035f,1);
                    }
                    break;
                case GrassGeometryFamily.Flower:
                    Stem(.96f);Leaf(0,.15f,.50f,.43f,.12f,.035f);Leaf(2.4f,.32f,.65f,.35f,.10f,.035f);
                    const int petals=5;
                    for(int i=0;i<petals;i++)
                    {
                        float a=i*2*Mathf.PI/petals;var d=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));var side=new Vector3(-d.z,0,d.x);
                        // Rounded outer edge and a shallow cupped surface. Six triangles per petal.
                        int v=m.Add(d*.065f+Vector3.up*.94f,1),l=m.Add(d*.29f-side*.15f+Vector3.up*.96f,1),r=m.Add(d*.29f+side*.15f+Vector3.up*.96f,1);
                        int outerL=m.Add(d*.44f-side*.10f+Vector3.up*.985f,1),outerR=m.Add(d*.44f+side*.10f+Vector3.up*.985f,1),tipP=m.Add(d*.50f+Vector3.up*.99f,1),mid=m.Add(d*.28f+Vector3.up*.92f,1);
                        m.Tri(v,l,mid);m.Tri(l,outerL,mid);m.Tri(outerL,tipP,mid);m.Tri(tipP,outerR,mid);m.Tri(outerR,r,mid);m.Tri(r,v,mid);
                    }
                    // Disc uses a separate golden centre accent.
                    int discStart=m.vertices.Count;Disc(.96f,.10f,petals+1);
                    for(int i=discStart;i<m.vertices.Count;i++){var p=m.vertices[i];p.w=2;m.vertices[i]=p;}
                    break;
                case GrassGeometryFamily.Rosette:
                    for(int i=0;i<5;i++)Leaf(i*2*Mathf.PI/5,0,i==0?1f:.65f,.49f,.16f,.065f);
                    break;
                default:throw new ArgumentException("Choose a valid geometry family.");
            }
            m.Finish();if(m.vertices.Count>63)throw new InvalidOperationException("This plant template exceeds the carrier vertex limit. Reduce its vertex count.");
            cache.Add(family,m);return m;
        }
    }
}
