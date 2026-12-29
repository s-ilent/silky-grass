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
    public static class SilkyGrassBaker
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
        sealed class Baker
        {
            public GrassSettings s; public Shader shader; public GameObject root;
            public readonly List<Object> pending=new List<Object>();
            public bool shareProjectCarriers;
            public int sharedCarrierHits,sharedCarrierCreated;
            public GrassAggregateBuilder aggregate;
            public GrassGroundLightmap lightmaps;
            public List<Block> blocks=new List<Block>(); public Texture2D roots, headers, surface, normals, traits, palette, exposure, bakedLight;
            public GrassGeometryFamily family;
            public int customId;
            public Dictionary<GrassPlantTemplate,GrassPlantGeometry.Template[]> customTemplates;
            public GrassPlantGeometry.Template[] Custom(GrassSpecies p)
            {
                if(customTemplates==null)customTemplates=new Dictionary<GrassPlantTemplate,GrassPlantGeometry.Template[]>();
                if(!p.plantTemplate)throw new InvalidOperationException("Missing custom plant template: "+p.name);
                if(!customTemplates.TryGetValue(p.plantTemplate,out var templates))customTemplates.Add(p.plantTemplate,templates=GrassCustomPlants.Load(p.plantTemplate));
                return templates;
            }
            public int CustomId(GrassSpecies p)=>p.geometry==GrassGeometryFamily.Custom?Array.FindIndex(profiles,q=>q.geometry==GrassGeometryFamily.Custom && q.plantTemplate==p.plantTemplate):0;
            public int GroupCapacity(GrassGeometryFamily f,int id)=>f==GrassGeometryFamily.Custom?GrassCustomPlants.Capacity(s.capacity,Custom(profiles[id])):s.capacity;
            public int Capacity=>GroupCapacity(family,customId);
            public Vector3 Distances=>GrassSpeciesVisibility.Distances(s,family,family==GrassGeometryFamily.Custom?profiles[customId].plantTemplate:null);
            public GrassPlantGeometry.Template Plant(int lod)=>family==GrassGeometryFamily.Custom?Custom(profiles[customId])[lod]:GrassPlantGeometry.Get(family,lod);
            public int VerticesPerRoot(int lod)=>family==GrassGeometryFamily.Ribbon?7-2*lod:Plant(lod).vertices.Count;
            public int PreviewVertexCount(GrassSpecies p)=>p.geometry==GrassGeometryFamily.Custom?Custom(p)[0].vertices.Count:GrassPlantGeometry.VertexCount(p.geometry,0);
            public GrassSpecies[] profiles; public bool useTraits, packedNormalTraits, packedSurfaceExposure;
            public float HeightMax, WidthMax;
            public readonly Dictionary<string,Mesh> meshes=new Dictionary<string,Mesh>();
            public int total; public bool wideRoots; public long lookupTexels, carrierVertices, carrierIndices, rendererCount, submittedSlots;
            public Vector3 Size => new Vector3(s.tileSize,s.verticalSlice,s.tileSize);
            public Vector3 Origin(Vector3Int k) => Vector3.Scale((Vector3)k,Size);
            public Bounds BoundsFor(IEnumerable<Block> bs)
            {
                var b=new Bounds(); bool first=true;
                foreach(var x in bs) { var o=Origin(x.key); if(first){b=new Bounds(o,Vector3.zero);first=false;} b.Encapsulate(o); b.Encapsulate(o+Size); }
                float lateral=HeightMax+2*WidthMax+.025f;
                b.Expand(new Vector3(2*lateral,2*HeightMax+.05f,2*lateral)); return b;
            }
            public T Save<T>(T a,string name) where T:Object
            { a.name=name; pending.Add(a);return a; }
            public Material Mat(string name,string keyword=null)
            {
                var m=new Material(family==GrassGeometryFamily.Custom?GrassLightVolumes.GetCustomShader(s.useLightVolumes):shader); m.name=name;
                // New bakes use the glossy dielectric response; legacy materials remain opt-in.
                if(m.HasProperty("_Specular")){m.SetFloat("_Specular",1);m.EnableKeyword("WG_SPECULAR");}
                if(s.useLightVolumes)GrassLightVolumes.SpecializeMode(m);
                if(keyword!=null)m.EnableKeyword(keyword);
                if(family!=GrassGeometryFamily.Ribbon && family!=GrassGeometryFamily.Custom)m.EnableKeyword("WG_PLANT");
                if(s.interactiveDeformation)m.EnableKeyword("WG_INTERACTION");
                m.enableInstancing=keyword=="WG_NATIVE";
                lightmaps.Bind(m,bakedLight);
                if(surface){m.EnableKeyword("WG_SURFACE");if(keyword!="WG_BAKED"){m.SetTexture("_Surface",surface);m.SetFloat("_SurfaceWidth",surface.width);}}
                if(normals){m.EnableKeyword("WG_NORMALS");if(keyword!="WG_BAKED"){m.SetTexture("_Normals",normals);m.SetFloat("_NormalsWidth",normals.width);}}
                m.SetFloat("_GroundColorInfluence",s.inheritGroundColor ? .65f : 0f);
                if(keyword!="WG_BAKED") { m.SetTexture("_Roots",roots);m.SetFloat("_RootsWidth",roots.width);m.SetFloat("_RootWide",wideRoots?1:0);m.SetTexture("_Blocks",headers);m.SetFloat("_BlocksWidth",headers.width); }
                m.SetVector("_TileSize",Size);m.SetFloat("_BlockCapacity",Capacity);
                m.SetVector("_Distances",GrassSpeciesVisibility.Uniform(Distances));
                m.SetFloat("_HeightMax",HeightMax);m.SetVector("_WidthRange",new Vector4(s.widthMin,s.widthMax,0,0));
                m.SetFloat("_BoundsWidthMax",WidthMax);
                if(useTraits){m.EnableKeyword("WG_TRAITS");if(palette)m.SetTexture("_SpeciesPalette",palette);if(keyword!="WG_BAKED"){m.SetTexture("_Traits",traits);m.SetFloat("_TraitsWidth",traits.width);}}
                if(exposure){m.EnableKeyword("WG_WIND_EXPOSURE");if(keyword!="WG_BAKED"){m.SetTexture("_WindExposure",exposure);m.SetFloat("_WindExposureWidth",exposure.width);}}
                if(keyword!="WG_BAKED")
                {
                    m.SetFloat("_PackedNormalTraits",packedNormalTraits?1:0);
                    m.SetFloat("_PackedSurfaceExposure",packedSurfaceExposure?1:0);
                }
                m.SetColor("_RootColor",s.rootColor);m.SetColor("_TipColor",s.tipColor);m.SetFloat("_Bend",NaturalBend);
                if(s.specializeDataFormats && GrassDataSpecialization.CanUse(m))m.EnableKeyword(GrassDataSpecialization.Keyword);
                return Save(m,name);
            }
            public GameObject Group(string name,Transform parent)
            { var go=new GameObject(name);go.transform.SetParent(parent,false);return go; }
            public void Renderer(Transform parent,string name,Mesh mesh,Material mat,Vector3 pivot,Vector3? carrierSize=null)
            {
                var go=Group(name,parent);go.transform.position=pivot;
                if(carrierSize.HasValue)go.transform.localScale=carrierSize.Value;
                go.AddComponent<MeshFilter>().sharedMesh=mesh;var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=mat;
                r.shadowCastingMode=s.castShadows?ShadowCastingMode.On:ShadowCastingMode.Off;r.receiveShadows=true;r.lightProbeUsage=LightProbeUsage.Off;
                r.reflectionProbeUsage=ReflectionProbeUsage.Off;r.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
                r.allowOcclusionWhenDynamic=false;GameObjectUtility.SetStaticEditorFlags(go,0);rendererCount++;submittedSlots+=mesh.vertexCount;
            }
            public void Pack()
            {
                wideRoots=s.compactRoots && SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_UNorm,FormatUsage.Sample);
                int w=AtlasWidth,hgt=Height(checked(total*(wideRoots?1:2)),w);
                var wide=wideRoots?new ushort[checked(w*hgt*4)]:null;
                var raw=wideRoots?null:new Color32[checked(w*hgt)];
                var metadata=new Color[blocks.Count];
                bool useSurface=s.inheritGroundColor || s.vertexColors==GrassVertexColorMode.AmbientOcclusionRGB || s.vertexColors==GrassVertexColorMode.AmbientOcclusionAlpha || s.vertexColors==GrassVertexColorMode.AlbedoAndAmbientOcclusionAlpha;
                int attrHeight=Height(total,w);
                var surfaceData=useSurface?new Color32[w*attrHeight]:null;
                var normalData=s.inheritSurfaceNormal?new Color32[w*attrHeight]:null;
                var traitData=useTraits?new Color32[w*attrHeight]:null;
                var exposureData=s.bakeWindExposure?new Color32[w*attrHeight]:null;
                Color[] lightData=null;
                foreach(var b in blocks)
                {
                    Vector3 origin=Origin(b.key);
                    // 11 bits of count, signed tile Y in the remaining exact float integer range.
                    long packedY=(long)b.key.y*2048+b.roots.Length;
                    if(packedY < -16777216 || packedY > 16777216)throw new InvalidOperationException("Vertical tile coordinate exceeds compact header range. Increase vertical slice size.");
                    metadata[b.id]=new Color(origin.x,(float)packedY,origin.z,b.first);
                    for(int i=0;i<b.roots.Length;i++)
                    {
                        Root r=b.roots[i];Vector3 p=r.p-origin;
                        int x=Quant(p.x/Size.x),y=Quant(p.y/Size.y),z=Quant(p.z/Size.z),h=Quant(r.h/HeightMax);
                        int id=b.first+i;
                        if(surfaceData!=null)surfaceData[id]=r.surface;
                        if(r.bakedLight.a>0){if(lightData==null)lightData=new Color[w*attrHeight];lightData[id]=r.bakedLight;}
                        if(exposureData!=null)exposureData[id]=r.exposure;
                        if(normalData!=null)normalData[id]=r.normal;
                        if(traitData!=null)traitData[id]=new Color32(r.species,r.angle,0,255);
                        if(wideRoots){int j=id*4;wide[j]=(ushort)x;wide[j+1]=(ushort)y;wide[j+2]=(ushort)z;wide[j+3]=(ushort)h;}
                        else {int j=id*2;raw[j]=new Color32((byte)x,(byte)(x>>8),(byte)y,(byte)(y>>8));raw[j+1]=new Color32((byte)z,(byte)(z>>8),(byte)h,(byte)(h>>8));}
                        r.p=origin+Vector3.Scale(new Vector3(x,y,z)/65535f,Size);r.h=h/65535f*HeightMax;b.roots[i]=r;
                    }
                }
                roots=wideRoots?new Texture2D(w,hgt,GraphicsFormat.R16G16B16A16_UNorm,TextureCreationFlags.None):new Texture2D(w,hgt,TextureFormat.RGBA32,false,true);
                Setup(roots);if(wideRoots)roots.SetPixelData(wide,0);else roots.SetPixels32(raw);
                roots.Apply(false,false);Save(roots,"roots");
                headers=FloatTexture(metadata,"blocks");
                if(lightData!=null)bakedLight=Save(lightmaps.Texture(w,attrHeight,lightData,"rootLightmapAddress"),"rootLightmapAddress");
                Texture2D Attr(Color32[] pixels,string name){var tex=new Texture2D(w,attrHeight,TextureFormat.RGBA32,false,true);Setup(tex);tex.SetPixels32(pixels);tex.Apply(false,false);return Save(tex,name);}
                packedSurfaceExposure=s.packAttributes && surfaceData!=null && exposureData!=null &&
                    SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_UNorm,FormatUsage.Sample);
                if(packedSurfaceExposure)
                {
                    // Low byte = surface, high byte = exposure; exact with a linear UNorm16 Load.
                    var words=new ushort[checked(surfaceData.Length*4)];
                    for(int i=0;i<surfaceData.Length;i++)
                    {
                        Color32 a=surfaceData[i],e=exposureData[i];int j=i*4;
                        words[j]=Pair(a.r,e.r);words[j+1]=Pair(a.g,e.g);
                        words[j+2]=Pair(a.b,e.b);words[j+3]=Pair(a.a,e.a);
                    }
                    var tex=new Texture2D(w,attrHeight,GraphicsFormat.R16G16B16A16_UNorm,TextureCreationFlags.None);
                    Setup(tex);tex.SetPixelData(words,0);tex.Apply(false,false);
                    surface=exposure=Save(tex,"surfaceExposure");
                }
                else
                {
                    if(surfaceData!=null)surface=Attr(surfaceData,"surfaceAlbedoAO");
                    if(exposureData!=null)exposure=Attr(exposureData,"windExposure");
                }
                packedNormalTraits=s.packAttributes && normalData!=null && traitData!=null;
                if(packedNormalTraits)
                {
                    for(int i=0;i<traitData.Length;i++)traitData[i]=new Color32(traitData[i].r,traitData[i].g,normalData[i].r,normalData[i].g);
                    traits=normals=Attr(traitData,"traitsNormals");
                }
                if(useTraits)
                {
                    if(!packedNormalTraits && SystemInfo.IsFormatSupported(GraphicsFormat.R8G8_UNorm,FormatUsage.Sample))
                    {
                        var bytes=new byte[traitData.Length*2];for(int i=0;i<traitData.Length;i++){bytes[i*2]=traitData[i].r;bytes[i*2+1]=traitData[i].g;}
                        traits=new Texture2D(w,attrHeight,GraphicsFormat.R8G8_UNorm,TextureCreationFlags.None);Setup(traits);traits.SetPixelData(bytes,0);traits.Apply(false,false);Save(traits,"speciesOrientation");
                    }
                    else if(!packedNormalTraits) traits=Attr(traitData,"speciesOrientation");
                    // Orientation-only bakes keep material styling and need no palette.
                    if(profiles.Length>1)
                    {
                    // One four-texel row per profile; the fourth is used only by plant geometry.
                    var data=new Color[4*profiles.Length];
                    for(int i=0;i<profiles.Length;i++){var p=profiles[i];data[i*4]=new Color(p.widthMin,p.widthMax,p.bend,p.windResponse);data[i*4+1]=GrassSurfaceSampler.WorkingColor(p.rootColor);data[i*4+2]=GrassSurfaceSampler.WorkingColor(p.tipColor);data[i*4+3]=GrassSurfaceSampler.WorkingColor(p.bloomColor);}
                    palette=new Texture2D(4,profiles.Length,TextureFormat.RGBAFloat,false,true);Setup(palette);palette.SetPixels(data);palette.Apply(false,false);Save(palette,"speciesPalette");
                    }
                }
                if(normalData!=null && !packedNormalTraits)
                {
                    if(SystemInfo.IsFormatSupported(GraphicsFormat.R8G8_UNorm,FormatUsage.Sample))
                    {
                        var bytes=new byte[normalData.Length*2];
                        for(int i=0;i<normalData.Length;i++){bytes[2*i]=normalData[i].r;bytes[2*i+1]=normalData[i].g;}
                        normals=new Texture2D(w,attrHeight,GraphicsFormat.R8G8_UNorm,TextureCreationFlags.None);
                        Setup(normals);normals.SetPixelData(bytes,0);normals.Apply(false,false);Save(normals,"surfaceNormals");
                    }
                    else normals=Attr(normalData,"surfaceNormals");
                }
            }
            static ushort Pair(byte low,byte high)=>(ushort)(low | (high<<8));
            public Texture2D FloatTexture(Color[] data,string name)
            {
                int w=Mathf.Min(AtlasWidth,Mathf.NextPowerOfTwo(Mathf.Max(1,data.Length))),h=Height(data.Length,w);
                Array.Resize(ref data,w*h);var t=new Texture2D(w,h,TextureFormat.RGBAFloat,false,true);Setup(t);t.SetPixels(data);t.Apply(false,false);return Save(t,name);
            }
            public Texture2D PairTexture(Color[] data,string name)
            {
                if(!SystemInfo.SupportsTextureFormat(TextureFormat.RGFloat))return FloatTexture(data,name);
                int w=Mathf.Min(AtlasWidth,Mathf.NextPowerOfTwo(Mathf.Max(1,data.Length))),h=Height(data.Length,w);
                var packed=new float[checked(w*h*2)];for(int i=0;i<data.Length;i++){packed[2*i]=data[i].r;packed[2*i+1]=data[i].g;}
                var t=new Texture2D(w,h,TextureFormat.RGFloat,false,true);Setup(t);t.SetPixelData(packed,0);t.Apply(false,false);return Save(t,name);
            }
            Texture2D NativeMapTexture(Color[] map)
            {
                if(!s.compactCameraLists || !SystemInfo.IsFormatSupported(GraphicsFormat.R32_SFloat,FormatUsage.Sample))return FloatTexture(map,"nativeMap");
                var values=new float[map.Length];for(int i=0;i<values.Length;i++)values[i]=map[i].r;
                var tex=new Texture2D(map.Length,1,GraphicsFormat.R32_SFloat,TextureCreationFlags.None);
                Setup(tex);tex.SetPixelData(values,0);tex.Apply(false,false);return Save(tex,"nativeMapR32");
            }
            static void Setup(Texture2D t){t.filterMode=FilterMode.Point;t.wrapMode=TextureWrapMode.Clamp;t.anisoLevel=0;}
            static int Height(int count,int width)
            { int h=Mathf.Max(1,(count+width-1)/width);if(width>SystemInfo.maxTextureSize||h>SystemInfo.maxTextureSize)throw new InvalidOperationException("Data atlas exceeds maximum texture dimensions.");return h; }
            public Mesh Carrier(int lod,int slots,Bounds bounds,string key,bool large=false)
            {
                bool shared=key.StartsWith("shared_",StringComparison.Ordinal);
                if(!shared)key=family==GrassGeometryFamily.Ribbon?key:family+"_"+(family==GrassGeometryFamily.Custom?customId+"_":"")+key;
                if(meshes.TryGetValue(key,out var existing))return existing;
                var m=BuildMesh(lod,slots,bounds,null,large);meshes.Add(key,Save(m,"carrier_"+key));return m;
            }
            public Mesh SharedCarrier(int lod,int slots,bool large=false)
            {
                // Identical code/topology streams across regions, draw offsets and materials.
                string key=$"shared_{family}_{customId}_{lod}_{slots}";
                var bounds=new Bounds(Vector3.zero,Vector3.one);
                if(!shareProjectCarriers || !large || family!=GrassGeometryFamily.Ribbon || !GrassCarrierCache.Eligible(lod,slots))
                    return Carrier(lod,slots,bounds,key,large);
                if(meshes.TryGetValue(key,out var existing))return existing;
                var mesh=GrassCarrierCache.GetOrCreate(lod,slots,()=>BuildMesh(lod,slots,bounds,null,large),out bool reused);
                if(GrassCarrierCache.IsShared(mesh))
                {
                    if(reused){sharedCarrierHits++;carrierVertices+=mesh.vertexCount;carrierIndices+=mesh.GetIndexCount(0);}
                    else sharedCarrierCreated++;
                }
                else Save(mesh,"carrier_"+key);
                meshes.Add(key,mesh);return mesh;
            }
            Mesh BuildMesh(int lod,int slots,Bounds bounds,List<(Root r,int rank,int id)> baked,bool large=false)
            {
                var plant=family!=GrassGeometryFamily.Ribbon?Plant(lod):null;
                int sections=3-lod,vpb=VerticesPerRoot(lod);
                int vertexLimit=large && baked==null?GrassSurfaceField.ProductionVertexLimit(GrassSurfaceField.FieldRibbonVertexLimit):MaxCarrierVertices;
                // POSITION codes are exact half fractions for slots 0..524287.
                // The production vertex limit is lower than that slot limit for any mesh.
                if((long)slots*vpb>vertexLimit || slots>524288)throw new InvalidOperationException("Carrier exceeds its vertex or code limit.");
                bool custom=family==GrassGeometryFamily.Custom;
                bool packPlant=baked==null && plant!=null && CanPackPlant(plant,custom);
                var plantUV=plant==null||packPlant?null:new List<Vector4>(slots*vpb);
                var plantNormals=plant==null||packPlant?null:new List<Vector3>(slots*vpb);
                var plantColors=family==GrassGeometryFamily.Custom && !packPlant?new List<Vector4>(slots*vpb):null;
                int vertexCount=checked(slots*vpb);
                bool packRibbon=baked==null && plant==null && SystemInfo.SupportsVertexAttributeFormat(VertexAttributeFormat.Float16,4);
                var packedRibbon=packRibbon?new CarrierPosition[vertexCount]:null;
                var verts=packRibbon?null:new Vector3[vertexCount];var uv=baked==null?null:new List<Vector4>(vertexCount);
                var uv1=baked==null?null:new List<Vector4>(vertexCount);var uv2=baked==null?null:new List<Vector2>(vertexCount);
                var colors=baked!=null&&surface?new List<Color32>(vertexCount):null;
                var uv3=baked!=null&&normals?new List<Vector2>(vertexCount):null;
                var uv4=baked!=null&&exposure?new List<Vector4>(vertexCount):null;
                var ribbonCodes=packRibbon?Enumerable.Range(0,vpb).Select(j=>EncodeCarrierPosition(new Vector3(0,0,(j+lod*8)/32f))).ToArray():null;
                var ix=new int[slots*(plant==null?(sections*2-1)*3:plant.indices.Count)];int cursor=0;
                for(int i=0;i<slots;i++)
                {
                    var br=baked==null?default:baked[i];Vector2 sideDir=default,lean=default;float width=0;
                    if(baked!=null){float rnd=Random01((uint)br.id),r2=Random01((uint)br.id^0x9e3779b9u);var profile=profiles[br.r.species];float angle=(useTraits?br.r.angle/256f:rnd)*2*Mathf.PI;var dir=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));sideDir=new Vector2(-dir.y,dir.x);width=Mathf.Lerp(profile.widthMin,profile.widthMax,r2);lean=dir*profile.bend*Mathf.Lerp(.4f,1,r2);}
                    ushort slotX=0,slotY=0;
                    if(packRibbon){slotX=Mathf.FloatToHalf((i%256)/256f);slotY=Mathf.FloatToHalf((i/256)/256f);}
                    for(int j=0;j<vpb;j++)
                    {
                        if(packRibbon)
                        {
                            var code=ribbonCodes[j];code.x=slotX;code.y=slotY;packedRibbon[i*vpb+j]=code;
                            continue;
                        }
                        float t=j==vpb-1?1:(j/2)/(float)sections, side=j==vpb-1?0:(j%2==0?-1:1);
                        int vi=i*vpb+j;
                        if(plant!=null){t=plant.vertices[j].y;side=0;if(!packPlant){plantUV.Add(plant.vertices[j]);plantNormals.Add(plant.normals[j]);if(plantColors!=null)plantColors.Add((Vector4)plant.colors[j]);}}
                        // Explicit codes in POSITION survive index/vertex reordering. No UV stream for procedural carriers.
                        if(baked==null)verts[vi]=new Vector3((i%256)/256f,(i/256)/256f,((plant==null?j:0)+lod*8)/32f);
                        else uv.Add(new Vector4(br.rank,t,side,lod));
                        if(baked!=null)
                        {
                            Vector2 off=br.r.h*lean*t*t+sideDir*(side*width*.5f*(1-t*t));
                            verts[vi]=br.r.p+new Vector3(off.x,br.r.h*t,off.y);
                            if(plant!=null){var q=plant.vertices[j];Vector2 radial=new Vector2(sideDir.y,-sideDir.x)*q.x+sideDir*q.z;verts[vi]+=new Vector3(radial.x*width,0,radial.y*width);}
                            uv1.Add(new Vector4(br.r.p.x,br.r.p.y,br.r.p.z,br.r.h));uv2.Add(new Vector2(br.id,useTraits?br.r.species+256*br.r.angle:0));
                            if(colors!=null)colors.Add(br.r.surface);
                            if(uv3!=null)uv3.Add(new Vector2(br.r.normal.r/255f,br.r.normal.g/255f));
                            if(uv4!=null)uv4.Add((Vector4)(Color)br.r.exposure);
                        }
                    }
                    int start=i*vpb;
                    if(plant!=null){foreach(int index in plant.indices)ix[cursor++]=start+index;continue;}
                    for(int j=0;j<sections-1;j++){int a=start+j*2;ix[cursor++]=a;ix[cursor++]=a+2;ix[cursor++]=a+1;ix[cursor++]=a+1;ix[cursor++]=a+2;ix[cursor++]=a+3;}
                    ix[cursor++]=start+vpb-3;ix[cursor++]=start+vpb-1;ix[cursor++]=start+vpb-2;
                }
                var mesh=new Mesh {indexFormat=vertexCount>MaxCarrierVertices?IndexFormat.UInt32:IndexFormat.UInt16};
                // Position is a code, not geometry. Every component is an exact binary fraction
                // with at most 8 fractional bits. FP16x4 preserves it and the implicit w=1.
                if(packPlant)SetPackedPlantCarrier(mesh,verts,plant,custom);
                else if(packRibbon)
                {
                    mesh.SetVertexBufferParams(vertexCount,new VertexAttributeDescriptor(VertexAttribute.Position,VertexAttributeFormat.Float16,4));
                    mesh.SetVertexBufferData(packedRibbon,0,0,packedRibbon.Length,0,MeshUpdateFlags.DontRecalculateBounds);
                }
                else mesh.vertices=verts;
                if(baked!=null)mesh.SetUVs(0,uv);
                if(baked!=null){mesh.SetUVs(1,uv1);mesh.SetUVs(2,uv2);if(colors!=null)mesh.SetColors(colors);if(uv3!=null)mesh.SetUVs(3,uv3);if(uv4!=null)mesh.SetUVs(4,uv4);}
                if(plant!=null && !packPlant){mesh.SetUVs(5,plantUV);mesh.SetUVs(6,plantNormals);if(plantColors!=null)mesh.SetUVs(7,plantColors);}
                mesh.subMeshCount=1;mesh.SetIndices(ix,MeshTopology.Triangles,0,false);
                var sub=mesh.GetSubMesh(0);sub.bounds=bounds;sub.firstVertex=0;sub.vertexCount=vertexCount;
                mesh.SetSubMesh(0,sub,MeshUpdateFlags.DontRecalculateBounds);mesh.bounds=bounds;
                carrierVertices+=vertexCount;carrierIndices+=ix.Length;return mesh;
            }
            public void Camera(Transform parent,List<Block> group,string label,bool allowViewPartition=false)
            {
                Bounds bounds=BoundsFor(group);
                float cs=s.cameraCellSize;var visibility=Distances;
                int minX=Mathf.FloorToInt((bounds.min.x-visibility.z)/cs),minZ=Mathf.FloorToInt((bounds.min.z-visibility.z)/cs);
                int maxX=Mathf.FloorToInt((bounds.max.x+visibility.z)/cs),maxZ=Mathf.FloorToInt((bounds.max.z+visibility.z)/cs);
                int w=maxX-minX+1,h=maxZ-minZ+1;long cellCount=(long)w*h;
                if(cellCount>s.maxLookupEntries)throw new InvalidOperationException("Camera grid too large; increase camera cell size or use regional/native backend.");
                float[] distances={0,visibility.x,visibility.y,visibility.z};
                int[] rootCounts=blocks.Select(b=>b.roots.Length).ToArray();
                for(int lod=0;lod<3;lod++)
                {
                    var lists=new List<int>[(int)cellCount];long entries=0;int max=0;
                    float inner=distances[lod],outer=distances[lod+1];
                    foreach(var b in group)
                    {
                        Vector3 o=Origin(b.key);float ax=o.x,az=o.z,bx=ax+Size.x,bz=az+Size.z;
                        int x0=Mathf.Max(minX,Mathf.FloorToInt((ax-outer)/cs)),x1=Mathf.Min(maxX,Mathf.FloorToInt((bx+outer)/cs));
                        int z0=Mathf.Max(minZ,Mathf.FloorToInt((az-outer)/cs)),z1=Mathf.Min(maxZ,Mathf.FloorToInt((bz+outer)/cs));
                        for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)
                        {
                            float cx=x*cs,cz=z*cs;
                            float dx=Mathf.Max(0,Mathf.Max(ax-(cx+cs),cx-bx)),dz=Mathf.Max(0,Mathf.Max(az-(cz+cs),cz-bz));
                            float fx=Mathf.Max(Mathf.Abs(ax-(cx+cs)),Mathf.Abs(bx-cx)),fz=Mathf.Max(Mathf.Abs(az-(cz+cs)),Mathf.Abs(bz-cz));
                            if(dx*dx+dz*dz>outer*outer || fx*fx+fz*fz<inner*inner)continue;
                            int i=(z-minZ)*w+x-minX;if(lists[i]==null)lists[i]=new List<int>();lists[i].Add(b.id);
                            max=Mathf.Max(max,lists[i].Count);entries++;
                            if(entries+cellCount>s.maxLookupEntries || entries+cellCount>=16777216)throw new InvalidOperationException("Camera list budget exceeded. Use smaller regions, larger tiles or shorter distances.");
                        }
                    }
                    if(max==0)continue;
                    int stride=1<<(2*lod);
                    var plan=GrassCapacityPlanner.Choose(lists,rootCounts,Capacity,lod,s.splitPartialBlocks,s.adaptiveCarrierCapacity,MaxCarrierVertices,VerticesPerRoot(lod));
                    if(s.adaptiveCarrierCapacity)
                    {
                        var legacy=GrassCapacityPlanner.Choose(lists,rootCounts,Capacity,lod,s.splitPartialBlocks,false,MaxCarrierVertices,VerticesPerRoot(lod));
                        Debug.Log($"Silky Grass {label} LOD {lod}: carrier slots {GrassCapacityPlanner.Slots(legacy):N0} -> {GrassCapacityPlanner.Slots(plan):N0}; draws {GrassCapacityPlanner.Draws(legacy,MaxCarrierVertices,VerticesPerRoot(lod))} -> {GrassCapacityPlanner.Draws(plan,MaxCarrierVertices,VerticesPerRoot(lod))}.",parent);
                    }
                    // Optional regional subdivision: all blocks still belong to exactly one
                    // carrier group. Camera lists remain omnidirectional and conservative.
                    List<Block>[] splitGroups=null;List<int>[][] splitLists=null;
                    List<GrassCapacityPlanner.Bucket>[] splitPlans=null;
                    int vpb=VerticesPerRoot(lod);
                    long baseSlots=GrassCapacityPlanner.Slots(plan);
                    int baseDraws=GrassCapacityPlanner.Draws(plan,MaxCarrierVertices,vpb);
                    if(allowViewPartition && s.partitionRegionalViews && group.Count>1 && baseSlots>0)
                    {
                        var eyes=GrassViewPartition.SampleCells(lists,w,minX,minZ,cs);
                        double baseScore=GrassViewPartition.Score(eyes,ViewCarriers(lists,plan,bounds).ToArray());
                        double bestScore=baseScore*.85;
                        // Bound duplicated lookup headers and raw references before allocating children.
                        long parentLookup=cellCount*plan.Count+(entries+3)/4;
                        for(int axis=0;axis<2;axis++)
                        {
                            // Median occupied tile boundary: do not divide pages of the same tile.
                            var keys=group.Select(x=>axis==0?x.key.x:x.key.z).Distinct().OrderBy(x=>x).ToArray();
                            if(keys.Length<2)continue;
                            int cut=keys[keys.Length/2];
                            var groups=new[]{new List<Block>(),new List<Block>()};
                            var side=new HashSet<int>();
                            foreach(var block in group)
                            {
                                int child=(axis==0?block.key.x:block.key.z)<cut?0:1;
                                groups[child].Add(block);if(child==1)side.Add(block.id);
                            }
                            // The logical reference count does not increase. Header grids are
                            // duplicated, so reject huge candidates before creating list arrays.
                            if(2*cellCount+entries>s.maxLookupEntries)continue;
                            var children=new[]{new List<int>[lists.Length],new List<int>[lists.Length]};
                            for(int i=0;i<lists.Length;i++)if(lists[i]!=null)
                                foreach(int id in lists[i])
                                {
                                    int child=side.Contains(id)?1:0;
                                    if(children[child][i]==null)children[child][i]=new List<int>();
                                    children[child][i].Add(id);
                                }
                            var plans=children.Select(c=>GrassCapacityPlanner.Choose(c,rootCounts,Capacity,lod,s.splitPartialBlocks,s.adaptiveCarrierCapacity,MaxCarrierVertices,VerticesPerRoot(lod))).ToArray();
                            if(plans.Any(p=>p.Count==0))continue;
                            long sumSlots=plans.Sum(p=>GrassCapacityPlanner.Slots(p));
                            int sumDraws=plans.Sum(p=>GrassCapacityPlanner.Draws(p,MaxCarrierVertices,vpb));
                            long childLookup=cellCount*plans.Sum(p=>p.Count)+(entries+3)/4;
                            if(sumSlots*100>baseSlots*115 || sumDraws>baseDraws+2 || childLookup>parentLookup*2 || childLookup>s.maxLookupEntries)continue;
                            double score=GrassViewPartition.Score(eyes,ViewCarriers(children[0],plans[0],BoundsFor(groups[0]))
                                .Concat(ViewCarriers(children[1],plans[1],BoundsFor(groups[1]))).ToArray());
                            if(score>=bestScore)continue;
                            bestScore=score;splitGroups=groups;splitLists=children;splitPlans=plans;
                        }
                        if(splitGroups!=null)Debug.Log($"Silky Grass {label} LOD {lod}: directional view proxy {baseScore:F0} -> {bestScore:F0} slots (not GPU timings); total carrier slots {baseSlots:N0} -> {splitPlans.Sum(p=>GrassCapacityPlanner.Slots(p)):N0}, draws {baseDraws} -> {splitPlans.Sum(p=>GrassCapacityPlanner.Draws(p,MaxCarrierVertices,vpb))}.",parent);
                    }
                    if(splitGroups==null)
                        foreach(var bucket in plan)Emit(bucket,lists,bounds,label);
                    else for(int child=0;child<2;child++)
                        foreach(var bucket in splitPlans[child])Emit(bucket,splitLists[child],BoundsFor(splitGroups[child]),label+"_view"+child);
                    IEnumerable<GrassViewPartition.Carrier> ViewCarriers(List<int>[] selected,List<GrassCapacityPlanner.Bucket> buckets,Bounds worldBounds)
                    {
                        foreach(var bucket in buckets)
                        {
                            int per=MaxCarrierVertices/(vpb*bucket.max);
                            bool Include(int id)=>bucket.Contains(GrassCapacityPlanner.Required(rootCounts[id],stride));
                            var drawIDs=s.tightCarrierBounds?GrassCameraLookup.DrawMembership(selected,Include,bucket.peak,per):null;
                            for(int start=0;start<bucket.peak;start+=per)
                            {
                                var ids=drawIDs==null?null:drawIDs[start/per];
                                Bounds drawBounds=ids!=null&&ids.Count>0?BoundsFor(ids.Select(id=>blocks[id])):worldBounds;
                                yield return new GrassViewPartition.Carrier(drawBounds,(long)Mathf.Min(per,bucket.peak-start)*bucket.max);
                            }
                        }
                    }
                    void Emit(GrassCapacityPlanner.Bucket bucket,List<int>[] selected,Bounds worldBounds,string carrierLabel)
                    {
                        int capacity=bucket.max*stride,peak=bucket.peak;
                        bool Include(int id)=>bucket.Contains(GrassCapacityPlanner.Required(rootCounts[id],stride));
                        var data=GrassCameraLookup.Encode(selected,Include,s.compactCameraLists,out int storedEntries,out long logicalEntries);
                        if(s.compactCameraLists)Debug.Log($"Silky Grass {carrierLabel} LOD {lod} capacity {capacity}: {logicalEntries:N0} logical references, {storedEntries:N0} stream references (singleton IDs inline; identical lists shared).",parent);
                        var lookup=FloatTexture(data,carrierLabel+"_lookup"+lod+"_c"+capacity);lookupTexels+=lookup.width*(long)lookup.height;
                        int slots=capacity>>(2*lod),maxBlocks=MaxCarrierVertices/(VerticesPerRoot(lod)*slots);
                        // Exact union over every cell, using the same ordered filtering as Encode.
                        // A draw's slot interval is fixed, even though its block IDs vary by cell.
                        var drawIDs=s.tightCarrierBounds?GrassCameraLookup.DrawMembership(selected,Include,peak,maxBlocks):null;
                        for(int start=0;start<peak;start+=maxBlocks)
                        {
                            var ids=drawIDs==null?null:drawIDs[start/maxBlocks];
                            Bounds drawBounds=ids!=null&&ids.Count>0?BoundsFor(ids.Select(id=>blocks[id])):worldBounds;
                            Vector3 carrierPivot=drawBounds.center;Bounds carrierLocal=drawBounds;carrierLocal.center=Vector3.zero;
                            int count=Mathf.Min(maxBlocks,peak-start);var m=Mat(carrierLabel+"_lod"+lod+"_c"+capacity+"_"+start);
                            m.SetFloat("_BlockCapacity",capacity);m.SetTexture("_Lookup",lookup);m.SetFloat("_LookupWidth",lookup.width);
                            m.SetVector("_Grid",new Vector4(minX*cs,minZ*cs,cs,w));m.SetVector("_GridInfo",new Vector4(h,cellCount,start,0));
                            var mesh=SharedCarrier(lod,count*slots);
                            Renderer(parent,$"{carrierLabel} LOD {lod} capacity {capacity} slots {start}–{start+count-1}",mesh,m,carrierPivot,carrierLocal.size);
                        }
                    }
                }
            }
            public void Native(Transform parent,List<Block> familyBlocks)
            {
                Vector3 ext=Size*.5f;float pad=HeightMax+2*WidthMax+.025f;
                Bounds bounds=new Bounds(Vector3.zero,Size+new Vector3(2*pad,2*HeightMax+.05f,2*pad));
                var carriers=Enumerable.Range(0,3).Select(l=>Carrier(l,Capacity>>(2*l),bounds,"native_"+l)).ToArray();
                foreach(var group in familyBlocks.GroupBy(b=>(region:new Vector3Int(FloorDiv(b.key.x,8),FloorDiv(b.key.y,8),FloorDiv(b.key.z,8)),b.page)))
                {
                    var start=group.Key.region*8;var map=new Color[512];
                    foreach(var b in group){var k=b.key-start;map[k.x+8*(k.z+8*k.y)]=new Color(b.id+1,0,0,0);}
                    var texture=NativeMapTexture(map);var m=Mat("native","WG_NATIVE");
                    m.SetTexture("_NativeMap",texture);m.SetFloat("_NativeMapWidth",texture.width);m.SetVector("_NativeOrigin",(Vector3)start);
                    foreach(var b in group)for(int lod=0;lod<3;lod++)Renderer(parent,$"{b.key} p{b.page} L{lod}",carriers[lod],m,Origin(b.key)+ext);
                }
            }
            public void Aggregate(Transform parent)
            {
                if(aggregate==null || aggregate.patches.Count==0)return;
                var canopyShader=GrassLightVolumes.GetShader(true,s.useLightVolumes);
                if(!canopyShader || !canopyShader.isSupported)throw new InvalidOperationException("Aggregate grass shader missing or unsupported.");
                var mat=new Material(canopyShader){name="Distant grass aggregate"};
                if(s.useLightVolumes)GrassLightVolumes.SpecializeMode(mat);
                mat.SetVector("_Distances",new Vector4(s.nearDistance,s.midDistance,s.farDistance,s.aggregateDistance));
                mat.SetColor("_RootColor",s.rootColor);mat.SetColor("_TipColor",s.tipColor);
                if(profiles.Length>1)mat.EnableKeyword("WG_AGGREGATE_SPECIES");
                if(s.bakeWindExposure)mat.EnableKeyword("WG_WIND_EXPOSURE");
                if(s.interactiveDeformation)mat.EnableKeyword("WG_INTERACTION");
                mat.SetFloat("_GroundColorInfluence",s.inheritGroundColor ? .65f : 0f);
                Save(mat,"Distant grass aggregate");
                int triangles=0,vertices=0,renderers=0;float regionSize=s.tileSize*s.regionTiles;
                foreach(var region in aggregate.patches.GroupBy(p=>new Vector2Int(Mathf.FloorToInt(p.center.x/regionSize),Mathf.FloorToInt(p.center.z/regionSize))))
                {
                    // 9 verts maximum per patch; stay below the 16-bit mesh limit.
                    var patches=region.ToList();Vector3 pivot=patches[0].center;
                    for(int i=0;i<patches.Count;i+=MaxCarrierVertices/9)
                    {
                        var group=patches.GetRange(i,Mathf.Min(MaxCarrierVertices/9,patches.Count-i));
                        var mesh=Save(GrassAggregateBuilder.BuildMesh(group,pivot,s.bakeWindExposure),"aggregateMesh");
                        Renderer(parent,$"Canopy {region.Key} {i}",mesh,mat,pivot);renderers++;vertices+=mesh.vertexCount;triangles+=(int)mesh.GetIndexCount(0)/3;
                    }
                }
                Debug.Log($"Silky Grass aggregate: {aggregate.patches.Count:N0} footprints, {aggregate.representedRoots:N0} source roots, {vertices:N0} vertices, {triangles:N0} triangles, {renderers:N0} renderers. Counts before culling.",parent);
            }
            public void Baked(Transform parent,List<Block> familyBlocks)
            {
                var m=Mat("baked","WG_BAKED");
                foreach(var group in familyBlocks.GroupBy(b=>new Vector2Int(FloorDiv(b.key.x,s.regionTiles),FloorDiv(b.key.z,s.regionTiles))))
                {
                    Bounds bounds=BoundsFor(group);Vector3 pivot=bounds.center;
                    for(int lod=0;lod<3;lod++)
                    {
                        var list=new List<(Root r,int rank,int id)>();int limit=MaxCarrierVertices/VerticesPerRoot(lod),stride=1<<(2*lod);
                        foreach(var b in group)for(int i=0;i<b.roots.Length;i+=stride)
                        {
                            Root r=b.roots[i];
                            Vector3 origin=Origin(b.key), q=r.p-origin;
                            r.p=origin+Vector3.Scale(new Vector3(Quant(q.x/Size.x),Quant(q.y/Size.y),Quant(q.z/Size.z))/65535f,Size)-pivot;
                            r.h=Quant(r.h/HeightMax)/65535f*HeightMax;
                            list.Add((r,i,b.first+i));
                            if(list.Count==limit){Emit();list.Clear();}
                        }
                        if(list.Count>0)Emit();
                        void Emit(){var chunkBounds=new Bounds(list[0].r.p,Vector3.zero);foreach(var item in list)chunkBounds.Encapsulate(item.r.p);float pad=HeightMax+2*WidthMax+.025f;chunkBounds.Expand(new Vector3(2*pad,2*HeightMax+.05f,2*pad));var mesh=Save(BuildMesh(lod,list.Count,chunkBounds,list),"bakedMesh");Renderer(parent,$"{group.Key} L{lod}",mesh,m,pivot);}
                    }
                }
            }
        }
        static int Quant(float x)=>Mathf.Clamp(Mathf.RoundToInt(x*65535),0,65535);
        static int FloorDiv(int x,int d)=>(int)Math.Floor((double)x/d);
        static uint Hash(uint x){unchecked{x^=x>>16;x*=0x7feb352dU;x^=x>>15;x*=0x846ca68bU;return x^(x>>16);}}
        static float Random01(uint x)=>(Hash(x)&0xffffffU)*(1f/16777216f);
        internal static float ClumpField(Vector3 p,float size,int seed)
        {
            float x=p.x/size,z=p.z/size;int ix=Mathf.FloorToInt(x),iz=Mathf.FloorToInt(z);
            float u=x-ix,v=z-iz;u=u*u*(3-2*u);v=v*v*(3-2*v);
            float At(int a,int b)=>Random01(unchecked((uint)a*0x9e3779b9u^(uint)b*0x85ebca6bu^(uint)seed));
            return Mathf.Lerp(Mathf.Lerp(At(ix,iz),At(ix+1,iz),u),Mathf.Lerp(At(ix,iz+1),At(ix+1,iz+1),u),v);
        }
        // Smooth world-space direction field, blending unit vectors rather than wrapped angles.
        internal static byte Orientation(Vector3 p,float size,int seed,float strength,float random)
        {
            float x=p.x/size,z=p.z/size;int ix=Mathf.FloorToInt(x),iz=Mathf.FloorToInt(z);
            float u=x-ix,v=z-iz;u=u*u*(3-2*u);v=v*v*(3-2*v);
            Vector2 At(int a,int b){float angle=Random01(unchecked((uint)a*0x9e3779b9u^(uint)b*0x85ebca6bu^(uint)seed^0x243f6a88u))*2*Mathf.PI;return new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));}
            Vector2 field=Vector2.Lerp(Vector2.Lerp(At(ix,iz),At(ix+1,iz),u),Vector2.Lerp(At(ix,iz+1),At(ix+1,iz+1),u),v);
            float a0=random*2*Mathf.PI;var r=new Vector2(Mathf.Cos(a0),Mathf.Sin(a0));
            Vector2 dir=Vector2.Lerp(r,field,strength);if(dir.sqrMagnitude<1e-8f)dir=r;
            return (byte)(Mathf.RoundToInt(Mathf.Atan2(dir.y,dir.x)*(256f/(2*Mathf.PI)))&255);
        }
        internal static bool Matches(string filter,string material)=>string.IsNullOrWhiteSpace(filter)||filter.Split(',').Any(t=>!string.IsNullOrWhiteSpace(t)&&material.IndexOf(t.Trim(),StringComparison.OrdinalIgnoreCase)>=0);
        static float SpeciesMaskRandom(Vector3 point,int seed)=>Random01(unchecked((uint)point.x.GetHashCode()*0x9e3779b9u^(uint)point.y.GetHashCode()*0x85ebca6bu^(uint)point.z.GetHashCode()*0xc2b2ae35u^(uint)seed^0x8427b61du));
        static int PickSpecies(double[] cumulative,double total,double random)
        {
            if(total<=0)throw new ArgumentException("No eligible species.");double target=random*total;
            for(int i=0;i<cumulative.Length;i++)if(target<cumulative[i])return i;
            return cumulative.Length-1;
        }
        static uint Morton(Root r,Vector3 origin,Vector3 size)
        {
            Vector3 p=r.p-origin;uint x=(uint)(Quant(p.x/size.x)>>6),y=(uint)(Quant(p.y/size.y)>>6),z=(uint)(Quant(p.z/size.z)>>6),key=0;
            for(int bit=0;bit<10;bit++){key|=((x>>bit)&1u)<<(3*bit);key|=((z>>bit)&1u)<<(3*bit+1);key|=((y>>bit)&1u)<<(3*bit+2);}return key;
        }
        static string Key(Transform t)=>t.parent?Key(t.parent)+"/"+t.GetSiblingIndex().ToString("D8"):t.GetSiblingIndex().ToString("D8");
        internal static MeshFilter[] OrderedSources(IEnumerable<MeshFilter> sources) => sources.Where(f=>f&&f.sharedMesh&&f.GetComponent<MeshRenderer>()&&!GrassPatch.IsGrass(f)).Distinct().OrderBy(f=>Key(f.transform),StringComparer.Ordinal).ToArray();
        internal static Terrain[] OrderedTerrains(IEnumerable<Terrain> sources) => (sources??Array.Empty<Terrain>()).Where(t=>t && t.terrainData).Distinct().OrderBy(t=>Key(t.transform),StringComparer.Ordinal).ToArray();
        internal static string[] MaterialTokens(string filter) => (filter??"").Split(',').Select(x=>x.Trim()).Where(x=>x.Length>0).ToArray();
        internal static bool MaterialAllowed(string[] tokens,Material material) => tokens.Length==0 || (material && tokens.Any(t=>material.name.IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0));
        internal static bool AcceptTriangle(Vector3 cross,float mag,bool flipped,float slope) => mag>1e-8f && (flipped?-cross.y:cross.y)>=slope*mag;
        public static GameObject Bake(IEnumerable<MeshFilter> sources,GrassSettings s) => Bake(sources,Array.Empty<Terrain>(),s);
        public static GameObject Bake(IEnumerable<MeshFilter> sources,IEnumerable<Terrain> terrainSources,GrassSettings s)
        {
            if(s==null)throw new ArgumentNullException(nameof(s));
            var filters=OrderedSources(sources??Array.Empty<MeshFilter>());var terrains=OrderedTerrains(terrainSources);
            if(filters.Length+terrains.Length==0)throw new InvalidOperationException("Select planting surfaces first.");
            if(!AssetDatabase.IsValidFolder(Folder))AssetDatabase.CreateFolder("Assets","Grass Patches");
            var objects=filters.Select(f=>f.gameObject).Concat(terrains.Select(t=>t.gameObject)).Distinct().ToArray();
            string name=objects.Length==1?objects[0].name+" Grass":"Grass Patch";
            foreach(char c in System.IO.Path.GetInvalidFileNameChars())name=name.Replace(c,'_');
            name=name.Replace('/','_').Replace('\\','_');
            string path=AssetDatabase.GenerateUniqueAssetPath(Folder+"/"+name+".asset");
            var patch=GrassPatch.Create(path,objects,s,false);
            try{return BakePatch(filters,s,patch,null,terrains);}catch{AssetDatabase.DeleteAsset(path);throw;}
        }
        internal static GrassSpecies[] ValidateProfiles(GrassSettings s)
        {
            if(s==null || !Enum.IsDefined(typeof(GrassPlacementStorage),s.placementStorage) || float.IsInfinity(s.TotalDensity) || s.surfaceTextureLimit<16 || s.surfaceTextureLimit>4096 || !(s.TotalDensity>0 && s.tileSize>=.25f && s.tileSize<=32 && s.verticalSlice>=.25f && s.verticalSlice<=32 && s.cameraCellSize>=1 && s.cameraCellSize<=128 && s.heightMin>=.01f && s.heightMax>=s.heightMin && s.heightMax<=4 && s.widthMin>0 && s.widthMax>=s.widthMin && s.widthMax<=1 && s.nearDistance>0 && s.midDistance>s.nearDistance && s.farDistance>s.midDistance && s.farDistance<=512 && s.capacity>=16 && s.capacity<=1024 && (s.capacity&(s.capacity-1))==0 && s.regionTiles>=1 && s.clumpSize>=.1f && s.clumpSize<=128 && s.clumpDensity>=0 && s.clumpDensity<=1 && s.clumpHeight>=0 && s.clumpHeight<=1 && s.maxBlades>0 && s.maxBlades<8000000 && s.maxLookupEntries>0 && s.maxSlope>=0 && s.maxSlope<=89 && Mathf.Abs(s.rootOffset)<=1 && s.backends!=0 && (s.backends&~GrassBackend.All)==0))throw new ArgumentException("Invalid grass settings.");
            if(s.aggregateLOD && !(s.aggregateDistance>s.farDistance && s.aggregateDistance<=1024 && s.aggregateCellSize>=.25f && s.aggregateCellSize<=8 && s.aggregateMinDensity>0 && s.aggregateMinDensity<=4096 && s.aggregateMinRoots>=3 && s.aggregateMinRoots<=4096 && s.aggregateHeight>=.1f && s.aggregateHeight<=1))throw new ArgumentException("Invalid aggregate grass settings.");
            if(s.bakeWindExposure && !(s.windShelterDistance>=.5f&&s.windShelterDistance<=128&&s.windExposureCellSize>=.1f&&s.windExposureCellSize<=4&&s.windSampleHeight>=.05f&&s.windSampleHeight<=4&&s.windShelterMinimum>=0&&s.windShelterMinimum<=1))throw new ArgumentException("Invalid wind exposure settings.");
            var extraSpecies=s.species??Array.Empty<GrassSpecies>();
            if(extraSpecies.Length>255 || !(s.clumpOrientation>=0&&s.clumpOrientation<=1) || !(s.defaultSpeciesWeight>=0&&s.defaultSpeciesWeight<=10000))throw new ArgumentException("Invalid species settings (maximum 255 additional profiles).");
            foreach(var p in extraSpecies)if(p==null || !Enum.IsDefined(typeof(GrassGeometryFamily),p.geometry) || !(p.weight>=0&&p.weight<=10000&&p.heightMin>=.01f&&p.heightMax>=p.heightMin&&p.heightMax<=4&&p.widthMin>0&&p.widthMax>=p.widthMin&&p.widthMax<=1&&p.bend>=0&&p.bend<=.45f&&p.windResponse>=0&&p.windResponse<=2))throw new ArgumentException("Invalid grass species profile.");
            if(s.aggregateLOD && extraSpecies.Any(p=>p.weight>0 && p.geometry!=GrassGeometryFamily.Ribbon))throw new ArgumentException("Distant canopy is not supported for mixed plant geometry. Disable canopy or use ribbon species only.");
            return new[]{new GrassSpecies{name="Default",weight=s.defaultSpeciesWeight,paintFromEmpty=s.defaultSpeciesPaintFromEmpty,paintStamps=s.defaultSpeciesPaintStamps,heightMin=s.heightMin,heightMax=s.heightMax,widthMin=s.widthMin,widthMax=s.widthMax,bend=NaturalBend,windResponse=1,rootColor=s.rootColor,tipColor=s.tipColor}}.Concat(extraSpecies.Where(p=>p.geometry!=GrassGeometryFamily.Custom || p.weight>0)).ToArray();
        }
        static Dictionary<Vector3Int,List<Root>> ScatterRoots(MeshFilter[] filters,Baker b,GrassSurfaceSampler sampler,GrassPlacementMask placement,GrassWindExposure wind,System.Random rng,System.Random maskRandom,Action<string,float> progress,double densityScale,int candidateLimit,out int visited,Terrain[] terrains=null)
        {
            var s=b.s;var profiles=b.profiles;
            var tiles=new Dictionary<Vector3Int,List<Root>>();visited=0;
            var tokens=MaterialTokens(s.materialFilter);
            int sourceIndex=0;
            foreach(var f in filters)
            {
                progress?.Invoke($"Planting surface {sourceIndex+1} of {filters.Length+(terrains?.Length??0)}: {f.name}",.1f+.4f*sourceIndex++/Mathf.Max(1,filters.Length+(terrains?.Length??0)));
                var mesh=f.sharedMesh;if(!mesh.isReadable)throw new InvalidOperationException("Mesh "+mesh.name+" is not readable. Enable Read/Write in its model importer.");var verts=mesh.vertices;var matrix=f.transform.localToWorldMatrix;var mats=f.GetComponent<MeshRenderer>().sharedMaterials;
                for(int i=0;i<verts.Length;i++)verts[i]=matrix.MultiplyPoint3x4(verts[i]);
                var lmUV=mesh.uv2;var renderer=f.GetComponent<MeshRenderer>();var lm=candidateLimit==0?sampler.lightmaps.Get(renderer.lightmapIndex,renderer.lightmapScaleOffset,lmUV.Length==verts.Length,renderer):default;
                var uv=mesh.uv;var colors=mesh.colors;var normals=mesh.normals;
                bool hasUV=uv.Length==verts.Length,hasColors=colors.Length==verts.Length,hasNormals=normals.Length==verts.Length;
                var normalMatrix=matrix.inverse.transpose;
                if(s.inheritSurfaceNormal && hasNormals)for(int i=0;i<normals.Length;i++)normals[i]=normalMatrix.MultiplyVector(normals[i]).normalized;
                bool flipped=matrix.determinant<0;float slope=Mathf.Cos(s.maxSlope*Mathf.Deg2Rad);
                for(int sm=0;sm<mesh.subMeshCount;sm++)
                {
                    if(mesh.GetTopology(sm)!=MeshTopology.Triangles)continue;
                    var material=sm<mats.Length?mats[sm]:null;
                    if(!MaterialAllowed(tokens,material))continue;
                    var source=sampler.GetSource(material,hasUV);
                    var cumulative=new double[profiles.Length];double totalWeight=0;
                    for(int pi=0;pi<profiles.Length;pi++){if(Matches(profiles[pi].materialFilter,material?material.name:""))totalWeight+=profiles[pi].weight;cumulative[pi]=totalWeight;}
                    if(totalWeight<=0)continue;
                    GrassPlacementMask.ValidateMesh(s,mesh,hasUV,hasColors);
                    int[] ix=mesh.GetTriangles(sm);
                    for(int i=0;i<ix.Length;i+=3)
                    {
                        if((i&65535)==0)progress?.Invoke("Evaluating placement surface",.3f);
                        Vector3 a=verts[ix[i]],e=verts[ix[i+1]]-a,g=verts[ix[i+2]]-a,cross=Vector3.Cross(e,g);float mag=cross.magnitude;
                        if(!AcceptTriangle(cross,mag,flipped,slope))continue;
                        double expected=(double)mag*.5*(s.independentSpeciesDensities?totalWeight:s.density);expected*=densityScale;
                        if(candidateLimit==0 && expected>=int.MaxValue-1d)throw new InvalidOperationException("Too many candidates on one triangle. Use automatic procedural placement or reduce density.");
                        if(candidateLimit>0)expected=Math.Min(expected,candidateLimit);
                    int n=(int)expected;if(rng.NextDouble()<expected-n)n++;

                        if(candidateLimit>0)n=Math.Min(n,candidateLimit-visited);
                        var aggregateSamples=b.aggregate!=null?new List<GrassAggregateBuilder.Sample>():null;
                        Vector3 face=(flipped?-cross:cross)/mag;
                        for(int j=0;j<n;j++)
                        {
                            if(candidateLimit>0)visited++;
                            else if((j&65535)==65535)progress?.Invoke("Evaluating placement masks",.4f);
                            float u=(float)rng.NextDouble(),v=(float)rng.NextDouble();if(u+v>1){u=1-u;v=1-v;}
                            Vector3 surfacePoint=a+e*u+g*v,p=surfacePoint;p.y+=s.rootOffset;
                            float clump=ClumpField(p,s.clumpSize,s.seed);
                            // Density is the maximum candidate density; thinning creates open pockets.
                            if(rng.NextDouble()>Mathf.Lerp(1,clump,s.clumpDensity))continue;
                            float height01=Mathf.Lerp((float)rng.NextDouble(),clump,s.clumpHeight);
                            var k=new Vector3Int(Mathf.FloorToInt(p.x/s.tileSize),Mathf.FloorToInt(p.y/s.verticalSlice),Mathf.FloorToInt(p.z/s.tileSize));
                            int i0=ix[i],i1=ix[i+1],i2=ix[i+2];float w0=1-u-v;
                            Vector2 texUV=hasUV?uv[i0]*w0+uv[i1]*u+uv[i2]*v:Vector2.zero;
                            Color vc=hasColors?colors[i0]*w0+colors[i1]*u+colors[i2]*v:Color.white;
                            Vector3 surfaceNormal=s.inheritSurfaceNormal&&hasNormals?(normals[i0]*w0+normals[i1]*u+normals[i2]*v).normalized:face;
                            if(surfaceNormal.sqrMagnitude<.5f)surfaceNormal=face;else if(Vector3.Dot(surfaceNormal,face)<0)surfaceNormal=-surfaceNormal;
                            int species=profiles.Length>1?PickSpecies(cumulative,totalWeight,rng.NextDouble()):0;
                            var profile=profiles[species];
                            byte angle=b.useTraits?Orientation(p,s.clumpSize,s.seed,s.clumpOrientation,(float)rng.NextDouble()):(byte)0;
                            Color mask=placement.Active?placement.Sample(texUV,vc):Color.white;
                            if(placement.Active && !placement.Allows(surfacePoint,mask,maskRandom.NextDouble()))continue;
                            if(GrassPlacementMask.HasSpeciesPaint(profile) && SpeciesMaskRandom(surfacePoint,s.seed)>=placement.SpeciesDensity(profile,surfacePoint))continue;
                            if(candidateLimit==0 && b.total>=s.maxBlades)throw new InvalidOperationException("Accepted root budget exceeded. For a large landscape, use the Camera rendering method with automatic procedural placement, or reduce planted density.");
                            if(!tiles.TryGetValue(k,out var list))tiles.Add(k,list=new List<Root>());
                            var root=new Root{p=p,h=Mathf.Lerp(profile.heightMin,profile.heightMax,height01)*placement.HeightScale(mask),surface=sampler.Sample(source,texUV,vc),bakedLight=lm.Valid?lm.Sample(lmUV[i0]*w0+lmUV[i1]*u+lmUV[i2]*v,surfaceNormal):default,normal=GrassSurfaceSampler.EncodeNormal(surfaceNormal),species=(byte)species,angle=angle,exposure=wind!=null?wind.Sample(p):GrassWindExposure.Open};
                            list.Add(root);b.total++;
                            if(aggregateSamples!=null)aggregateSamples.Add(new GrassAggregateBuilder.Sample{p=root.p,height=root.h,color=root.surface,exposure=root.exposure,rootTint=GrassSurfaceSampler.WorkingColor(profile.rootColor),tipTint=GrassSurfaceSampler.WorkingColor(profile.tipColor)});
                        }
                        if(aggregateSamples!=null)b.aggregate.AddTriangle(aggregateSamples,face);
                        if(candidateLimit>0 && visited>=candidateLimit)return tiles;
                    }
                }
            }
            foreach(var t in terrains??Array.Empty<Terrain>())
            {
                progress?.Invoke($"Planting terrain {t.name}",.1f+.4f*sourceIndex++/Mathf.Max(1,filters.Length+terrains.Length));
                var terrain=new GrassTerrainSource(t,s,sampler);if(!terrain.Eligible(s))continue;
                var lm=candidateLimit==0?sampler.lightmaps.Get(t.lightmapIndex,t.lightmapScaleOffset,true):default;
                var material=terrain.Material;var cumulative=new double[profiles.Length];double totalWeight=0;
                for(int pi=0;pi<profiles.Length;pi++){if(Matches(profiles[pi].materialFilter,material?material.name:""))totalWeight+=profiles[pi].weight;cumulative[pi]=totalWeight;}
                if(totalWeight<=0)continue;
                float slope=Mathf.Cos(s.maxSlope*Mathf.Deg2Rad);
                int triangleIndex=0;
                foreach(var tri in terrain.Triangles())
                {
                    if((++triangleIndex&65535)==0)progress?.Invoke($"Planting terrain {t.name}",.1f+.4f*(sourceIndex-1)/Mathf.Max(1,filters.Length+terrains.Length));
                    Vector3 cross=tri.Cross;float mag=cross.magnitude;if(!AcceptTriangle(cross,mag,false,slope))continue;
                    double expected=(double)mag*.5*(s.independentSpeciesDensities?totalWeight:s.density)*densityScale;
                    if(candidateLimit==0 && expected>=int.MaxValue-1d)throw new InvalidOperationException("Too many candidates on one triangle. Use automatic procedural placement or reduce density.");
                    if(candidateLimit>0)expected=Math.Min(expected,candidateLimit);
                    int n=(int)expected;if(rng.NextDouble()<expected-n)n++;

                    if(candidateLimit>0)n=Math.Min(n,candidateLimit-visited);
                    if(n==0)continue;
                    var aggregateSamples=b.aggregate!=null?new List<GrassAggregateBuilder.Sample>():null;
                    Vector3 face=cross/mag;
                    for(int j=0;j<n;j++)
                    {
                        if(candidateLimit>0)visited++;
                        else if((j&65535)==65535)progress?.Invoke("Evaluating placement masks",.4f);
                        float u=(float)rng.NextDouble(),v=(float)rng.NextDouble();if(u+v>1){u=1-u;v=1-v;}
                        Vector3 surfacePoint=tri.a+(tri.b-tri.a)*u+(tri.c-tri.a)*v;
                        Vector2 texUV=terrain.UV(surfacePoint);surfacePoint.y=terrain.Height(texUV);
                        Vector3 p=surfacePoint;p.y+=s.rootOffset;
                        float clump=ClumpField(p,s.clumpSize,s.seed);
                        if(rng.NextDouble()>Mathf.Lerp(1,clump,s.clumpDensity))continue;
                        float height01=Mathf.Lerp((float)rng.NextDouble(),clump,s.clumpHeight);
                        float layerDensity=terrain.Density(texUV);if(layerDensity<=0 || (layerDensity<1 && maskRandom.NextDouble()>=layerDensity))continue;
                        Color mask=placement.Active?placement.Sample(texUV,Color.white):Color.white;
                        if(placement.Active && !placement.Allows(surfacePoint,mask,maskRandom.NextDouble()))continue;
                        var k=new Vector3Int(Mathf.FloorToInt(p.x/s.tileSize),Mathf.FloorToInt(p.y/s.verticalSlice),Mathf.FloorToInt(p.z/s.tileSize));
                        Vector3 surfaceNormal=s.inheritSurfaceNormal?terrain.Normal(texUV):face;
                        int species=profiles.Length>1?PickSpecies(cumulative,totalWeight,rng.NextDouble()):0;var profile=profiles[species];
                        byte angle=b.useTraits?Orientation(p,s.clumpSize,s.seed,s.clumpOrientation,(float)rng.NextDouble()):(byte)0;
                        if(GrassPlacementMask.HasSpeciesPaint(profile) && SpeciesMaskRandom(surfacePoint,s.seed)>=placement.SpeciesDensity(profile,surfacePoint))continue;
                        if(candidateLimit==0 && b.total>=s.maxBlades)throw new InvalidOperationException("Accepted root budget exceeded. For a large landscape, use the Camera rendering method with automatic procedural placement, or reduce planted density.");
                        if(!tiles.TryGetValue(k,out var list))tiles.Add(k,list=new List<Root>());
                        var root=new Root{p=p,h=Mathf.Lerp(profile.heightMin,profile.heightMax,height01)*placement.HeightScale(mask),surface=terrain.ColorAt(texUV),bakedLight=lm.Sample(texUV,surfaceNormal),normal=GrassSurfaceSampler.EncodeNormal(surfaceNormal),species=(byte)species,angle=angle,exposure=wind!=null?wind.Sample(p):GrassWindExposure.Open};
                        list.Add(root);b.total++;
                        if(aggregateSamples!=null)aggregateSamples.Add(new GrassAggregateBuilder.Sample{p=root.p,height=root.h,color=root.surface,exposure=root.exposure,rootTint=GrassSurfaceSampler.WorkingColor(profile.rootColor),tipTint=GrassSurfaceSampler.WorkingColor(profile.tipColor)});
                    }
                    if(aggregateSamples!=null)b.aggregate.AddTriangle(aggregateSamples,face);
                    if(candidateLimit>0 && visited>=candidateLimit)return tiles;
                }
            }
            return tiles;
        }
        // The preview uses exactly the same scatter rules as the bake, but does not
        // construct blocks, atlas textures, scene objects or wind shelter data.
        internal const int PreviewCandidateLimit=8192;
        internal struct PreviewBlade
        {
            internal Vector3 root;
            internal float height,width,bend,angle;
            internal Color baseColor,tipColor,bloomColor;
            internal GrassGeometryFamily family;
            internal GrassPlantGeometry.Template custom;
            internal Color ground;
            internal bool inheritGround;
        }
        internal static List<PreviewBlade> PreviewRoots(IEnumerable<MeshFilter> sources,GrassSettings s,double candidates,out double densityScale,out int visited,IEnumerable<Terrain> terrains=null)
        {
            var profiles=ValidateProfiles(s);
            if(double.IsNaN(candidates)||double.IsInfinity(candidates)||candidates<0)throw new ArgumentException("Invalid preview estimate.");
            // Leave headroom for stochastic rounding on the reduced-density path.
            var b=new Baker{s=s,profiles=profiles,useTraits=profiles.Length>1||s.clumpOrientation>0};
            int candidateLimit=Math.Min(PreviewCandidateLimit,65535/profiles.Where(p=>p.weight>0).Select(b.PreviewVertexCount).DefaultIfEmpty(7).Max());
            densityScale=candidates<=candidateLimit*.75?1d:candidateLimit*.75/candidates;
            var sampler=new GrassSurfaceSampler(s);var placement=new GrassPlacementMask(s,sampler);
            var tiles=ScatterRoots(OrderedSources(sources),b,sampler,placement,null,new System.Random(s.seed),new System.Random(unchecked(s.seed^0x3f2985a1)),null,densityScale,candidateLimit,out visited,OrderedTerrains(terrains));
            var result=new List<PreviewBlade>(b.total);uint id=0;
            foreach(var tile in tiles.OrderBy(t=>t.Key.x).ThenBy(t=>t.Key.y).ThenBy(t=>t.Key.z))
                foreach(var root in tile.Value)
                {
                    var profile=profiles[root.species];float rnd=Random01(id),r2=Random01(id^0x9e3779b9u);id++;
                    var ground=(Color)root.surface;
                    var baseColor=GrassSurfaceSampler.WorkingColor(profile.rootColor);
                    var tipColor=GrassSurfaceSampler.WorkingColor(profile.tipColor);
                    if(s.inheritGroundColor){baseColor=Color.Lerp(baseColor,ground,.65f);tipColor=Color.Lerp(tipColor,ground,.15f);}
                    result.Add(new PreviewBlade{root=root.p,height=root.h,width=Mathf.Lerp(profile.widthMin,profile.widthMax,r2),bend=profile.bend*Mathf.Lerp(.4f,1,r2),angle=(b.useTraits?root.angle/256f:rnd)*2*Mathf.PI,baseColor=baseColor,tipColor=tipColor,family=profile.geometry,custom=profile.geometry==GrassGeometryFamily.Custom?b.Custom(profile)[0]:null,ground=ground,inheritGround=s.inheritGroundColor,bloomColor=GrassSurfaceSampler.WorkingColor(profile.bloomColor)});
                }
            return result;
        }
        internal static GameObject BakePatch(IEnumerable<MeshFilter> sources,GrassSettings s,GrassPatch patch,Action<string,float> progress=null,IEnumerable<Terrain> terrainSources=null)
        {
            var bakeClock=System.Diagnostics.Stopwatch.StartNew();
            progress?.Invoke("Checking settings and scene",0);
            var previous=patch.FindOutput();
            var profiles=ValidateProfiles(s);
            var wind=s.bakeWindExposure?new GrassWindExposure(s):null;
            var extraSpecies=s.species??Array.Empty<GrassSpecies>();
            if(s.useLightVolumes)GrassLightVolumes.Generate(extraSpecies.Any(p=>p.weight>0&&p.geometry==GrassGeometryFamily.Custom));
            var shader=GrassLightVolumes.GetShader(false,s.useLightVolumes);
            if(!shader || !shader.isSupported)throw new InvalidOperationException("Grass shader is unsupported on the current editor graphics backend.");
            if(!SystemInfo.SupportsTextureFormat(TextureFormat.RGBAFloat))throw new InvalidOperationException("RGBAFloat data textures unsupported.");
            var b=new Baker{s=s,shader=shader,profiles=profiles,HeightMax=profiles.Max(p=>p.heightMax),WidthMax=profiles.Max(p=>p.widthMax),useTraits=profiles.Length>1||s.clumpOrientation>0,aggregate=s.aggregateLOD?new GrassAggregateBuilder(s):null};var sampler=new GrassSurfaceSampler(s);b.lightmaps=sampler.lightmaps;var placement=new GrassPlacementMask(s,sampler);var maskRandom=new System.Random(unchecked(s.seed^0x3f2985a1));var rng=new System.Random(s.seed);
            foreach(var p in profiles)if(p.weight>0&&p.geometry==GrassGeometryFamily.Custom){if(!p.plantTemplate || !AssetDatabase.Contains(p.plantTemplate))throw new InvalidOperationException("Save the custom plant template as a project asset: "+p.name);b.Custom(p);}
            var filters=OrderedSources(sources);var terrains=OrderedTerrains(terrainSources);
            if(terrains.Any(t=>t.gameObject.scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene()))throw new InvalidOperationException("All terrains must be in the active scene.");
            if(filters.Any(f=>f.gameObject.scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene()))throw new InvalidOperationException("All sources must be in the active scene.");
            double setupSeconds=bakeClock.Elapsed.TotalSeconds;
            progress?.Invoke("Analysing planting surfaces",.08f);
            var terrainSnapshots=GrassSurfaceField.Unsupported(s)==null && s.placementStorage!=GrassPlacementStorage.ExplicitRoots && s.placementStorage!=GrassPlacementStorage.TriangleRecords
                ?new Dictionary<Terrain,GrassTerrainSource>():null;
            var sourceAnalysis=GrassSourceAnalysis.Capture(filters,s,terrains,terrainSnapshots);
            double analysisSeconds=bakeClock.Elapsed.TotalSeconds-setupSeconds;
            if(s.placementStorage==GrassPlacementStorage.TriangleRecords || (s.placementStorage==GrassPlacementStorage.Auto && GrassSurfaceField.Unsupported(s)!=null && GrassTrianglePlacement.Unsupported(s)==null))
                return BakeTriangles(b,filters,terrains,patch,previous,sourceAnalysis,sampler,placement,progress);
            if(GrassSurfaceField.Requested(s,sourceAnalysis))
            {
                // Prefer fields for ordinary lawns regardless of candidate count.
                // If a single-valued field cannot represent stacked geometry, use
                // procedural triangles, never the oversized explicit-root path.
                try{return BakeField(b,filters,terrains,patch,previous,sourceAnalysis,sampler,placement,progress,bakeClock,setupSeconds,analysisSeconds,terrainSnapshots);}
                catch(GrassSurfaceField.OverlappingSurfacesException) when(s.placementStorage==GrassPlacementStorage.Auto)
                {
                    terrainSnapshots?.Clear();
                    return BakeTriangles(b,filters,terrains,patch,previous,sourceAnalysis,sampler,placement,progress);
                }
                catch(GrassSurfaceField.FieldExtentException) when(s.placementStorage==GrassPlacementStorage.Auto)
                {
                    terrainSnapshots?.Clear();
                    return BakeTriangles(b,filters,terrains,patch,previous,sourceAnalysis,sampler,placement,progress);
                }
                catch(GrassSurfaceField.EmptyFieldException) when(s.placementStorage==GrassPlacementStorage.Auto)
                {
                    // Sub-texel verges or painted islands may contain eligible triangle area
                    // even if they miss every field sample. Try the geometry representation.
                    terrainSnapshots?.Clear();
                    return BakeTriangles(b,filters,terrains,patch,previous,sourceAnalysis,sampler,placement,progress);
                }
            }
            var tiles=ScatterRoots(filters,b,sampler,placement,wind,rng,maskRandom,progress,1d,0,out _,terrains);
            if(wind!=null)Debug.Log($"Silky Grass wind exposure: {wind.TriangleCount:N0} occluder triangles, {wind.SampleCount:N0} shared directional samples.");
            if(b.total==0)throw new InvalidOperationException("No grass roots. Check selection, material filter, slopes, placement mask, painted density and exclusions.");
            progress?.Invoke("Organising planted roots",.5f);
            int first=0;
            foreach(var tile in tiles.OrderBy(t=>t.Key.x).ThenBy(t=>t.Key.y).ThenBy(t=>t.Key.z))
            {
                foreach(var familyGroup in tile.Value.GroupBy(r=>(family:profiles[r.species].geometry,customId:b.CustomId(profiles[r.species]))).OrderBy(g=>g.Key.family).ThenBy(g=>g.Key.customId))
                {
                var list=familyGroup.ToList();
                if(s.spatialLODOrder)
                {
                    Vector3 origin=b.Origin(tile.Key);
                    list=list.OrderBy(r=>Morton(r,origin,b.Size)).ToList();
                    // Each consecutive group of 16 occupies a local spatial stratum. Strides 4/16 sample every stratum.
                    for(int start=0;start<list.Count;start+=16)for(int i=Mathf.Min(start+15,list.Count-1);i>start;i--){int j=rng.Next(start,i+1);var tmp=list[i];list[i]=list[j];list[j]=tmp;}
                }
                else for(int i=list.Count-1;i>0;i--){int j=rng.Next(i+1);var tmp=list[i];list[i]=list[j];list[j]=tmp;}
                int capacity=b.GroupCapacity(familyGroup.Key.family,familyGroup.Key.customId);
                for(int i=0;i<list.Count;i+=capacity)
                { int n=Mathf.Min(capacity,list.Count-i);b.blocks.Add(new Block{family=familyGroup.Key.family,customId=familyGroup.Key.customId,key=tile.Key,page=i/capacity,id=b.blocks.Count,first=first,roots=list.GetRange(i,n).ToArray()});first+=n; }
                }
            }
            bool committed=false;
            try
            {
                b.root=new GameObject(patch.name);b.root.SetActive(false);
                progress?.Invoke("Packing placement textures",.6f);b.Pack();bool active=true;
                int built=0,backendCount=new[]{GrassBackend.Camera,GrassBackend.Native,GrassBackend.Regional,GrassBackend.Baked}.Count(mode=>(s.backends&mode)!=0);
                void Build(GrassBackend mode,Action<Transform> build)
                {
                    if((s.backends&mode)==0)return;
                    progress?.Invoke("Building "+mode+" renderer",.7f+.2f*built++/Mathf.Max(1,backendCount));
                    var go=b.Group(mode.ToString(),b.root.transform);
                    long oldV=b.carrierVertices,oldI=b.carrierIndices,oldR=b.rendererCount,oldL=b.lookupTexels,oldS=b.submittedSlots;
                    build(go.transform);go.SetActive(active);active=false;
                    Debug.Log($"Silky Grass {mode}: {b.rendererCount-oldR:N0} renderers; {b.carrierVertices-oldV:N0} unique mesh vertices; {b.carrierIndices-oldI:N0} indices; {b.lookupTexels-oldL:N0} camera lookup texels; {b.submittedSlots-oldS:N0} total renderer vertex capacity (before culling/instancing)",go);
                }
                void Families(Transform parent,Action<Transform,List<Block>,string> emit)
                {
                    var groups=b.blocks.GroupBy(x=>(family:x.family,customId:x.customId)).OrderBy(g=>g.Key.family).ThenBy(g=>g.Key.customId).ToArray();
                    foreach(var group in groups)
                    {
                        b.family=group.Key.family;b.customId=group.Key.customId;string label=b.family==GrassGeometryFamily.Ribbon?"global":b.family==GrassGeometryFamily.Custom?"Custom_"+b.customId:b.family.ToString();
                        var destination=groups.Length==1&&b.family==GrassGeometryFamily.Ribbon?parent:b.Group(label,parent).transform;
                        emit(destination,group.ToList(),label);
                    }
                    b.family=GrassGeometryFamily.Ribbon;b.customId=0;
                }
                Build(GrassBackend.Camera,t=>Families(t,(p,g,label)=>b.Camera(p,g,label)));
                Build(GrassBackend.Native,t=>Families(t,(p,g,label)=>b.Native(p,g)));
                Build(GrassBackend.Regional,t=>Families(t,(p,bs,label)=>{int region=0;foreach(var g in bs.GroupBy(x=>new Vector2Int(FloorDiv(x.key.x,s.regionTiles),FloorDiv(x.key.z,s.regionTiles))))b.Camera(b.Group(g.Key.ToString(),p).transform,g.ToList(),(label=="global"?"":label+"_")+"region"+region++,true);}));
                Build(GrassBackend.Baked,t=>Families(t,(p,g,label)=>b.Baked(p,g)));
                if(b.aggregate!=null && b.aggregate.patches.Count>0){progress?.Invoke("Building distant canopy",.9f);b.Aggregate(b.Group("Shared distant aggregate (optional)",b.root.transform).transform);}
                progress?.Invoke("Saving generated assets",.95f);
                // Carry live material settings forward; only bake-dependent fields come from the recipe.
                GrassMaterialGUI.CopyLiveSettings(patch,b.pending.OfType<Material>());
                patch.Commit(b.root,b.pending,previous,b.total,b.blocks.Count,(int)b.rendererCount,sourceAnalysis.fingerprint);committed=true;
                patch.RememberBuildAnalysis(sourceAnalysis,s);
                patch.RememberAppearance();
                if(!patch.SceneManaged)AssetDatabase.SaveAssetIfDirty(patch);
                Debug.Log($"Silky Grass: {b.total:N0} roots, {b.blocks.Count:N0} blocks, raw root payload {b.total*8/1048576.0:F2} MiB ({(b.wideRoots?"RGBA16 UNorm":"2x RGBA8")}), assets {AssetDatabase.GetAssetPath(patch)}",b.root);
                int normalTraitBytes=b.packedNormalTraits?4:
                    (b.traits?(b.traits.graphicsFormat==GraphicsFormat.R8G8_UNorm?2:4):0)+
                    (b.normals?(b.normals.graphicsFormat==GraphicsFormat.R8G8_UNorm?2:4):0);
                int surfaceExposureBytes=b.packedSurfaceExposure?8:(b.surface?4:0)+(b.exposure?4:0);
                int extra=normalTraitBytes+surfaceExposureBytes+(b.bakedLight?b.lightmaps.BytesPerReference:0);
                Debug.Log($"Silky Grass packed attributes: normal/traits {b.packedNormalTraits}, surface/exposure {b.packedSurfaceExposure}.",b.root);
                if(b.useTraits)Debug.Log("Silky Grass species counts: "+string.Join(", ",b.blocks.SelectMany(x=>x.roots).GroupBy(r=>r.species).OrderBy(g=>g.Key).Select(g=>$"{profiles[g.Key].name}: {g.Count():N0}")),b.root);
                Debug.Log($"Silky Grass optional root data: {extra} additional bytes/root, {b.total*extra/1048576.0:F2} MiB raw; color space {QualitySettings.activeColorSpace}.",b.root);return b.root;
            }
            catch
            {
                if(committed){Debug.LogWarning("Silky Grass: bake committed, but a later diagnostic failed.",b.root);return b.root;}
                if(b.root)Object.DestroyImmediate(b.root);
                var retained=new HashSet<Object>(patch.AllGenerated);
                foreach(var o in b.pending)if(o && !retained.Contains(o))
                {
                    // Pending objects are newly allocated. Never destroy an unexpected foreign persistent asset.
                    string objectPath=AssetDatabase.GetAssetPath(o);
                    string patchPath=AssetDatabase.GetAssetPath(patch);
                    // A failed attachment may not yet be classified as a sub-asset.
                    // Pending objects are newly allocated; never touch the container or a foreign asset.
                    if(!string.IsNullOrEmpty(patchPath) && objectPath==patchPath && o!=patch && !AssetDatabase.IsMainAsset(o))Object.DestroyImmediate(o,true);
                    else if(string.IsNullOrEmpty(objectPath) && !EditorUtility.IsPersistent(o))Object.DestroyImmediate(o);
                    else Debug.LogWarning("Silky Grass: unexpected persistent object retained during rollback: "+o.name,patch);
                }
                AssetDatabase.SaveAssets();throw;
            }
        }
        static GameObject BakeField(Baker b,MeshFilter[] filters,Terrain[] terrains,GrassPatch patch,GameObject previous,GrassSourceAnalysis analysis,GrassSurfaceSampler sampler,GrassPlacementMask placement,Action<string,float> progress,System.Diagnostics.Stopwatch bakeClock,double setupSeconds,double analysisSeconds,Dictionary<Terrain,GrassTerrainSource> terrainSnapshots)
        {
            double begin=bakeClock.Elapsed.TotalSeconds;
            var s=b.s;var plan=GrassSurfaceField.MakePlan(s,analysis);
            if(s.useLightVolumes)GrassLightVolumes.Generate(false,true);
            var fieldShader=GrassLightVolumes.GetFieldShader(s.useLightVolumes);
            var field=new GrassSurfaceField(plan,s,sampler,placement,progress);
            double fieldSetupSeconds=bakeClock.Elapsed.TotalSeconds-begin;
            double rasterBegin=bakeClock.Elapsed.TotalSeconds;
            progress?.Invoke("Rasterizing compact surface field",.2f);field.Fill(filters,terrains,terrainSnapshots);terrainSnapshots?.Clear();
            double rasterSeconds=bakeClock.Elapsed.TotalSeconds-rasterBegin;
            bool committed=false;
            try
            {
                b.root=new GameObject(patch.name);b.root.SetActive(false);b.shareProjectCarriers=patch.SceneManaged;
                double packBegin=bakeClock.Elapsed.TotalSeconds;
                progress?.Invoke("Packing surface field textures",.6f);var textures=field.Textures(b.pending);
                double packSeconds=bakeClock.Elapsed.TotalSeconds-packBegin;
                double rendererBegin=bakeClock.Elapsed.TotalSeconds;
                var group=b.Group("Surface Field",b.root.transform);
                var bounds=plan.bounds;bounds.Expand(new Vector3(2*(b.HeightMax+2*b.WidthMax+plan.resolution+.1f),2*(b.HeightMax+Mathf.Abs(s.rootOffset)+plan.resolution*plan.gradient+.1f),2*(b.HeightMax+2*b.WidthMax+plan.resolution+.1f)));
                // World-space carrier bounds cover only the represented field. The same
                // fixed mesh is shared by all draw chunks of a particular size and LOD.
                b.useTraits=false;
                var prototype=new Material(fieldShader);b.Save(prototype,"fieldMaterialTemplate");
                prototype.EnableKeyword("WG_SPECULAR");prototype.SetFloat("_Specular",1);
                if(s.useLightVolumes)GrassLightVolumes.SpecializeMode(prototype);
                if(s.interactiveDeformation)prototype.EnableKeyword("WG_INTERACTION");
                if(s.inheritSurfaceNormal)prototype.EnableKeyword("WG_NORMALS");
                field.BindStorage(prototype,textures);
                field.BindLightmap(prototype,textures[5]);
                prototype.SetVector("_FieldGrid",new Vector4(plan.origin.x,plan.origin.y,plan.resolution,1/plan.resolution));
                prototype.SetVector("_FieldSize",new Vector4(plan.width,plan.height,0,0));
                prototype.SetVector("_FieldHeight",new Vector4(plan.baseY,plan.rangeY,plan.gradient,s.rootOffset));
                uint seed=unchecked((uint)s.seed);
                if(field.Mixed){prototype.EnableKeyword("WG_FIELD_MIXTURE");prototype.SetTexture("_FieldMixture",textures[3]);prototype.SetTexture("_FieldWeights",textures[4]);}
                prototype.SetVector("_FieldClump",new Vector4(s.clumpHeight,s.clumpOrientation,0,0));
                prototype.SetVector("_Distances",new Vector4(s.nearDistance,s.midDistance,s.farDistance,0));
                prototype.SetFloat("_BoundsWidthMax",b.WidthMax);
                prototype.SetFloat("_GroundColorInfluence",s.inheritGroundColor ? .65f : 0);
                int index=0;long totalSlots=0,legacyDraws=0,logicalVertices=0;
                int ribbonLimit=GrassSurfaceField.ProductionVertexLimit(GrassSurfaceField.FieldRibbonVertexLimit);
                int positionStride=SystemInfo.SupportsVertexAttributeFormat(VertexAttributeFormat.Float16,4)?8:12;
                long ribbonOldBytes=0,ribbonNewBytes=0;
                long sparseBytes=0,sparseOldSlots=0,sparseOldVertices=0;
                var speciesWindows=new List<(int profile,float spacing,Vector3 distances,GrassSurfaceField.Window[] windows)>();
                for(int pi=0;pi<b.profiles.Length;pi++)
                {
                    float share=field.maxShare[pi];if(share<=0)continue;
                    float spacing=plan.spacing/Mathf.Sqrt(share);
                    var distances=GrassSpeciesVisibility.Distances(s,b.profiles[pi]);
                    var windows=GrassSurfaceField.PlacementWindows(plan,distances,spacing);totalSlots+=windows.Sum(w=>w.Slots);
                    speciesWindows.Add((pi,spacing,distances,windows));
                }
                int ribbonSpecies=speciesWindows.Count(e=>b.profiles[e.profile].geometry==GrassGeometryFamily.Ribbon);
                if(totalSlots>GrassSurfaceField.MaxSlots)throw new InvalidOperationException("Species mixtures exceed 4 million camera candidate slots. Reduce species densities or shorten Rendering > Visibility distances.");
                // Build one exact logical range per species and LOD before
                // creating renderers. Pair only compatible unpainted ribbons.
                var ranges=new List<(int profile,float spacing,Vector3 distances,GrassSurfaceField.Window window,Vector2Int shape,int total,GrassSparseDispatch.Work work)>();
                foreach(var entry in speciesWindows)
                {
                    var profile=b.profiles[entry.profile];b.family=profile.geometry;b.customId=b.CustomId(profile);
                    foreach(var lodGroup in entry.windows.GroupBy(w=>w.lod))
                    {
                        var ring=lodGroup.ToArray();var window=ring[0];
                        var shape=GrassSurfaceField.RingDimensions(ring);int total=checked((int)ring.Sum(w=>w.Slots));
                        int vpb=b.VerticesPerRoot(window.lod),oldCap=MaxCarrierVertices/vpb;
                        legacyDraws+=ring.Sum(w=>(w.Slots+oldCap-1)/oldCap);logicalVertices+=(long)total*vpb;
                        sparseOldSlots+=total;sparseOldVertices+=(long)total*vpb;
                        if(b.family==GrassGeometryFamily.Ribbon && ribbonSpecies==1)
                            ribbonOldBytes+=GrassFieldDispatch.MeshBytes(GrassSurfaceField.CarrierSlots(total,vpb,ribbonLimit),window.lod,positionStride);
                        GrassSparseDispatch.Work work=null;
                        if(field.Sparse!=null && (ribbonSpecies<=1 || b.family!=GrassGeometryFamily.Ribbon) &&
                            SystemInfo.IsFormatSupported(GraphicsFormat.R32_UInt,FormatUsage.Sample))
                        {
                            float inner=window.lod==0?0:entry.distances[window.lod-1];
                            work=GrassSparseDispatch.Choose(field.Sparse,plan.width,plan.height,plan.resolution,entry.spacing,
                                window.lod,inner,entry.distances[window.lod],total,SystemInfo.maxTextureSize,GrassSparseDispatch.MaxFieldBytes-sparseBytes);
                            if(work!=null)
                            {
                                sparseBytes+=work.Bytes;totalSlots-=total-work.slots;
                                logicalVertices-=(long)(total-work.slots)*vpb;total=work.slots;
                            }
                        }
                        if(b.family==GrassGeometryFamily.Ribbon && ribbonSpecies==1)
                            ribbonNewBytes+=GrassFieldDispatch.MeshBytes(GrassSurfaceField.CarrierSlots(total,vpb,ribbonLimit),window.lod,positionStride)+(work?.Bytes??0);
                        ranges.Add((entry.profile,entry.spacing,entry.distances,window,shape,total,work));
                    }
                }
                // A reduced draw count may make the remaining unique carrier larger.
                // Reject a ribbon plan that increases its raw referenced mesh + work
                // payload across the three LODs. Other systems may still share old meshes.
                if(ribbonNewBytes>ribbonOldBytes)
                {
                    for(int ri=0;ri<ranges.Count;ri++)
                    {
                        var r=ranges[ri];if(r.work==null || b.profiles[r.profile].geometry!=GrassGeometryFamily.Ribbon)continue;
                        int old=checked((int)speciesWindows.First(e=>e.profile==r.profile).windows.Where(w=>w.lod==r.window.lod).Sum(w=>w.Slots));
                        totalSlots+=old-r.total;logicalVertices+=(long)(old-r.total)*(7-2*r.window.lod);sparseBytes-=r.work.Bytes;
                        r.total=old;r.work=null;ranges[ri]=r;
                    }
                }
                foreach(var r in ranges)if(r.work!=null)r.work.Save(b.pending);
                var rangeLookup=ranges.ToDictionary(r=>(r.profile,r.window.lod));
                int previousDraws=0,pairedDraws=0;
                Vector4 Lattice(int pi,float spacing)
                {
                    uint speciesSeed=pi==0?seed:unchecked(seed^(uint)pi*0x9e3779b9u);
                    return new Vector4(spacing,speciesSeed&65535u,speciesSeed>>16,b.profiles[pi].heightMin);
                }
                Vector4 Window(GrassSurfaceField.Window w,int start)=>new Vector4(w.x,w.z,w.direct?-w.width:w.width,start);
                void Emit(int pi,int lod,int start,int slots,int second=-1,int split=0)
                {
                    var entry=rangeLookup[(pi,lod)];var profile=b.profiles[pi];
                    b.family=profile.geometry;b.customId=b.CustomId(profile);
                    var mat=b.Save(new Material(prototype),"fieldMaterial_"+index);mat.enableInstancing=false;
                    mat.SetVector("_Distances",GrassSpeciesVisibility.Uniform(entry.distances));
                    mat.SetVector("_FieldLattice",Lattice(pi,entry.spacing));
                    mat.SetFloat("_HeightMax",profile.heightMax);
                    mat.SetVector("_WidthRange",new Vector4(profile.widthMin,profile.widthMax,0,0));
                    mat.SetColor("_RootColor",profile.rootColor);mat.SetColor("_TipColor",profile.tipColor);mat.SetFloat("_Bend",profile.bend);
                    mat.SetFloat("_FieldWindResponse",profile.windResponse);mat.SetColor("_FieldBloom",profile.bloomColor);
                    mat.SetFloat("_FieldSpecies",pi);
                    if(field.paintTextures.TryGetValue(pi,out var paintData))
                    {
                        mat.EnableKeyword("WG_FIELD_PAINT");mat.SetTexture("_FieldPaint",paintData.texture);
                        mat.SetVector("_FieldPaintRect",paintData.rect);mat.SetFloat("_FieldPaintInitial",paintData.initial);
                    }
                    if(b.family==GrassGeometryFamily.Custom)mat.EnableKeyword("WG_FIELD_CUSTOM");
                    else if(b.family!=GrassGeometryFamily.Ribbon)mat.EnableKeyword("WG_PLANT");
                    mat.SetVector("_FieldWindow",Window(entry.window,start));
                    mat.SetVector("_FieldDispatch",new Vector4(entry.shape.x,entry.shape.y,entry.total,0));
                    if(entry.work!=null)entry.work.Bind(mat);
                    if(second>=0)
                    {
                        var other=rangeLookup[(second,lod)];var p=b.profiles[second];
                        mat.EnableKeyword("WG_FIELD_PAIR");
                        mat.SetVector("_FieldPairLattice",Lattice(second,other.spacing));
                        mat.SetVector("_FieldPairWindow",Window(other.window,0));
                        mat.SetVector("_FieldPairDispatch",new Vector4(other.shape.x,other.shape.y,other.total,0));
                        mat.SetVector("_FieldPairInfo",new Vector4(p.heightMax,second,split,0));
                        mat.SetVector("_FieldPairProfile",new Vector4(p.widthMin,p.widthMax,p.bend,p.windResponse));
                        mat.SetColor("_FieldPairRootColor",p.rootColor);mat.SetColor("_FieldPairTipColor",p.tipColor);
                        pairedDraws++;
                    }
                    var mesh=b.SharedCarrier(lod,slots,true);
                    string label=second<0?profile.name:profile.name+" + "+b.profiles[second].name;
                    b.Renderer(group.transform,label+" L"+lod+" / "+index++,mesh,mat,bounds.center,bounds.size);
                }
                // Ribbon LOD distances are identical, but lattice spacing, seed,
                // height, colour and shape remain per species. No mask sharing.
                foreach(var lodGroup in ranges.Where(r=>b.profiles[r.profile].geometry==GrassGeometryFamily.Ribbon).GroupBy(r=>r.window.lod))
                {
                    int lod=lodGroup.Key,v=7-2*lod;
                    var items=lodGroup.Select(r=>new GrassFieldDispatch.Range{profile=r.profile,slots=r.total,pairable=r.work==null && !field.paintTextures.ContainsKey(r.profile)}).ToArray();
                    previousDraws+=items.Sum(r=>GrassSurfaceField.CarrierDraws(r.slots,v,ribbonLimit));
                    foreach(var draw in GrassFieldDispatch.Plan(items,lod,ribbonLimit,positionStride))
                        Emit(draw.profile,lod,draw.start,draw.slots,draw.secondProfile,draw.split);
                }
                foreach(var entry in ranges.Where(r=>b.profiles[r.profile].geometry!=GrassGeometryFamily.Ribbon))
                {
                    b.family=b.profiles[entry.profile].geometry;b.customId=b.CustomId(b.profiles[entry.profile]);
                    int lod=entry.window.lod,v=b.VerticesPerRoot(lod),limit=GrassSurfaceField.ProductionVertexLimit(GrassSurfaceField.FieldPlantVertexLimit);
                    int slots=GrassSurfaceField.CarrierSlots(entry.total,v,limit);
                    previousDraws+=GrassSurfaceField.CarrierDraws(entry.total,v,limit);
                    for(int start=0;start<entry.total;start+=slots)Emit(entry.profile,lod,start,slots);
                }
                if(sparseBytes>0)Debug.Log($"Silky Grass sparse dispatch: {sparseOldSlots:N0} -> {totalSlots:N0} logical candidate slots; {sparseOldVertices:N0} -> {logicalVertices:N0} logical vertices; {sparseBytes/1048576.0:F2} MiB work lookup.",b.root);
                if(pairedDraws>0)Debug.Log($"Silky Grass species dispatch: {previousDraws:N0} -> {index:N0} field renderers; {pairedDraws:N0} paired draws.",b.root);
                b.pending.Remove(prototype);Object.DestroyImmediate(prototype);
                double rendererSeconds=bakeClock.Elapsed.TotalSeconds-rendererBegin;
                double saveBegin=bakeClock.Elapsed.TotalSeconds;
                progress?.Invoke("Saving generated surface field",.95f);
                GrassMaterialGUI.CopyLiveSettings(patch,b.pending.OfType<Material>());
                int estimated=(int)Math.Min(int.MaxValue,Math.Round(field.expectedRoots));
                patch.Commit(b.root,b.pending,previous,estimated,field.occupied,(int)b.rendererCount,analysis.fingerprint);committed=true;
                patch.RememberBuildAnalysis(analysis,s,plan);
                patch.RememberAppearance();if(!patch.SceneManaged)AssetDatabase.SaveAssetIfDirty(patch);
                Debug.Log($"Silky Grass bake timing: {bakeClock.Elapsed.TotalSeconds:F2}s total; setup {setupSeconds:F2}s, source analysis {analysisSeconds:F2}s, field setup {fieldSetupSeconds:F2}s, raster {rasterSeconds:F2}s, texture packing {packSeconds:F2}s, carriers {rendererSeconds:F2}s, save {bakeClock.Elapsed.TotalSeconds-saveBegin:F2}s. Grid {plan.width}x{plan.height} at {plan.resolution:0.###}m.",b.root);
                Debug.Log($"Silky Grass field: {field.occupied:N0}/{plan.Samples:N0} occupied samples, {field.StorageSamples:N0} stored cells; ~{field.expectedRoots:N0} world roots (procedural); {(field.BaseTextureBytes+field.PaintBytes+field.LightmapBytes+sparseBytes)/1048576.0:F2} MiB field data; {totalSlots:N0} camera candidate slots; {b.rendererCount:N0} renderers.",b.root);
                Debug.Log($"Silky Grass raster staging: {field.RasterCells:N0}/{plan.Samples:N0} allocated payload cells; {field.RasterPayloadBytes/1048576.0:F2} MiB before packing (managed sample arrays only, not peak process memory).",b.root);
                LogDispatch(b,patch,legacyDraws,logicalVertices);
                return b.root;
            }
            catch
            {
                if(committed){Debug.LogWarning("Silky Grass: field bake committed, but a later diagnostic failed.",b.root);return b.root;}
                Rollback(b,patch);throw;
            }
        }
        static GameObject BakeTriangles(Baker b,MeshFilter[] filters,Terrain[] terrains,GrassPatch patch,GameObject previous,
            GrassSourceAnalysis analysis,GrassSurfaceSampler sampler,GrassPlacementMask placement,Action<string,float> progress)
        {
            var s=b.s;string unsupported=GrassTrianglePlacement.Unsupported(s);if(unsupported!=null)throw new InvalidOperationException(unsupported);
            if(s.useLightVolumes)GrassLightVolumes.Generate(false,false,true);
            var shader=GrassLightVolumes.GetTriangleShader(s.useLightVolumes);
            var triangles=new GrassTrianglePlacement(s,b.profiles,sampler,placement,progress);
            progress?.Invoke("Preparing procedural triangle records",.2f);triangles.Fill(filters,terrains);
            bool committed=false;
            try
            {
                b.root=new GameObject(patch.name);b.root.SetActive(false);b.useTraits=false;b.shareProjectCarriers=patch.SceneManaged;
                var group=b.Group("Triangle Records",b.root.transform);
                var packed=triangles.PackRecords();
                var records=b.FloatTexture(packed.records,"triangleRecords");
                long bytes=(long)records.width*records.height*16,totalSlots=0,legacyDraws=0,logicalVertices=0;int index=0;
                Texture2D bakedLight=null;if(packed.bakedLight!=null){int w=Mathf.Min(AtlasWidth,Mathf.NextPowerOfTwo(Mathf.Max(1,packed.triangleCount))),h=(packed.triangleCount+w-1)/w;var data=packed.bakedLight;Array.Resize(ref data,w*h);bakedLight=b.Save(sampler.lightmaps.Texture(w,h,data,"triangleLightmapAddress"),"triangleLightmapAddress");bytes+=(long)w*h*sampler.lightmaps.BytesPerReference;}
                uint seed=unchecked((uint)s.seed);
                int VertexLimit(int pi)=>GrassSurfaceField.ProductionVertexLimit(b.profiles[pi].geometry==GrassGeometryFamily.Ribbon?GrassSurfaceField.TriangleVertexLimit:GrassSurfaceField.FieldPlantVertexLimit);
                var windowMaps=new Dictionary<string,Texture2D>();
                foreach(var bucket in triangles.Pack(pi=>GrassSpeciesVisibility.Distances(s,b.profiles[pi]),
                    (pi,lod)=>b.profiles[pi].geometry==GrassGeometryFamily.Custom?b.Custom(b.profiles[pi])[lod].vertices.Count:GrassPlantGeometry.VertexCount(b.profiles[pi].geometry,lod),
                    VertexLimit,pi=>b.profiles[pi].geometry!=GrassGeometryFamily.Ribbon && b.profiles[pi].geometry!=GrassGeometryFamily.FoldedBlade && b.profiles[pi].geometry!=GrassGeometryFamily.Tuft))
                {
                    progress?.Invoke("Packing triangle work blocks",.65f);
                    var headers=b.PairTexture(bucket.headers,"triangleTileHeaders_"+index);
                    var works=b.PairTexture(bucket.works,"triangleWork_"+index);
                    bytes+=(headers.format==TextureFormat.RGFloat?8L:16L)*headers.width*headers.height+(works.format==TextureFormat.RGFloat?8L:16L)*works.width*works.height;
                    var profile=b.profiles[bucket.profile];b.family=profile.geometry;b.customId=b.CustomId(profile);
                    var distances=GrassSpeciesVisibility.Distances(s,profile);var windows=bucket.windows;
                    // Every work block references a triangle within one tile of its
                    // centroid. Bounds contain the actual geometry (not the carrier codes).
                    float tile=GrassTrianglePlacement.TileSize,pad=b.HeightMax+2*b.WidthMax+.1f;
                    var lo=new Vector3((bucket.origin.x-1)*tile-pad,analysis.bounds.min.y-Mathf.Abs(s.rootOffset)-pad,(bucket.origin.y-1)*tile-pad);
                    var hi=new Vector3((bucket.origin.x+bucket.width+1)*tile+pad,analysis.bounds.max.y+Mathf.Abs(s.rootOffset)+pad,(bucket.origin.y+bucket.height+1)*tile+pad);
                    var bounds=new Bounds((lo+hi)*.5f,hi-lo);var pivot=bounds.center;bounds.center=Vector3.zero;
                    var prototype=b.Save(new Material(shader),"triangleTemplate");
                    prototype.EnableKeyword("WG_SPECULAR");prototype.SetFloat("_Specular",1);
                    if(s.useLightVolumes)GrassLightVolumes.SpecializeMode(prototype);
                    if(s.interactiveDeformation)prototype.EnableKeyword("WG_INTERACTION");
                    if(s.inheritSurfaceNormal)prototype.EnableKeyword("WG_NORMALS");
                    if(GrassSurfaceField.UsesSurfaceColor(s))prototype.EnableKeyword("WG_SURFACE");
                    if(b.family==GrassGeometryFamily.Custom)prototype.EnableKeyword("WG_FIELD_CUSTOM");
                    else if(b.family!=GrassGeometryFamily.Ribbon)prototype.EnableKeyword("WG_PLANT");
                    sampler.lightmaps.Bind(prototype,bakedLight);
                    prototype.SetTexture("_TriRecords",records);prototype.SetTexture("_TriHeaders",headers);prototype.SetTexture("_TriWork",works);
                    prototype.SetVector("_TriGrid",new Vector4(bucket.origin.x,bucket.origin.y,bucket.width,bucket.height));
                    prototype.SetVector("_TriAtlas",new Vector4(records.width,headers.width,works.width,bucket.peak));
                    prototype.SetVector("_TriControl",new Vector4(bucket.capacity,s.rootOffset,s.clumpSize,s.clumpDensity));
                    prototype.SetVector("_FieldLattice",new Vector4(-packed.speciesOffset,seed&65535u,seed>>16,profile.heightMin));
                    prototype.SetVector("_FieldClump",new Vector4(s.clumpHeight,s.clumpOrientation,0,0));
                    prototype.SetVector("_Distances",GrassSpeciesVisibility.Uniform(distances));
                    prototype.SetFloat("_BoundsWidthMax",b.WidthMax);prototype.SetFloat("_HeightMax",profile.heightMax);
                    prototype.SetVector("_WidthRange",new Vector4(profile.widthMin,profile.widthMax,0,0));
                    prototype.SetColor("_RootColor",profile.rootColor);prototype.SetColor("_TipColor",profile.tipColor);prototype.SetFloat("_Bend",profile.bend);
                    prototype.SetFloat("_FieldWindResponse",profile.windResponse);prototype.SetColor("_FieldBloom",profile.bloomColor);
                    prototype.SetFloat("_GroundColorInfluence",s.inheritGroundColor ? .65f : 0);
                    // Tiny regions are cheaper to enumerate directly than to scan a
                    // large camera window. Each LOD still uses exactly the same rank IDs.
                    var bucketWindows=GrassTrianglePlacement.BucketWindows(bucket.width,bucket.height,windows);
                    foreach(var ring in GrassTrianglePlacement.DispatchGroups(bucketWindows,bucket.peak,bucket.capacity))
                    {
                        var window=ring[0];
                        bool direct=GrassTrianglePlacement.DirectWindow(bucket.width,bucket.height,windows.Where(w=>w.lod==window.lod));
                        long slots=ring.Sum(w=>w.Slots)*bucket.peak*(bucket.capacity>>(2*window.lod));
                        if(slots>=GrassTrianglePlacement.MaxExactIndex)throw new InvalidOperationException("Triangle camera window exceeds its candidate precision budget. Reduce density or visibility distances.");
                        totalSlots+=slots;
                        int vpb=b.VerticesPerRoot(window.lod),oldCap=MaxCarrierVertices/vpb;
                        long perTile=(long)bucket.peak*(bucket.capacity>>(2*window.lod));
                        legacyDraws+=ring.Sum(w=>(w.Slots*perTile+oldCap-1)/oldCap);logicalVertices+=slots*vpb;
                        // Tight windows may contain many strips. Concatenate their
                        // tile coordinates, not their root candidates. Single rects
                        // (including fixed local regions) still need no offset texture.
                        Texture2D map=null;
                        if(ring.Length>1)
                        {
                            string key=string.Join(";",ring.Select(w=>$"{w.x},{w.z},{w.width},{w.height}"));
                            if(!windowMaps.TryGetValue(key,out map))
                            {
                                var offsets=new Color[checked((int)ring.Sum(w=>w.Slots))];int cursor=0;
                                foreach(var w in ring)for(int z=0;z<w.height;z++)for(int x=0;x<w.width;x++)
                                    offsets[cursor++]=new Color(w.x+x,w.z+z,0,0);
                                map=b.PairTexture(offsets,"triangleWindow_"+windowMaps.Count);windowMaps.Add(key,map);
                                bytes+=(map.format==TextureFormat.RGFloat?8L:16L)*map.width*map.height;
                            }
                        }
                        int count=GrassSurfaceField.CarrierSlots(slots,vpb,VertexLimit(bucket.profile));
                        var mesh=b.SharedCarrier(window.lod,count,true);
                        for(long start=0;start<slots;start+=count)
                        {
                            var mat=b.Save(new Material(prototype),"triangleMaterial_"+index);
                            mat.enableInstancing=false;
                            mat.SetVector("_TriWindow",new Vector4(window.x,window.z,direct?-window.width:window.width,start));
                            mat.SetVector("_TriDispatch",new Vector4(map?map.width:0,slots,0,0));
                            if(map)mat.SetTexture("_TriWindowMap",map);
                            b.Renderer(group.transform,profile.name+" L"+window.lod+" / "+index++,mesh,mat,pivot,bounds.size);
                        }
                    }
                    b.pending.Remove(prototype);Object.DestroyImmediate(prototype);
                }
                progress?.Invoke("Saving generated triangle placement",.95f);
                GrassMaterialGUI.CopyLiveSettings(patch,b.pending.OfType<Material>());
                patch.Commit(b.root,b.pending,previous,(int)Math.Min(int.MaxValue,Math.Round(triangles.expectedRoots)),packed.triangleCount,(int)b.rendererCount,analysis.fingerprint);committed=true;
                patch.RememberBuildAnalysis(analysis,s);
                patch.RememberAppearance();if(!patch.SceneManaged)AssetDatabase.SaveAssetIfDirty(patch);
                Debug.Log($"Silky Grass triangles: {packed.triangleCount:N0} stored surface records / {triangles.ProfileRecordCount:N0} profile records; {triangles.workCount:N0} work blocks; ~{triangles.expectedRoots:N0} world roots (procedural); {bytes/1048576.0:F2} MiB placement atlases; {totalSlots:N0} total allocated camera slots across regions; {b.rendererCount:N0} renderers.",b.root);
                LogDispatch(b,patch,legacyDraws,logicalVertices);
                return b.root;
            }
            catch
            {
                if(committed){Debug.LogWarning("Silky Grass: triangle bake committed, but a later diagnostic failed.",b.root);return b.root;}
                Rollback(b,patch);throw;
            }
        }
        static void LogDispatch(Baker b,GrassPatch patch,long legacyDraws,long logicalVertices)
        {
            long carrierBytes=0,sharedBytes=0;
            foreach(var mesh in patch.generated.OfType<Mesh>().Distinct())
            {
                long bytes=0;
                for(int stream=0;stream<mesh.vertexBufferCount;stream++)bytes+=(long)mesh.vertexCount*mesh.GetVertexBufferStride(stream);
                for(int sub=0;sub<mesh.subMeshCount;sub++)bytes+=(long)mesh.GetIndexCount(sub)*(mesh.indexFormat==IndexFormat.UInt16?2:4);
                carrierBytes+=bytes;if(GrassCarrierCache.IsShared(mesh))sharedBytes+=bytes;
            }
            string path=AssetDatabase.GetAssetPath(patch);
            string editorSize=System.IO.File.Exists(path)?$"{new System.IO.FileInfo(path).Length/1048576.0:F2} MiB":"unavailable";
            Debug.Log($"Silky Grass dispatch: {legacyDraws:N0} equivalent 16-bit rectangle renderers -> {b.rendererCount:N0} current renderers; {logicalVertices:N0} logical -> {b.submittedSlots:N0} allocated vertices before culling, {b.carrierVertices:N0} unique carrier vertices. This is not a measured frame batch count.",b.root);
            Debug.Log($"Silky Grass storage: {carrierBytes/1048576.0:F2} MiB current carrier vertex/index payload ({sharedBytes/1048576.0:F2} MiB project-shared, {b.sharedCarrierHits} reused / {b.sharedCarrierCreated} new shared meshes); editor asset {editorSize}; {patch.retired?.Count(o=>o!=null)??0} retired subassets pending safe cleanup. Editor asset size is not the VRChat bundle size.",b.root);
        }
        static void Rollback(Baker b,GrassPatch patch)
        {
            if(b.root)Object.DestroyImmediate(b.root);
            var retained=new HashSet<Object>(patch.AllGenerated);
            foreach(var o in b.pending)if(o && !retained.Contains(o))
            {
                string objectPath=AssetDatabase.GetAssetPath(o),patchPath=AssetDatabase.GetAssetPath(patch);
                if(!string.IsNullOrEmpty(patchPath) && objectPath==patchPath && o!=patch && !AssetDatabase.IsMainAsset(o))Object.DestroyImmediate(o,true);
                else if(string.IsNullOrEmpty(objectPath) && !EditorUtility.IsPersistent(o))Object.DestroyImmediate(o);
                else Debug.LogWarning("Silky Grass: unexpected persistent object retained during rollback: "+o.name,patch);
            }
            AssetDatabase.SaveAssets();
        }
    }
}
