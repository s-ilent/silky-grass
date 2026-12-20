using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace WorldGrass.Editor
{
    [Serializable]
    public sealed class GrassSettings
    {
        public float density = 64, tileSize = 4, heightMin = .15f, heightMax = .40f;
        public float widthMin = .022f, widthMax = .045f, maxSlope = 45;
        public float verticalSlice = 4, rootOffset = -.005f;
        public int capacity = 1024, seed = 1978, maxBlades = 3000000;
        public string materialFilter = "";
        public Color rootColor = new Color(.18f, .27f, .07f), tipColor = new Color(.53f, .64f, .22f);
        public float nearLOD = .22f, midLOD = .09f, farLOD = .04f;
        public bool castShadows = false;
    }

    // Pure editor pipeline. Generated scene objects contain only built-in Unity components.
    public static class WorldGrassBaker
    {
        const int RegionSize = 16;
        const float MaxWind = 1.0f; // shader's maximum lateral displacement in blade heights
        const string BaseFolder = "Assets/GeneratedGrass";
        struct Blade { public Vector3 p; public float h; }
        sealed class Tile { public Vector3Int key; public List<Blade> blades; }

        public static GameObject Bake(IEnumerable<MeshFilter> sources, GrassSettings s)
        {
            Validate(s);
            var shader = Shader.Find("World Grass/Opaque Instanced");
            if (!shader) throw new InvalidOperationException("World Grass shader was not found.");
            if (!SystemInfo.SupportsTextureFormat(TextureFormat.RGBAHalf))
                throw new InvalidOperationException("The editor GPU does not support RGBAHalf placement textures.");
            var filters = sources.Where(f => f && f.sharedMesh && f.GetComponent<MeshRenderer>() && !f.GetComponent<MeshRenderer>().sharedMaterials.Any(m => m && m.shader == shader))
                .Distinct().OrderBy(f => HierarchyKey(f.transform), StringComparer.Ordinal).ToArray();
            if (filters.Length == 0) throw new InvalidOperationException("Select ground MeshRenderer objects or their parents.");
            if (filters.Any(f => f.gameObject.scene != UnityEngine.SceneManagement.SceneManager.GetActiveScene()))
                throw new InvalidOperationException("All sources must belong to the active scene.");
            var rng = new System.Random(s.seed);
            int total = 0;
            var tiles = new Dictionary<Vector3Int, List<Blade>>();
            foreach (var f in filters) Scatter(f, s, rng, tiles, ref total);
            if (total == 0) throw new InvalidOperationException("No blades generated. Check selected surfaces, material filter and slope.");
            // Shuffle so all LODs use an unbiased, nested subset even when triangles were traversed in strips.
            foreach (var list in tiles.OrderBy(p => p.Key.x).ThenBy(p => p.Key.y).ThenBy(p => p.Key.z).Select(p => p.Value))
                for (int i = list.Count - 1; i > 0; --i) { int j = rng.Next(i + 1); var b = list[i]; list[i] = list[j]; list[j] = b; }

            if (!AssetDatabase.IsValidFolder(BaseFolder)) AssetDatabase.CreateFolder("Assets", "GeneratedGrass");
            string folder = AssetDatabase.GenerateUniqueAssetPath(BaseFolder + "/GrassBake");
            AssetDatabase.CreateFolder(BaseFolder, folder.Substring(BaseFolder.Length + 1));
            GameObject root = null;
            int patches = 0, atlases = 0; long allocatedSlots = 0;
            try
            {
                root = new GameObject("World Grass (baked)");
                var templates = new Dictionary<int, Mesh[]>();
                var regions = tiles.Select(p => new Tile { key = p.Key, blades = p.Value })
                    .GroupBy(t => new Vector3Int(FloorDiv(t.key.x,RegionSize),t.key.y,FloorDiv(t.key.z,RegionSize)))
                    .OrderBy(g=>g.Key.x).ThenBy(g=>g.Key.y).ThenBy(g=>g.Key.z);
                foreach (var region in regions)
                {
                    var ordered = region.OrderBy(t=>t.key.x).ThenBy(t=>t.key.z).ToArray();
                    int pages = ordered.Max(t => (t.blades.Count + s.capacity - 1) / s.capacity);
                    for (int page=0;page<pages;page++)
                    {
                        var active = ordered.Where(t => t.blades.Count > page*s.capacity);
                        foreach (var bucket in active.GroupBy(t => Bucket(Mathf.Min(s.capacity,t.blades.Count-page*s.capacity),s.capacity)).OrderBy(g=>g.Key))
                        {
                            int capacity = bucket.Key;
                            var rows = bucket.ToArray();
                            if (!templates.TryGetValue(capacity,out var meshes))
                            {
                                meshes = new[] { Template(capacity,3,1,s), Template(capacity/2,2,2,s), Template(capacity/4,1,4,s) };
                                for(int i=0;i<3;i++) AssetDatabase.CreateAsset(meshes[i],folder+"/Template_"+capacity+"_LOD"+i+".asset");
                                templates.Add(capacity,meshes);
                            }
                            var placement = new Texture2D(capacity, rows.Length, TextureFormat.RGBAHalf, false, true);
                            placement.name = "Blade placements"; placement.filterMode = FilterMode.Point; placement.wrapMode = TextureWrapMode.Clamp;
                            var lookup = new Texture2D(RegionSize,RegionSize,TextureFormat.RGBA32,false,true);
                            lookup.name = "Cell row lookup"; lookup.filterMode = FilterMode.Point; lookup.wrapMode = TextureWrapMode.Clamp;
                            var records = new ushort[capacity * rows.Length * 4];
                            var indices = new Color32[RegionSize*RegionSize];
                            Vector2 origin = new Vector2(region.Key.x*RegionSize*s.tileSize,region.Key.z*RegionSize*s.tileSize);
                            for (int row=0;row<rows.Length;row++)
                            {
                                var tile = rows[row];
                                int x=tile.key.x-region.Key.x*RegionSize, z=tile.key.z-region.Key.z*RegionSize;
                                indices[z*RegionSize+x] = new Color32((byte)row,0,0,255);
                                Vector3 pivot = Pivot(tile.key,s);
                                int count = Mathf.Min(s.capacity,tile.blades.Count-page*s.capacity);
                                for (int j=0;j<count;j++)
                                {
                                    var b=tile.blades[page*s.capacity+j]; Vector3 p=b.p-pivot;
                                    int offset=(row*capacity+j)*4;
                                    records[offset]=Mathf.FloatToHalf(p.x); records[offset+1]=Mathf.FloatToHalf(p.y);
                                    records[offset+2]=Mathf.FloatToHalf(p.z); records[offset+3]=Mathf.FloatToHalf(b.h);
                                }
                            }
                            placement.SetPixelData(records,0); placement.Apply(false,false);
                            lookup.SetPixels32(indices); lookup.Apply(false,false);
                            string prefix=folder+"/Region_"+atlases.ToString("D4");
                            AssetDatabase.CreateAsset(placement,prefix+"_placements.asset");
                            AssetDatabase.CreateAsset(lookup,prefix+"_lookup.asset");
                            var mat=new Material(shader) { name="Grass region "+atlases, enableInstancing=true };
                            mat.SetTexture("_Placement",placement); mat.SetTexture("_CellLookup",lookup);
                            mat.SetVector("_Grid",new Vector4(origin.x,origin.y,1/s.tileSize,1f/RegionSize));
                            mat.SetColor("_RootColor",s.rootColor); mat.SetColor("_TipColor",s.tipColor);
                            mat.SetVector("_WidthRange",new Vector4(s.widthMin,s.widthMax,0,0));
                            mat.SetFloat("_MaxWidth",s.widthMax);
                            AssetDatabase.CreateAsset(mat,prefix+".mat");
                            var group=new GameObject("Region "+region.Key+" page "+page+" cap "+capacity); group.transform.SetParent(root.transform,false);
                            foreach (var tile in rows)
                            {
                                var go=new GameObject("Patch "+tile.key); go.transform.SetParent(group.transform,false); go.transform.position=Pivot(tile.key,s);
                                var lodGroup=go.AddComponent<LODGroup>(); var lods=new LOD[3];
                                for(int i=0;i<3;i++)
                                {
                                    var child=new GameObject("LOD "+i); child.transform.SetParent(go.transform,false);
                                    child.AddComponent<MeshFilter>().sharedMesh=meshes[i];
                                    var renderer=child.AddComponent<MeshRenderer>(); renderer.sharedMaterial=mat;
                                    renderer.shadowCastingMode=s.castShadows && i==0 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                                    renderer.receiveShadows=true; renderer.lightProbeUsage=LightProbeUsage.Off; renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
                                    renderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
                                    GameObjectUtility.SetStaticEditorFlags(child,0);
                                    lods[i]=new LOD(i==0?s.nearLOD:i==1?s.midLOD:s.farLOD,new Renderer[]{renderer});
                                }
                                lodGroup.fadeMode=LODFadeMode.None; lodGroup.SetLODs(lods);
                                float avgY=0; int n=Mathf.Min(s.capacity,tile.blades.Count-page*s.capacity);
                                for(int j=0;j<n;j++) avgY+=tile.blades[page*s.capacity+j].p.y;
                                lodGroup.localReferencePoint=new Vector3(0,avgY/n-go.transform.position.y+s.heightMax*.5f,0); lodGroup.size=s.tileSize;
                                patches++;
                            }
                            atlases++; allocatedSlots+=(long)capacity*rows.Length;
                        }
                    }
                }
                Undo.RegisterCreatedObjectUndo(root,"Bake World Grass");
                EditorSceneManager.MarkSceneDirty(root.scene); AssetDatabase.SaveAssets();
                Selection.activeGameObject=root;
                Debug.Log($"World Grass: {total:N0} blades, {patches:N0} patches, {atlases:N0} atlases, {allocatedSlots*8/1048576.0:F2} MiB placement data, assets: {folder}",root);
                return root;
            }
            catch { if(root) Object.DestroyImmediate(root); AssetDatabase.DeleteAsset(folder); throw; }
        }

        static string HierarchyKey(Transform t) => t.parent ? HierarchyKey(t.parent)+"/"+t.GetSiblingIndex().ToString("D8") : t.GetSiblingIndex().ToString("D8");
        static int Bucket(int count,int limit) => Mathf.Min(limit,Mathf.Max(4,Mathf.NextPowerOfTwo(count)));
        static int FloorDiv(int x,int d) => (int)Math.Floor((double)x/d);
        static Vector3 Pivot(Vector3Int k,GrassSettings s) => new Vector3((k.x+.5f)*s.tileSize,(k.y+.5f)*s.verticalSlice,(k.z+.5f)*s.tileSize);
        static float Rand(System.Random r) => (float)r.NextDouble();
        static void Validate(GrassSettings s)
        {
            if(s==null || !(s.density>0 && s.tileSize>=.25f && s.tileSize<=32 && s.verticalSlice>=.25f && s.verticalSlice<=32 && s.heightMin>=.01f && s.heightMax>=s.heightMin && s.heightMax<=4 && s.widthMin>0 && s.widthMax>=s.widthMin && s.widthMax<=1 && s.maxSlope>=0 && s.maxSlope<=89 && Mathf.Abs(s.rootOffset)<=1 && s.maxBlades>0 && s.capacity>=64 && s.capacity<=1024 && (s.capacity & (s.capacity-1))==0 && s.nearLOD<1 && s.nearLOD>s.midLOD && s.midLOD>s.farLOD && s.farLOD>0))
                throw new ArgumentException("Invalid grass settings (check positive ranges, power-of-two capacity 64–1024, and descending LOD thresholds below 1).");
        }
        static void Scatter(MeshFilter f,GrassSettings s,System.Random rng,Dictionary<Vector3Int,List<Blade>> tiles,ref int total)
        {
            var mesh=f.sharedMesh; var vertices=mesh.vertices; var matrix=f.transform.localToWorldMatrix;
            for(int i=0;i<vertices.Length;i++) vertices[i]=matrix.MultiplyPoint3x4(vertices[i]);
            var materials=f.GetComponent<MeshRenderer>().sharedMaterials;
            var tokens=(s.materialFilter??"").Split(',').Select(x=>x.Trim()).Where(x=>x.Length>0).ToArray();
            float slope=Mathf.Cos(s.maxSlope*Mathf.Deg2Rad);
            bool flipped=matrix.determinant<0;
            for(int sm=0;sm<mesh.subMeshCount;sm++)
            {
                if(mesh.GetTopology(sm)!=MeshTopology.Triangles) continue;
                if(tokens.Length>0 && (sm>=materials.Length || !materials[sm] || !tokens.Any(t=>materials[sm].name.IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0))) continue;
                int[] idx=mesh.GetTriangles(sm);
                for(int i=0;i<idx.Length;i+=3)
                {
                    Vector3 a=vertices[idx[i]], b=vertices[idx[i+1]], c=vertices[idx[i+2]];
                    Vector3 cross=Vector3.Cross(b-a,c-a); float mag=cross.magnitude;
                    if(!(mag>1e-8f) || (flipped?-cross.y:cross.y)<slope*mag) continue;
                    double expected=(double)mag*.5*s.density;
                    if(expected>int.MaxValue-1 || expected>s.maxBlades-total+1.0) throw new InvalidOperationException("Blade budget exceeded. Reduce density or increase Max Blades.");
                    int n=(int)expected; if(rng.NextDouble()<expected-n)n++;
                    if(n>s.maxBlades-total) throw new InvalidOperationException("Blade budget exceeded. Reduce density or increase Max Blades.");
                    for(int j=0;j<n;j++)
                    {
                        float u=Rand(rng),v=Rand(rng); if(u+v>1){u=1-u;v=1-v;}
                        Vector3 p=a+(b-a)*u+(c-a)*v; p.y+=s.rootOffset;
                        var key=new Vector3Int(Mathf.FloorToInt(p.x/s.tileSize),Mathf.FloorToInt(p.y/s.verticalSlice),Mathf.FloorToInt(p.z/s.tileSize));
                        if(!tiles.TryGetValue(key,out var list)) tiles.Add(key,list=new List<Blade>());
                        list.Add(new Blade {p=p,h=Mathf.Lerp(s.heightMin,s.heightMax,Rand(rng))}); total++;
                    }
                }
            }
        }
        static Mesh Template(int count,int segments,int slotStride,GrassSettings s)
        {
            int stride=segments*2+1; var verts=new Vector3[count*stride]; var uv=new Vector2[verts.Length];
            var indices=new int[count*(segments*2-1)*3]; int k=0;
            for(int blade=0;blade<count;blade++)
            {
                int start=blade*stride;
                for(int j=0;j<segments;j++)
                {
                    float t=(float)j/segments;
                    for(int side=0;side<2;side++){int id=start+j*2+side; verts[id]=new Vector3(side==0?-1:1,t,0); uv[id]=new Vector2(blade*slotStride,t);}
                    if(j<segments-1){int a=start+j*2; indices[k++]=a;indices[k++]=a+2;indices[k++]=a+1;indices[k++]=a+1;indices[k++]=a+2;indices[k++]=a+3;}
                }
                int tip=start+stride-1; verts[tip]=Vector3.up; uv[tip]=new Vector2(blade*slotStride,1);
                indices[k++]=tip-2;indices[k++]=tip;indices[k++]=tip-1;
            }
            var mesh=new Mesh {name=$"Grass template {count} x {segments}"}; mesh.vertices=verts;mesh.uv=uv;mesh.triangles=indices;
            mesh.normals=Enumerable.Repeat(Vector3.forward,verts.Length).ToArray();
            float lateral=s.heightMax*MaxWind+s.widthMax*.5f+.02f;
            mesh.bounds=new Bounds(new Vector3(0,s.heightMax*.5f,0),new Vector3(s.tileSize+2*lateral,s.verticalSlice+s.heightMax+.04f,s.tileSize+2*lateral));
            return mesh;
        }
    }

    public sealed class WorldGrassWindow : EditorWindow
    {
        [SerializeField] GrassSettings settings=new GrassSettings();
        Vector2 scroll;
        [MenuItem("Tools/World Grass/Bake Selected Surfaces")]
        static void Open()=>GetWindow<WorldGrassWindow>("World Grass");
        void OnGUI()
        {
            var so=new SerializedObject(this); so.Update(); scroll=EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.HelpBox("Select ground mesh objects or parents. Filter submeshes by material name if needed. Output is scene objects + assets under Assets/GeneratedGrass; no Udon. Keep the generated root fixed in world space.",MessageType.Info);
            EditorGUILayout.PropertyField(so.FindProperty("settings"),true); so.ApplyModifiedProperties();
            if(GUILayout.Button("Bake selected surfaces"))
            {
                try { WorldGrassBaker.Bake(Selection.gameObjects.Where(g=>g.scene.IsValid()).SelectMany(g=>g.GetComponentsInChildren<MeshFilter>(false)),settings); }
                catch(Exception e){Debug.LogException(e);EditorUtility.DisplayDialog("World Grass",e.Message,"OK");}
            }
            EditorGUILayout.EndScrollView();
        }
    }
}
