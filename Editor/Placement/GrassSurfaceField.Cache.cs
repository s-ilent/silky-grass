using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace SilkyGrass.Editor
{
    internal sealed partial class GrassSurfaceField
    {
        // Immutable packed data for a later dispatch-only rebuild. Stored with
        // the owning bake generation, not in the rendered hierarchy. Preserve
        // compact tile IDs and paint rectangles, not the CPU raster or pixels.
        [Serializable] internal sealed class PackedCache
        {
            public string recipe,fingerprint,environment;
            public Material prototype;
            public Object[] assets;
            public float[] maxShare;
            public int occupied;
            public double expectedRoots;
            public long baseBytes,lightmapBytes,paintBytes;
            public double area;
            public float minUp;
            public Bounds bounds;
            public int[] tiles;
            public Vector2Int mapSize,atlasSize;
            [Serializable] public struct PaintEntry
            {
                public int profile;
                public Texture2D texture;
                public Vector4 rect;
                public float initial;
            }
            public PaintEntry[] paint;
            internal SparseLayout Sparse()
            {
                if(tiles==null || tiles.Length==0)return null;
                var map=new ushort[checked(mapSize.x*mapSize.y)];
                for(int i=0;i<tiles.Length;i++)map[tiles[i]]=(ushort)(i+1);
                return new SparseLayout{map=map,mapWidth=mapSize.x,mapHeight=mapSize.y,width=atlasSize.x,height=atlasSize.y,columns=atlasSize.x/SparseTile};
            }
            internal Dictionary<int,(Texture2D texture,Vector4 rect,float initial)> Paint()
                => (paint??Array.Empty<PaintEntry>()).ToDictionary(p=>p.profile,p=>(p.texture,p.rect,p.initial));
            public Vector4 grid,height;
            public Vector2Int size;
            internal static string EnvironmentKey=>"field-packed-1/"+
                (UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.silent.silky-grass/package.json")?.version??"embedded")+"/"+
                Application.unityVersion+"/"+EditorUserBuildSettings.activeBuildTarget+"/"+SystemInfo.graphicsDeviceType;
            internal bool CanVerify(GrassPatch patch,GameObject previous)
                => previous && patch.OutputIsCurrent(previous) && patch.bakedRecipe!=patch.Recipe &&
                    recipe==patch.FieldPlacementRecipe && environment==EnvironmentKey && area>0 && minUp>0 && prototype;
            internal void RestoreAnalysis(GrassSourceAnalysis analysis)
            {
                analysis.area=area;analysis.minUp=minUp;analysis.bounds=bounds;analysis.hasBounds=true;
            }
            internal bool Matches(GrassPatch patch,GrassSourceAnalysis analysis,Plan plan,Shader shader,int profiles)
            {
                if(recipe!=patch.FieldPlacementRecipe || fingerprint!=analysis.fingerprint || environment!=EnvironmentKey ||
                    !prototype || prototype.shader!=shader || maxShare==null || maxShare.Length!=profiles || occupied<=0 ||
                    assets==null || !assets.Contains(prototype) || !prototype.GetTexture("_FieldGeom"))return false;
                if(grid!=new Vector4(plan.origin.x,plan.origin.y,plan.resolution,1/plan.resolution) ||
                    height!=new Vector4(plan.baseY,plan.rangeY,plan.gradient,0) || size!=new Vector2Int(plan.width,plan.height))return false;
                var current=new HashSet<Object>(patch.generated??Array.Empty<Object>());
                string path=AssetDatabase.GetAssetPath(patch);
                if(!assets.All(o=>o && current.Contains(o) && AssetDatabase.IsSubAsset(o) && AssetDatabase.GetAssetPath(o)==path))return false;
                if(prototype.IsKeywordEnabled("WG_FIELD_SPARSE"))
                {
                    if(tiles==null || tiles.Length==0 || tiles.Length>ushort.MaxValue || mapSize.x<=0 || mapSize.y<=0 ||
                        atlasSize.x<=0 || atlasSize.y<=0 || tiles.Any(i=>i<0 || i>=(long)mapSize.x*mapSize.y) ||
                        !prototype.GetTexture("_FieldTileMap"))return false;
                }
                else if(tiles!=null && tiles.Length!=0)return false;
                return (paint??Array.Empty<PaintEntry>()).All(p=>p.profile>=0 && p.profile<profiles && p.texture && assets.Contains(p.texture));
            }
        }
        internal PackedCache CapturePacked(GrassPatch patch,GrassSourceAnalysis analysis,Material prototype,List<Object> assets)
        {
            int[] tiles=null;
            if(Sparse!=null)
            {
                tiles=new int[Sparse.map.Count(i=>i!=0)];
                for(int i=0;i<Sparse.map.Length;i++)if(Sparse.map[i]!=0)tiles[Sparse.map[i]-1]=i;
            }
            return new PackedCache{recipe=patch.FieldPlacementRecipe,fingerprint=analysis.fingerprint,environment=PackedCache.EnvironmentKey,
                prototype=prototype,assets=assets.ToArray(),maxShare=(float[])maxShare.Clone(),occupied=occupied,expectedRoots=expectedRoots,
                baseBytes=BaseTextureBytes,lightmapBytes=LightmapBytes,paintBytes=PaintBytes,area=analysis.area,minUp=analysis.minUp,bounds=analysis.bounds,
                tiles=tiles,mapSize=Sparse==null?Vector2Int.zero:new Vector2Int(Sparse.mapWidth,Sparse.mapHeight),
                atlasSize=Sparse==null?Vector2Int.zero:new Vector2Int(Sparse.width,Sparse.height),
                paint=paintTextures.Select(p=>new PackedCache.PaintEntry{profile=p.Key,texture=p.Value.texture,rect=p.Value.rect,initial=p.Value.initial}).ToArray(),grid=new Vector4(plan.origin.x,plan.origin.y,plan.resolution,1/plan.resolution),
                height=new Vector4(plan.baseY,plan.rangeY,plan.gradient,0),size=new Vector2Int(plan.width,plan.height)};
        }
    }
}
