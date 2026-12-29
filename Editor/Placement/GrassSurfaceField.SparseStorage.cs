using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Object=UnityEngine.Object;

namespace SilkyGrass.Editor
{
    internal sealed partial class GrassSurfaceField
    {
        // Sparse storage changes addresses only. The original grid still owns
        // placement, paint, affine lightmaps and deterministic lattice IDs.
        internal const int SparseTile=16;
        internal sealed class SparseLayout
        {
            internal int mapWidth,mapHeight,width,height,columns;
            internal ushort[] map;
            internal static SparseLayout Choose(int width,int height,ushort[] geom,int limit)
            {
                int mw=(width+SparseTile-1)/SparseTile,mh=(height+SparseTile-1)/SparseTile;
                if(mw>limit || mh>limit || limit<SparseTile)return null;
                var map=new ushort[checked(mw*mh)];int count=0;
                for(int y=0;y<height;y++)for(int x=0;x<width;x++)
                {
                    if((geom[(y*width+x)*4+3]&255)==0)continue;
                    int i=(y/SparseTile)*mw+x/SparseTile;
                    if(map[i]!=0)continue;
                    if(count==ushort.MaxValue)return null;
                    map[i]=(ushort)++count;
                }
                return FromMap(width,height,limit,map,mw,mh,count);
            }
            internal static SparseLayout FromMap(int width,int height,int limit,ushort[] map,int mw,int mh,int count)
            {
                if(count==0 || count>ushort.MaxValue || mw>limit || mh>limit || limit<SparseTile)return null;
                // Pack whole 16x16 tiles so BC blocks never cross a tile boundary.
                int cap=limit/SparseTile;
                int cols=Mathf.NextPowerOfTwo(Mathf.CeilToInt(Mathf.Sqrt(count)));
                while(cols>cap)cols>>=1;
                int rows=(count+cols-1)/cols;
                if(rows>cap)return null;
                int w=cols*SparseTile,h=rows*SparseTile;
                // Demand >=50% saving even with a minimum four-byte geometry
                // texture. Avoid adding an indirection for largely dense fields.
                if((long)w*h*4+2L*map.Length>2L*width*height)return null;
                return new SparseLayout{mapWidth=mw,mapHeight=mh,width=w,height=h,columns=cols,map=map};
            }
            internal Func<int,int> LogicalIndex(int logicalWidth)
            {
                var inverse=new int[checked(columns*(height/SparseTile))];
                for(int i=0;i<map.Length;i++)if(map[i]!=0)inverse[map[i]-1]=i;
                return index=>{
                    int x=index%width,z=index/width;
                    int source=inverse[(z/SparseTile)*columns+x/SparseTile];
                    return (source/mapWidth*SparseTile+(z&(SparseTile-1)))*logicalWidth+source%mapWidth*SparseTile+(x&(SparseTile-1));
                };
            }
            internal T[] Pack<T>(T[] source,int sourceWidth,int sourceHeight,int stride)
            {
                if(source==null)return null;
                var packed=new T[checked(width*height*stride)];
                for(int i=0;i<map.Length;i++)
                {
                    if(map[i]==0)continue;
                    int tile=map[i]-1,sx=i%mapWidth*SparseTile,sy=i/mapWidth*SparseTile;
                    int dx=tile%columns*SparseTile,dy=tile/columns*SparseTile;
                    int w=Math.Min(SparseTile,sourceWidth-sx),h=Math.Min(SparseTile,sourceHeight-sy);
                    for(int y=0;y<h;y++)Array.Copy(source,((sy+y)*sourceWidth+sx)*stride,packed,((dy+y)*width+dx)*stride,w*stride);
                }
                return packed;
            }
        }
        // CPU staging has the same logical grid as the shader, but allocates
        // payload only on the first accepted sample in a tile. No sparse staging
        // for tiny fields or platforms without the exact tile-map format.
        // If even a perfectly packed atlas cannot save half the geometry, switch
        // once to dense storage; the existing texture policy would do so anyway.
        internal sealed class RasterStorage
        {
            internal sealed class Tile
            {
                internal readonly ushort[] geometry;
                internal readonly Color32[] attributes,colors,mixtures;
                internal Color[] light;
                internal int firstLogical=int.MaxValue;
                internal Tile(int count,bool colors,bool mixtures)
                {
                    geometry=new ushort[checked(count*4)];attributes=new Color32[count];
                    if(colors)this.colors=new Color32[count];if(mixtures)this.mixtures=new Color32[count];
                }
                internal void SetLight(int i,Color value)
                {
                    if(value.a<=0)return;
                    if(light==null)light=new Color[attributes.Length];light[i]=value;
                }
            }
            readonly int width,height,mapWidth,mapHeight;
            readonly bool colors,mixtures;
            Tile[] tiles;
            Tile dense;
            int tileCount,lightCells;
            bool promoted;
            internal bool HasLight {get;private set;}
            internal long AllocatedCells=>dense!=null?(long)width*height:(long)tileCount*SparseTile*SparseTile;
            internal long PayloadBytes=>AllocatedCells*(12+(colors?4:0)+(mixtures?4:0))+16L*lightCells;
            internal RasterStorage(int width,int height,bool colors,bool mixtures,bool tiled)
            {
                this.width=width;this.height=height;this.colors=colors;this.mixtures=mixtures;
                mapWidth=(width+SparseTile-1)/SparseTile;mapHeight=(height+SparseTile-1)/SparseTile;
                if(tiled)tiles=new Tile[checked(mapWidth*mapHeight)];else dense=NewDense();
            }
            Tile NewDense()=>new Tile(checked(width*height),colors,mixtures);
            // All stored samples have nonzero coverage. The caller checks for
            // overlap after retrieving the same cell, preserving first-writer order.
            internal Tile Cell(int x,int z,out int index)
            {
                if(dense!=null){index=z*width+x;return dense;}
                int t=(z/SparseTile)*mapWidth+x/SparseTile;
                var tile=tiles[t];
                if(tile==null)
                {
                    if((tileCount+1L)*SparseTile*SparseTile*2>(long)width*height || tileCount==ushort.MaxValue)
                    {
                        Promote();index=z*width+x;return dense;
                    }
                    tiles[t]=tile=new Tile(SparseTile*SparseTile,colors,mixtures);tileCount++;
                }
                tile.firstLogical=Math.Min(tile.firstLogical,z*width+x);
                index=(z&(SparseTile-1))*SparseTile+(x&(SparseTile-1));return tile;
            }
            internal void SetLight(Tile tile,int index,Color value)
            {
                if(value.a<=0)return;
                if(tile.light==null)lightCells+=tile.attributes.Length;
                tile.SetLight(index,value);HasLight=true;
            }
            void Promote()
            {
                dense=NewDense();if(HasLight)dense.light=new Color[checked(width*height)];
                for(int t=0;t<tiles.Length;t++)
                {
                    var tile=tiles[t];if(tile==null)continue;
                    int x=t%mapWidth*SparseTile,z=t/mapWidth*SparseTile;
                    CopyRows(tile,dense,0,0,SparseTile,x,z,width,Math.Min(SparseTile,width-x),Math.Min(SparseTile,height-z));
                    tiles[t]=null;
                }
                tiles=null;promoted=true;lightCells=HasLight?checked(width*height):0;
            }
            static void CopyRows(Tile source,Tile destination,int sx,int sz,int sourceStride,int dx,int dz,int destinationStride,int w,int h)
            {
                for(int row=0;row<h;row++)
                {
                    int from=(sz+row)*sourceStride+sx,to=(dz+row)*destinationStride+dx;
                    Array.Copy(source.geometry,from*4,destination.geometry,to*4,w*4);
                    Array.Copy(source.attributes,from,destination.attributes,to,w);
                    if(source.colors!=null)Array.Copy(source.colors,from,destination.colors,to,w);
                    if(source.mixtures!=null)Array.Copy(source.mixtures,from,destination.mixtures,to,w);
                    if(source.light!=null)Array.Copy(source.light,from,destination.light,to,w);
                }
            }
            internal SparseLayout Choose(int occupied,int limit,bool supported)
            {
                if(promoted || !supported || occupied*2L>(long)width*height)return null;
                if(dense!=null)return SparseLayout.Choose(width,height,dense.geometry,limit);
                var map=new ushort[tiles.Length];int count=0;
                // Preview.51 assigned IDs in order of the first occupied logical
                // cell in each tile (not tile-row order). Preserve that exactly.
                var order=new List<int>(tileCount);
                for(int t=0;t<tiles.Length;t++)if(tiles[t]!=null)order.Add(t);
                order.Sort((a,b)=>tiles[a].firstLogical.CompareTo(tiles[b].firstLogical));
                foreach(int t in order)map[t]=(ushort)++count;
                return SparseLayout.FromMap(width,height,limit,map,mapWidth,mapHeight,count);
            }
            internal Tile Pack(SparseLayout layout)
            {
                if(dense!=null)
                {
                    if(layout==null){var result=dense;dense=null;return result;}
                    var packed=new Tile(checked(layout.width*layout.height),colors,mixtures);
                    // A dense staging hint can still qualify for sparse GPU storage.
                    // Copy directly from dense rows, avoiding a second staging set.
                    if(HasLight)packed.light=new Color[packed.attributes.Length];
                    for(int t=0;t<layout.map.Length;t++)
                    {
                        if(layout.map[t]==0)continue;
                        int id=layout.map[t]-1,sx=t%mapWidth*SparseTile,sz=t/mapWidth*SparseTile;
                        int dx=id%layout.columns*SparseTile,dz=id/layout.columns*SparseTile;
                        int w=Math.Min(SparseTile,width-sx),h=Math.Min(SparseTile,height-sz);
                        CopyRows(dense,packed,sx,sz,width,dx,dz,layout.width,w,h);
                    }
                    dense=null;return packed;
                }
                if(layout==null){Promote();var result=dense;dense=null;return result;}
                var atlas=new Tile(checked(layout.width*layout.height),colors,mixtures);
                if(HasLight)atlas.light=new Color[atlas.attributes.Length];
                for(int t=0;t<tiles.Length;t++)
                {
                    var tile=tiles[t];if(tile==null)continue;
                    int id=layout.map[t]-1,x=id%layout.columns*SparseTile,z=id/layout.columns*SparseTile;
                    int w=Math.Min(SparseTile,width-t%mapWidth*SparseTile),h=Math.Min(SparseTile,height-t/mapWidth*SparseTile);
                    CopyRows(tile,atlas,0,0,SparseTile,x,z,layout.width,w,h);tiles[t]=null;
                }
                tiles=null;return atlas;
            }
        }
        internal long RasterCells {get;private set;}
        internal long RasterPayloadBytes {get;private set;}
        SparseLayout sparse;
        internal SparseLayout Sparse=>sparse;
        Texture2D sparseMap;
        internal long StorageSamples=>sparse==null?plan.Samples:(long)sparse.width*sparse.height;
        internal void BindStorage(Material m,Texture2D[] textures)
        {
            if(sparse!=null)
            {
                m.EnableKeyword("WG_FIELD_SPARSE");m.SetTexture("_FieldTileMap",sparseMap);
                m.SetFloat("_FieldTileShift",Mathf.RoundToInt(Mathf.Log(sparse.columns,2)));
            }
            m.SetTexture("_FieldGeom",textures[0]);m.SetTexture("_FieldAttr",textures[1]);
            if(Planar)
            {
                m.EnableKeyword(UniformAttributes?"WG_FIELD_PLANAR_UNIFORM":"WG_FIELD_PLANAR");
                m.SetVector("_FieldPlane",new Vector4(plane.x,plane.y,0,0));
                if(UniformAttributes)m.SetVector("_FieldUniformAttr",uniformAttr);
            }
            if(textures[6])
            {
                m.EnableKeyword("WG_FIELD_GRADIENT_BC5");
                m.SetTexture("_FieldGradient",textures[6]);m.SetVector("_FieldGradientRange",gradientRange);
            }
            if(constantNormal || compressedNormal)
            {
                m.EnableKeyword(constantNormal?"WG_FIELD_NORMAL_CONSTANT":"WG_FIELD_NORMAL_BC5");
                m.SetVector("_FieldAttributePair",new Vector4(attributePair.x,attributePair.y,0,0));
            }
            if(UniformColor)
            {
                m.EnableKeyword("WG_FIELD_CONSTANT_COLOR");m.SetVector("_FieldUniformColor",uniformColor);
            }
            else if(textures[2]){m.EnableKeyword("WG_SURFACE");m.SetTexture("_FieldColor",textures[2]);}
        }
    }
}
