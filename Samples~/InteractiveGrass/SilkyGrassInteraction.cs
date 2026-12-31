using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Rendering;
using VRC.Udon;

namespace SilkyGrass.Interaction
{
    // One local, non-networked field per world. The scene must not contain a second active driver.
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, "WorldGrass.Interaction", "Assembly-CSharp", "WorldGrassInteraction")]
    public class SilkyGrassInteraction : UdonSharpBehaviour
    {
        public RenderTexture fieldA, fieldB;
        public Material updateMaterial;
        [InspectorName("Follow local player")] public bool followLocalPlayer = true;
        [InspectorName("Fixed centre")] public Vector2 fixedCenter;
        [InspectorName("Field size")] public float fieldSize=64f;
        public float minimumY=-2f, maximumY=3f;
        [InspectorName("Border fade")] public float borderFade=2f;
        [InspectorName("Updates per second")] public float updatesPerSecond=20f;
        [InspectorName("Recovery half-life")] public float recoveryHalfLife=1.5f;
        [InspectorName("Player radius")] public float playerRadius=.38f;
        [InspectorName("Player strength")] public float playerStrength=.85f;
        [InspectorName("Maximum sweep")] public float maximumSweep=5f;
        [InspectorName("Vehicle contacts")] public Transform[] vehicleContacts;
        [InspectorName("Vehicle radii")] public float[] vehicleRadii;
        [InspectorName("Vehicle strength")] public float vehicleStrength=1f;
        [InspectorName("Include remote players")] public bool includeRemotePlayers=true;
        private VRCPlayerApi[] players=new VRCPlayerApi[128];
        private Vector4[] starts=new Vector4[32], ends=new Vector4[32];
        private int[] previousIDs=new int[32], currentIDs=new int[32];
        private Vector3[] previousPositions=new Vector3[32], currentPositions=new Vector3[32];
        private int previousCount, count, remoteCursor;
        private RenderTexture front, back;
        private Vector4 rect;
        private float lastUpdate;
        private bool ready;
        private int fieldID, rectID, bandID, updateRectID, previousRectID, paramsID, startID, endID;

        private void Start()
        {
            fieldID=VRCShader.PropertyToID("_UdonWGInteractionField");
            rectID=VRCShader.PropertyToID("_UdonWGFieldRect");
            bandID=VRCShader.PropertyToID("_UdonWGFieldBand");
            updateRectID=VRCShader.PropertyToID("_UdonWGUpdateRect");
            previousRectID=VRCShader.PropertyToID("_UdonWGPreviousRect");
            paramsID=VRCShader.PropertyToID("_UdonWGUpdateParams");
            startID=VRCShader.PropertyToID("_UdonWGStampStart");
            endID=VRCShader.PropertyToID("_UdonWGStampEnd");
            if(!Utilities.IsValid(fieldA)||!Utilities.IsValid(fieldB)||!Utilities.IsValid(updateMaterial)||
                fieldA==fieldB||fieldA.width!=fieldB.width||fieldA.height!=fieldB.height||
                fieldA.width!=fieldA.height||fieldSize<=0||minimumY>=maximumY)
            {
                Debug.LogError("Silky Grass: assign two matching square interaction render textures, the update material and valid field bounds.");
                return;
            }
            front=fieldA;back=fieldB;rect=GetRect();
            VRCShader.SetGlobalVector(paramsID,new Vector4(0,0,1,0));
            VRCGraphics.Blit(front,back,updateMaterial);
            SwapFields(); // initialized front; the next update overwrites all of back
            lastUpdate=Time.time;ready=true;
            Publish();
        }
        private Vector4 GetRect()
        {
            Vector2 center=fixedCenter;
            VRCPlayerApi local=Networking.LocalPlayer;
            if(followLocalPlayer&&Utilities.IsValid(local))
            {
                Vector3 p=local.GetPosition();center=new Vector2(p.x,p.z);
            }
            float size=Mathf.Max(1,fieldSize);
            float texel=size/fieldA.width;
            return new Vector4(Mathf.Floor((center.x-size*.5f)/texel)*texel,
                Mathf.Floor((center.y-size*.5f)/texel)*texel,size,size);
        }
        private void SwapFields(){RenderTexture temp=front;front=back;back=temp;}
        private void Publish()
        {
            VRCShader.SetGlobalTexture(fieldID,front);
            VRCShader.SetGlobalVector(rectID,rect);
            VRCShader.SetGlobalVector(bandID,new Vector4(minimumY,maximumY,Mathf.Max(.01f,borderFade),1));
        }
        private void OnEnable()
        {
            if(!ready)return;
            previousCount=0;count=0;rect=GetRect();
            VRCShader.SetGlobalVector(paramsID,new Vector4(0,0,1,0));
            VRCGraphics.Blit(front,back,updateMaterial);
            SwapFields();lastUpdate=Time.time;Publish();
        }
        private void OnDisable()
        {
            if(ready)VRCShader.SetGlobalVector(bandID,Vector4.zero);
        }
        private void AddContact(int id,Vector3 position,float radius,float strength,Vector4 next)
        {
            if(count>=32||position.y<minimumY||position.y>maximumY)return;
            radius=Mathf.Max(.01f,radius);strength=Mathf.Clamp01(strength);
            if(strength<=0)return;
            Vector3 from=position;
            for(int i=0;i<previousCount;i++)
            {
                if(previousIDs[i]!=id)continue;
                Vector3 p=previousPositions[i];
                if((p-position).sqrMagnitude<=maximumSweep*maximumSweep&&p.y>=minimumY&&p.y<=maximumY)from=p;
                break;
            }
            // Conservative swept AABB test; sources entirely outside the field are free.
            if(Mathf.Max(from.x,position.x)+radius<next.x||Mathf.Min(from.x,position.x)-radius>next.x+next.z||
                Mathf.Max(from.z,position.z)+radius<next.y||Mathf.Min(from.z,position.z)-radius>next.y+next.w)return;
            starts[count]=new Vector4(from.x,from.z,radius,strength);
            ends[count]=new Vector4(position.x,position.z,0,0);
            currentIDs[count]=id;currentPositions[count]=position;count++;
        }
        private void Update()
        {
            if(!ready)return;
            float now=Time.time,dt=now-lastUpdate;
            if(dt<1f/Mathf.Clamp(updatesPerSecond,1,60))return;
            lastUpdate=now;
            Vector4 next=GetRect();count=0;
            VRCPlayerApi local=Networking.LocalPlayer;
            if(Utilities.IsValid(local))AddContact(local.playerId,local.GetPosition(),playerRadius,playerStrength,next);
            if(vehicleContacts!=null)
            {
                for(int i=0;i<vehicleContacts.Length&&count<32;i++)
                {
                    Transform contact=vehicleContacts[i];if(!Utilities.IsValid(contact))continue;
                    float r=vehicleRadii!=null&&i<vehicleRadii.Length?vehicleRadii[i]:.5f;
                    AddContact(-1-i,contact.position,r,vehicleStrength,next);
                }
            }
            if(includeRemotePlayers&&count<32)
            {
                int total=Mathf.Min(VRCPlayerApi.GetPlayerCount(),players.Length);
                VRCPlayerApi.GetPlayers(players);
                // Rotate remote traversal when the field's contact budget is saturated.
                for(int i=0;i<total&&count<32;i++)
                {
                    int index=(remoteCursor+i)%total;
                    VRCPlayerApi player=players[index];
                    if(!Utilities.IsValid(player)||player.isLocal)continue;
                    AddContact(player.playerId,player.GetPosition(),playerRadius,playerStrength,next);
                }
                if(total>0)remoteCursor=(remoteCursor+Mathf.Max(1,32-count))%total;
            }
            // A long pause must not turn a teleport into a continuous swept trail.
            if(dt>.5f)for(int i=0;i<count;i++){Vector4 a=starts[i];a.x=ends[i].x;a.y=ends[i].y;starts[i]=a;}
            float decay=Mathf.Pow(.5f,dt/Mathf.Max(.05f,recoveryHalfLife));
            VRCShader.SetGlobalVectorArray(startID,starts);
            VRCShader.SetGlobalVectorArray(endID,ends);
            VRCShader.SetGlobalVector(updateRectID,next);
            VRCShader.SetGlobalVector(previousRectID,rect);
            VRCShader.SetGlobalVector(paramsID,new Vector4(count,decay,0,0));
            VRCGraphics.Blit(front,back,updateMaterial);
            SwapFields();rect=next;Publish();
            previousCount=count;
            for(int i=0;i<count;i++){previousIDs[i]=currentIDs[i];previousPositions[i]=currentPositions[i];}
        }
    }
}
