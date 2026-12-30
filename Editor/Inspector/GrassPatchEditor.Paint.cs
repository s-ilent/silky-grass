using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SilkyGrass.Editor
{
    public partial class GrassPatchEditor
    {
        int brushMode; // 0 off, 1 paint, 2 erase; never serialized.
        float brushRadius=1,brushStrength=1;
        GrassBrushPicker brushPicker;
        bool brushPickerFailed;
        string brushError;
        readonly List<GrassPaintStamp> brushStroke=new List<GrassPaintStamp>();
        SceneView brushView;
        int brushControl;
        Vector2 lastMouse;
        bool hasLastStamp;
        Vector3 lastStamp;
        void InvalidateBrushPicker()
        {
            brushPicker=null;brushPickerFailed=false;brushError=null;
        }
        void CancelBrushStroke()
        {
            if(brushControl!=0 && GUIUtility.hotControl==brushControl)GUIUtility.hotControl=0;
            brushControl=0;brushView=null;brushStroke.Clear();hasLastStamp=false;
        }
        void StopBrush()
        {
            bool wasActive=brushMode!=0 || brushControl!=0;
            CancelBrushStroke();brushMode=0;InvalidateBrushPicker();
            if(wasActive)SceneView.RepaintAll();
        }
        // Placement tab paints the whole mixture; Species tab paints the selected entry.
        bool SpeciesBrush=>tab==1;
        GrassSpecies BrushSpecies=>SpeciesBrush && speciesIndex>0 && speciesIndex<=(RecipeSettings.species?.Length??0)?RecipeSettings.species[speciesIndex-1]:null;
        bool BrushFromEmpty=>!SpeciesBrush?RecipeSettings.paintFromEmpty:speciesIndex==0?RecipeSettings.defaultSpeciesPaintFromEmpty:BrushSpecies?.paintFromEmpty??false;
        GrassPaintStamp[] BrushStamps=>!SpeciesBrush?RecipeSettings.paintStamps:speciesIndex==0?RecipeSettings.defaultSpeciesPaintStamps:BrushSpecies?.paintStamps;
        void ChangePaint(bool fromEmpty,GrassPaintStamp[] stamps,string name)
        {
            // One Undo record per finished stroke or whole-mask operation.
            Undo.IncrementCurrentGroup();Undo.SetCurrentGroupName(name);
            Undo.RegisterCompleteObjectUndo(target,name);
            if(!SpeciesBrush){RecipeSettings.paintFromEmpty=fromEmpty;RecipeSettings.paintStamps=stamps;}
            else if(speciesIndex==0){RecipeSettings.defaultSpeciesPaintFromEmpty=fromEmpty;RecipeSettings.defaultSpeciesPaintStamps=stamps;}
            else if(BrushSpecies!=null){BrushSpecies.paintFromEmpty=fromEmpty;BrushSpecies.paintStamps=stamps;}
            if(Authoring)GrassSceneAuthoring.Dirty(Authoring);else EditorUtility.SetDirty(target);
        }
        void DrawBrushControls()
        {
            Heading(SpeciesBrush?"Paint selected species":"Painted density");
            EditorGUILayout.LabelField("Target",!SpeciesBrush?"Entire mixture":speciesIndex==0?"Default grass":BrushSpecies?.name??"No species");
            bool enabled=IsOpen && !EditorApplication.isPlayingOrWillChangePlaymode && ResolvedObjects(false).Any(g=>g);
            if(!enabled && brushMode!=0)StopBrush();
            using(new EditorGUI.DisabledScope(!enabled))
            {
                int mode=GUILayout.Toolbar(brushMode,new[]{new GUIContent("Off","Normal Scene view selection."),new GUIContent("Paint","Restore density on planting surfaces."),new GUIContent("Erase","Reduce density on planting surfaces.")});
                if(mode!=brushMode)
                {
                    StopBrush();brushMode=mode;
                    // Entering brush mode must not trigger source analysis or preview generation.
                    SceneView.RepaintAll();
                }
                brushRadius=EditorGUILayout.Slider(Label("Brush radius (m)","World-space spherical brush. Nearby overlapping surfaces inside the sphere can also be affected."),brushRadius,GrassPaintMask.MinRadius,GrassPaintMask.MaxRadius);
                brushStrength=EditorGUILayout.Slider(Label("Strength","Density restored or removed by each soft-edged stamp."),brushStrength,.05f,1);
                EditorGUILayout.BeginHorizontal();
                bool fill=GUILayout.Button(Label("Fill mask","Restore full painted density everywhere, clearing existing strokes. Source masks and exclusions still apply."),EditorStyles.miniButtonLeft);
                bool clear=GUILayout.Button(Label("Clear mask","Set painted density to zero everywhere, clearing existing strokes. Paint to restore growth."),EditorStyles.miniButtonRight);
                EditorGUILayout.EndHorizontal();
                if(fill||clear)
                {
                    CancelBrushStroke();Run(()=>ChangePaint(clear,Array.Empty<GrassPaintStamp>(),fill?"Fill grass mask":"Clear grass mask"),false);
                }
            }
            int count=BrushStamps?.Length??0;
            EditorGUILayout.LabelField("Painted mask",$"{(BrushFromEmpty?"Empty":"Full")} base · {count:N0} / {GrassPaintMask.MaxStamps:N0} stamps");
            EditorGUILayout.LabelField("Drag on planting surfaces in the Scene view. Esc exits. Recheck sources to update the preview; rebuild to commit grass.",EditorStyles.wordWrappedMiniLabel);
            if(count>=GrassPaintMask.MaxStamps)EditorGUILayout.HelpBox("Brush stamp limit reached. Fill or clear the painted mask to start again.",MessageType.Warning);
            if(!string.IsNullOrEmpty(brushError))EditorGUILayout.HelpBox(brushError,MessageType.Warning);
        }
        bool BrushHit(Vector2 mouse,out Vector3 point,out Vector3 normal)
        {
            point=Vector3.zero;normal=Vector3.up;
            if(brushPicker==null && !brushPickerFailed)
            {
                try{brushPicker=new GrassBrushPicker(GrassPatch.Filters(ResolvedObjects(false),IncludeChildren),RecipeSettings,GrassPatch.Terrains(ResolvedObjects(false),IncludeChildren));}
                catch(Exception ex){brushPickerFailed=true;brushError=ex.Message;Repaint();}
            }
            return brushPicker!=null && brushPicker.Hit(HandleUtility.GUIPointToWorldRay(mouse),out point,out normal);
        }
        void AddBrushPoint(Vector3 point)
        {
            if(hasLastStamp && (point-lastStamp).sqrMagnitude<brushRadius*brushRadius*.09f)return;
            if((BrushStamps?.Length??0)+brushStroke.Count>=GrassPaintMask.MaxStamps)return;
            brushStroke.Add(new GrassPaintStamp{center=point,radius=brushRadius,strength=brushStrength,erase=brushMode==2});
            lastStamp=point;hasLastStamp=true;
        }
        void DragBrush(Vector2 mouse)
        {
            // Interpolate the screen path, raycasting every intermediate point; do not
            // connect a stroke across a gap or interpolate through stacked surfaces.
            int steps=Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(lastMouse,mouse)/4),1,128);
            if(BrushHit(mouse,out var end,out _) && hasLastStamp)
                steps=Mathf.Clamp(Mathf.Max(steps,Mathf.CeilToInt(Vector3.Distance(lastStamp,end)/(brushRadius*.25f))),1,128);
            for(int i=1;i<=steps;i++)
            {
                if(BrushHit(Vector2.Lerp(lastMouse,mouse,(float)i/steps),out var p,out _))AddBrushPoint(p);
                else hasLastStamp=false;
            }
            lastMouse=mouse;
        }
        void DrawBrush(SceneView view)
        {
            if(brushMode==0 || (tab!=0 && tab!=1))return;
            if(!IsOpen || !ResolvedObjects(false).Any(g=>g)){StopBrush();return;}
            var e=Event.current;if(e==null)return;
            if(brushControl!=0 && brushView!=view)return;
            int id=GUIUtility.GetControlID(GetInstanceID()^0x57474252,FocusType.Passive);
            if(e.type==EventType.KeyDown && e.keyCode==KeyCode.Escape){StopBrush();e.Use();Repaint();return;}
            if(e.type==EventType.Layout && !e.alt)HandleUtility.AddDefaultControl(id);
            if(brushControl!=0 && GUIUtility.hotControl!=brushControl){CancelBrushStroke();return;}
            if(e.alt){if(brushControl!=0)CancelBrushStroke();return;}
            switch(e.type)
            {
                case EventType.MouseDown:
                    if(e.button!=0 || GUIUtility.hotControl!=0 || HandleUtility.nearestControl!=id || (BrushStamps?.Length??0)>=GrassPaintMask.MaxStamps || !BrushHit(e.mousePosition,out var start,out _))break;
                    brushView=view;brushControl=id;GUIUtility.hotControl=id;lastMouse=e.mousePosition;hasLastStamp=false;brushStroke.Clear();AddBrushPoint(start);e.Use();view.Repaint();break;
                case EventType.MouseDrag:
                    if(brushControl==0)break;
                    DragBrush(e.mousePosition);e.Use();view.Repaint();break;
                case EventType.MouseUp:
                    if(brushControl==0 || e.button!=0)break;
                    DragBrush(e.mousePosition);
                    var stamps=(BrushStamps??Array.Empty<GrassPaintStamp>()).Concat(brushStroke).ToArray();
                    bool changed=brushStroke.Count>0;CancelBrushStroke();e.Use();
                    if(changed)Run(()=>ChangePaint(BrushFromEmpty,stamps,brushMode==2?"Erase grass":"Paint grass"),false);
                    Repaint();view.Repaint();break;
                case EventType.MouseLeaveWindow:
                    if(brushControl!=0)CancelBrushStroke();view.Repaint();break;
                case EventType.MouseMove: view.Repaint();break;
                case EventType.Repaint:
                    using(new Handles.DrawingScope(brushMode==2?new Color(1,.45f,.3f,.85f):new Color(.6f,1,.4f,.85f)))
                    {
                        if(BrushHit(e.mousePosition,out var point,out var normal))Handles.DrawWireDisc(point,normal,brushRadius);
                        foreach(var stamp in brushStroke)Handles.DrawWireDisc(stamp.center,Vector3.up,stamp.radius*.6f);
                    }
                    break;
            }
        }
    }
}
