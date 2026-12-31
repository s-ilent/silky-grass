using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SilkyGrass.Editor
{
    // Editor-only placement controls. Neither masks nor exclusion objects are sampled by the renderer.
    internal sealed class GrassPlacementMask
    {
        internal struct Box
        {
            internal Matrix4x4 worldToLocal;
            internal Vector3 center, size;
            internal bool Contains(Vector3 world)
            {
                var d=worldToLocal.MultiplyPoint3x4(world)-center;
                return Mathf.Abs(d.x)<=size.x*.5f && Mathf.Abs(d.y)<=size.y*.5f && Mathf.Abs(d.z)<=size.z*.5f;
            }
        }
        readonly GrassSettings settings;
        readonly GrassSurfaceSampler.Image image;
        readonly Box[] boxes;
        readonly GrassPaintMask paint;
        readonly Dictionary<GrassSpecies,GrassPaintMask> speciesPaint=new Dictionary<GrassSpecies,GrassPaintMask>();
        internal static bool HasSpeciesPaint(GrassSpecies p)=>p!=null && (p.paintFromEmpty || (p.paintStamps?.Length??0)>0);
        internal static bool HasSpeciesPaint(GrassSettings s)=>s.defaultSpeciesPaintFromEmpty || (s.defaultSpeciesPaintStamps?.Length??0)>0 || (s.species??Array.Empty<GrassSpecies>()).Any(HasSpeciesPaint);
        internal float SpeciesDensity(GrassSpecies p,Vector3 point)
        {
            if(!HasSpeciesPaint(p))return 1;
            return SpeciesMask(p).Density(point);
        }
        GrassPaintMask SpeciesMask(GrassSpecies p)
        {
            if(!speciesPaint.TryGetValue(p,out var mask))speciesPaint.Add(p,mask=new GrassPaintMask(p.paintFromEmpty,p.paintStamps));
            return mask;
        }
        internal float SpeciesDetail(GrassSpecies[] profiles,Vector3 a,Vector3 b,Vector3 c,float detail)
        {
            var lo=Vector3.Min(a,Vector3.Min(b,c));var hi=Vector3.Max(a,Vector3.Max(b,c));
            foreach(var p in profiles)if(p.weight>0 && HasSpeciesPaint(p))detail=SpeciesMask(p).RefineDetail(lo,hi,detail);
            return detail;
        }
        readonly GrassModelBlockers models;
        internal bool RequiresAttributeSubdivision => settings.maskSource!=GrassMaskSource.None || boxes.Length!=0 || paint!=null;
        internal bool Active => RequiresAttributeSubdivision || models.Active;
        internal bool ModelMayOverlap(Vector3 a,Vector3 b,Vector3 c)=>models.MayOverlap(a,b,c);
        internal static string RecipeSettings(GrassSettings s,bool fieldPlacementOnly=false)
        {
            // JsonUtility encodes Unity object references as session-local instance IDs.
            // Use the asset GUID and local file ID instead so save/reopen is stable.
            var copy=JsonUtility.FromJson<GrassSettings>(JsonUtility.ToJson(s));
            if(fieldPlacementOnly)
            {
                // These values affect field dispatch, bounds or shader uniforms only.
                // Everything else is conservatively part of the placement recipe.
                copy.nearDistance=copy.midDistance=copy.farDistance=0;
                copy.castShadows=copy.interactiveDeformation=copy.receiveLightProbes=false;
                copy.rootOffset=copy.clumpHeight=0;
                copy.heightMin=copy.heightMax=copy.widthMin=copy.widthMax=0;
                copy.tipColor=default;copy.defaultBladeDetail=0;
                foreach(var profile in copy.species??Array.Empty<GrassSpecies>())if(profile!=null)
                {
                    profile.heightMin=profile.heightMax=profile.widthMin=profile.widthMax=0;
                    profile.bend=profile.windResponse=profile.bladeDetail=0;
                    profile.rootColor=profile.tipColor=profile.bloomColor=default;
                }
            }
            copy.placementMask=null;
            string id="";
            if(s.maskSource==GrassMaskSource.Texture && s.placementMask && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(s.placementMask,out string guid,out long localId))id=guid+":"+localId;
            var plantIds=new List<string>();
            for(int i=0;i<(s.species?.Length??0);i++)if(s.species[i]!=null)
            {
                if(s.species[i].geometry==GrassGeometryFamily.Custom)plantIds.Add(i+":"+GrassCustomPlants.AssetId(s.species[i].plantTemplate));
                copy.species[i].plantTemplate=null;
            }
            // A new empty terrain filter must not invalidate pre-existing mesh-only recipes.
            string json=JsonUtility.ToJson(copy);
            // Preserve recipe identity for old, untouched unpainted assets.
            // Preserve old recipe and packed-field identities when scene probes are off.
            // Zero-valued optional detail fields do not invalidate old recipes.
            json=json.Replace("\"defaultBladeDetail\":0.0,","").Replace("\"defaultBladeDetail\":0,","")
                     .Replace("\"bladeDetail\":0.0,","").Replace("\"bladeDetail\":0,","");
            if(!copy.receiveLightProbes)json=json.Replace("\"receiveLightProbes\":false,", "");
            if(!copy.independentSpeciesDensities)json=json.Replace("\"independentSpeciesDensities\":false,", "");
            json=json.Replace("\"defaultSpeciesPaintFromEmpty\":false,\"defaultSpeciesPaintStamps\":[],", "");
            json=json.Replace("\"paintFromEmpty\":false,\"paintStamps\":[],\"weight\"", "\"weight\"");
            if(string.IsNullOrEmpty(copy.terrainLayerFilter))json=json.Replace("\"terrainLayerFilter\":\"\",","");
            if(copy.placementStorage==GrassPlacementStorage.Auto && GrassSurfaceField.Resolution(copy)==GrassSurfaceField.DefaultResolution)
            {
                json=json.Replace("\"placementStorage\":0,","").Replace("\"fieldResolution\":0.25,","").Replace("\"fieldResolution\":0.0,","");
            }
            return json+"\nmask:"+id+(plantIds.Count==0?"":"\nplants:"+string.Join(";",plantIds));
        }
        internal static Box[] Boxes(GrassSettings s)
        {
            return (s.exclusionVolumes??Array.Empty<GameObject>()).Distinct().SelectMany(go=>
            {
                if(!go || go.scene!=SceneManager.GetActiveScene())throw new InvalidOperationException("Choose grass blockers in the active scene.");
                if(GrassModelBlockers.Filters(go).Length>0)return Enumerable.Empty<Box>();
                var colliders=go.GetComponents<BoxCollider>();
                if(colliders.Length==0)throw new InvalidOperationException(go.name+" needs a static mesh or Box Collider to be used as a grass blocker.");
                return colliders.Select(c=>
                {
                    var matrix=c.transform.localToWorldMatrix;
                    var size=c.size;
                    if(!(Mathf.Abs(matrix.determinant)>1e-12f) || !(size.x>0 && size.y>0 && size.z>0))throw new InvalidOperationException("Grass blocker boxes must have non-zero dimensions: "+go.name);
                    return new Box{worldToLocal=matrix.inverse,center=c.center,size=size};
                });
            }).ToArray();
        }
        internal static void Validate(GrassSettings s)
        {
            if(!Enum.IsDefined(typeof(GrassMaskSource),s.maskSource))throw new InvalidOperationException("Choose a valid placement mask source.");
            GrassPaintMask.Validate(s);
            if(s.aggregateLOD && (s.maskSource!=GrassMaskSource.None || (s.exclusionVolumes?.Length??0)>0 || GrassPaintMask.Active(s) || HasSpeciesPaint(s)))throw new InvalidOperationException("Disable the distant canopy when using placement masks or grass blockers; canopy footprints can bridge gaps.");
            if(s.maskSource==GrassMaskSource.None)return;
            if(s.maskHeight && !(s.maskMinimumHeight>=.1f && s.maskMinimumHeight<=1))throw new InvalidOperationException("Set the minimum height scale to a value from 0.1 to 1.");
            if(s.maskSource!=GrassMaskSource.Texture)return;
            if(!s.placementMask)throw new InvalidOperationException("Assign a placement mask texture.");
            if(!AssetDatabase.Contains(s.placementMask))throw new InvalidOperationException("Save the placement mask as a project asset first.");
            var importer=AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(s.placementMask)) as TextureImporter;
            if(importer!=null && importer.sRGBTexture)throw new InvalidOperationException("Disable sRGB (Colour Texture) on the placement mask; its channels are linear data.");
            foreach(float v in new[]{s.maskScale.x,s.maskScale.y,s.maskOffset.x,s.maskOffset.y})
                if(float.IsNaN(v)||float.IsInfinity(v)||Mathf.Abs(v)>10000)throw new InvalidOperationException("The mask tiling or offset is invalid.");
        }
        internal static void ValidateMesh(GrassSettings s,Mesh mesh,bool hasUV,bool hasColors)
        {
            if(s.maskSource==GrassMaskSource.Texture && !hasUV)throw new InvalidOperationException(mesh.name+" needs a UV0 channel for the placement mask.");
            if(s.maskSource==GrassMaskSource.VertexColors && !hasColors)throw new InvalidOperationException(mesh.name+" needs vertex colours for the placement mask.");
        }
        internal GrassPlacementMask(GrassSettings s,GrassSurfaceSampler sampler)
        {
            settings=s;Validate(s);boxes=Boxes(s);models=new GrassModelBlockers(s);
            if(GrassPaintMask.Active(s))paint=new GrassPaintMask(s);
            if(s.maskSource==GrassMaskSource.Texture)image=sampler.Snapshot(s.placementMask);
        }
        internal Color Sample(Vector2 uv,Color vertex) => settings.maskSource==GrassMaskSource.VertexColors?vertex:
            image!=null?image.Sample(Vector2.Scale(uv,settings.maskScale)+settings.maskOffset):Color.white;
        internal bool Allows(Vector3 surfacePoint,Color mask,double draw)
        {
            return draw<Density(surfacePoint,mask);
        }
        internal float Density(Vector3 surfacePoint,Color mask)
        {
            foreach(var box in boxes)if(box.Contains(surfacePoint))return 0;
            if(models.Contains(surfacePoint))return 0;
            float density=settings.maskSource==GrassMaskSource.None?1:Mathf.Clamp01(mask.r);
            return paint==null?density:density*paint.Density(surfacePoint);
        }
        internal float HeightScale(Color mask) => settings.maskSource!=GrassMaskSource.None && settings.maskHeight?Mathf.Lerp(settings.maskMinimumHeight,1,Mathf.Clamp01(mask.g)):1;
    }
}
