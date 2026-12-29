using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;
using Object = UnityEngine.Object;

namespace SilkyGrass.Editor
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "WorldGrass.Editor", "WorldGrass.Editor", "WorldGrassBaker")]
    public static partial class SilkyGrassBaker
    {
        const string Folder="Assets/Grass Patches";
        // Legacy comparison and baked backends retain their original 16-bit carrier budget.
        const int AtlasWidth=1024, MaxCarrierVertices=65535;
        const float NaturalBend=.22f;
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct CarrierPosition { public ushort x,y,z,w; }
        // The shader already consumes these attributes as floats. Fixed-point normalization
        // is performed by the vertex fetch, not by an extra shader decode.
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack=1)]
        struct CarrierPlantVertex
        {
            public CarrierPosition position;
            public short x,y,z,role;
            public sbyte nx,ny,nz,pad;
        }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack=1)]
        struct CarrierCustomVertex
        {
            public CarrierPlantVertex plant;
            public byte r,g,b,a;
        }
        static short Shape16(float x)=>(short)Mathf.RoundToInt(Mathf.Clamp(x,-1,1)*32767);
        static sbyte Normal8(float x)=>(sbyte)Mathf.RoundToInt(Mathf.Clamp(x,-1,1)*127);
        static byte Color8(float x)=>(byte)Mathf.RoundToInt(Mathf.Clamp01(x)*255);
        static bool InRange(float x,float min,float max)=>x>=min && x<=max;
        static CarrierPosition EncodeCarrierPosition(Vector3 p)=>new CarrierPosition{x=Mathf.FloatToHalf(p.x),y=Mathf.FloatToHalf(p.y),z=Mathf.FloatToHalf(p.z),w=Mathf.FloatToHalf(1)};
        internal static bool CanPackPlant(GrassPlantGeometry.Template plant,bool custom)
        {
            if(!SystemInfo.SupportsVertexAttributeFormat(VertexAttributeFormat.Float16,4) ||
               !SystemInfo.SupportsVertexAttributeFormat(VertexAttributeFormat.SNorm16,4) ||
               !SystemInfo.SupportsVertexAttributeFormat(VertexAttributeFormat.SNorm8,4) ||
               (custom && !SystemInfo.SupportsVertexAttributeFormat(VertexAttributeFormat.UNorm8,4)))return false;
            var snapped=new Vector3[plant.vertices.Count];
            for(int i=0;i<snapped.Length;i++)
            {
                var p=plant.vertices[i];var n=plant.normals[i];
                if(!InRange(p.x,-1,1)||!InRange(p.y,0,1)||!InRange(p.z,-1,1)||!InRange(p.w,0,1)||
                   !InRange(n.x,-1,1)||!InRange(n.y,-1,1)||!InRange(n.z,-1,1))return false;
                if(custom)
                {
                    var c=plant.colors[i];
                    if(!InRange(c.r,0,1)||!InRange(c.g,0,1)||!InRange(c.b,0,1)||!InRange(c.a,0,1))return false;
                }
                snapped[i]=new Vector3(Shape16(p.x)/32767f,Shape16(p.y)/32767f,Shape16(p.z)/32767f);
            }
            // Do not collapse or reverse a valid source triangle on unusually fine custom meshes.
            // Compare in normalized template space, before instance scaling/deformation.
            for(int i=0;i<plant.indices.Count;i+=3)
            {
                int a=plant.indices[i],b=plant.indices[i+1],c=plant.indices[i+2];
                Vector3 n=Vector3.Cross((Vector3)plant.vertices[b]-(Vector3)plant.vertices[a],(Vector3)plant.vertices[c]-(Vector3)plant.vertices[a]);
                Vector3 q=Vector3.Cross(snapped[b]-snapped[a],snapped[c]-snapped[a]);
                if(n.sqrMagnitude>0 && Vector3.Dot(n,q)<=0)return false;
            }
            return true;
        }
        internal static void SetPackedPlantCarrier(Mesh mesh,Vector3[] codes,GrassPlantGeometry.Template plant,bool custom)
        {
            int vpb=plant.vertices.Count;
            var template=new CarrierPlantVertex[vpb];
            for(int j=0;j<vpb;j++)
            {
                var p=plant.vertices[j];var n=plant.normals[j];
                template[j]=new CarrierPlantVertex{x=Shape16(p.x),y=Shape16(p.y),z=Shape16(p.z),role=Shape16(p.w),nx=Normal8(n.x),ny=Normal8(n.y),nz=Normal8(n.z)};
            }
            var layout=new List<VertexAttributeDescriptor>{
                new VertexAttributeDescriptor(VertexAttribute.Position,VertexAttributeFormat.Float16,4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord5,VertexAttributeFormat.SNorm16,4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord6,VertexAttributeFormat.SNorm8,4)};
            if(custom)layout.Add(new VertexAttributeDescriptor(VertexAttribute.TexCoord7,VertexAttributeFormat.UNorm8,4));
            mesh.SetVertexBufferParams(codes.Length,layout.ToArray());
            if(custom)
            {
                var colors=new Color32[vpb];
                for(int j=0;j<vpb;j++){var c=plant.colors[j];colors[j]=new Color32(Color8(c.r),Color8(c.g),Color8(c.b),Color8(c.a));}
                var packed=new CarrierCustomVertex[codes.Length];
                for(int i=0;i<codes.Length;i++)
                {
                    int j=i%vpb;var v=template[j];v.position=EncodeCarrierPosition(codes[i]);var c=colors[j];
                    packed[i]=new CarrierCustomVertex{plant=v,r=c.r,g=c.g,b=c.b,a=c.a};
                }
                mesh.SetVertexBufferData(packed,0,0,packed.Length,0,MeshUpdateFlags.DontRecalculateBounds);
            }
            else
            {
                var packed=new CarrierPlantVertex[codes.Length];
                for(int i=0;i<codes.Length;i++){var v=template[i%vpb];v.position=EncodeCarrierPosition(codes[i]);packed[i]=v;}
                mesh.SetVertexBufferData(packed,0,0,packed.Length,0,MeshUpdateFlags.DontRecalculateBounds);
            }
        }
        internal const string SharedCarrierPrefix="carrier_shared_";
        struct Root { public Vector3 p; public float h; public Color32 surface, normal, exposure; public Color bakedLight; public byte species, angle; }
        sealed class Block { public GrassGeometryFamily family; public int customId; public Vector3Int key; public int page, id, first; public Root[] roots; }
    }
}
