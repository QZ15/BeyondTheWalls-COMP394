using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BTW.ManualDressing
{
    public class BTWScatterPainter : EditorWindow
    {
        [SerializeField] List<PrefabChoice> prefabs = new List<PrefabChoice>();
        [SerializeField] ScatterSettings settings = new ScatterSettings();
        [SerializeField] Transform destination;
        [SerializeField] BTWScatterPalette palette;
        bool armed, erase, stroke;
        int undoGroup;
        Vector3 lastPoint;
        System.Random random;
        Vector2 scroll;

        [MenuItem("Tools/Beyond the Walls/BTW Scatter Painter")]
        public static void Open() => GetWindow<BTWScatterPainter>("BTW Scatter Painter");
        void OnEnable() { SceneView.duringSceneGui += SceneGUI; Undo.undoRedoPerformed += Repaint; }
        void OnDisable() { EndStroke(); SceneView.duringSceneGui -= SceneGUI; Undo.undoRedoPerformed -= Repaint; }
        void Load(BTWScatterPalette p)
        {
            EndStroke(); palette = p; prefabs.Clear();
            foreach (var c in p.prefabs) prefabs.Add(new PrefabChoice(c.prefab) { enabled = c.enabled });
            settings = JsonUtility.FromJson<ScatterSettings>(JsonUtility.ToJson(p.settings)); random = null;
        }
        void Preset(string name)
        {
            var p = AssetDatabase.LoadAssetAtPath<BTWScatterPalette>(BTWManualDressingBuild.Root + "/Palettes/" + name + ".asset");
            if (p) Load(p);
        }
        void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.HelpBox("Select a destination parent, load a palette, then enable painting. Left-click/drag in Scene View. Alt keeps camera navigation. Each gesture is one Undo. Erase affects only this parent's __BTW_ScatterInstances children.", MessageType.Info);
            var p = (BTWScatterPalette)EditorGUILayout.ObjectField("Palette", palette, typeof(BTWScatterPalette), false);
            if (p != palette && p) Load(p);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Grass")) Preset("BTW_Foliage_ShortGrass");
                if (GUILayout.Button("Mixed Vegetation")) Preset("BTW_Foliage_MixedGrass");
                if (GUILayout.Button("Wall Edge")) Preset("BTW_Foliage_WallEdges");
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Wild Corner")) Preset("BTW_Foliage_AbandonedCorner");
                if (GUILayout.Button("Rocks")) Preset("BTW_Clutter_Rocks");
                if (GUILayout.Button("Debris")) Preset("BTW_Clutter_Debris");
            }
            destination = (Transform)EditorGUILayout.ObjectField("Destination parent", destination, typeof(Transform), true);
            if (GUILayout.Button("Use selected GameObject as parent")) destination = Selection.activeTransform;
            if (!BTWScatterEngine.ValidParent(destination)) EditorGUILayout.HelpBox("Choose a scene GameObject outside prefab instances/Prefab Mode. Painting is disabled in Play Mode.", MessageType.Warning);
            if (destination && (Mathf.Abs(destination.lossyScale.x)<.0001f || Mathf.Abs(destination.lossyScale.y)<.0001f || Mathf.Abs(destination.lossyScale.z)<.0001f)) destination = null;
            EditorGUILayout.LabelField("Prefabs (toggle individual variants)", EditorStyles.boldLabel);
            for (int i=0; i<prefabs.Count; i++)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    prefabs[i].enabled = EditorGUILayout.Toggle(prefabs[i].enabled, GUILayout.Width(18));
                    prefabs[i].prefab = (GameObject)EditorGUILayout.ObjectField(prefabs[i].prefab, typeof(GameObject), false);
                    if (GUILayout.Button("X", GUILayout.Width(25))) { prefabs.RemoveAt(i); break; }
                }
            }
            if (GUILayout.Button("Add prefab slot")) prefabs.Add(new PrefabChoice(null));
            if (GUILayout.Button("Add selected Project prefabs"))
                foreach (var go in Selection.GetFiltered<GameObject>(SelectionMode.Assets))
                    if (PrefabUtility.IsPartOfPrefabAsset(go) && !prefabs.Exists(c=>c.prefab==go)) prefabs.Add(new PrefabChoice(go));
            settings.radius = EditorGUILayout.Slider("Brush radius (m)", settings.radius, .05f, 50);
            settings.count = EditorGUILayout.IntSlider("Instances per dab", settings.count, 1, 100);
            settings.spacing = EditorGUILayout.Slider("Minimum spacing (m)", settings.spacing, .01f, 10);
            settings.randomYaw = EditorGUILayout.Toggle("Random Y rotation", settings.randomYaw);
            settings.fullRotation = EditorGUILayout.Toggle("Random full rotation", settings.fullRotation);
            settings.alignNormal = EditorGUILayout.Toggle("Align to surface normal", settings.alignNormal);
            settings.scaleMin = Mathf.Max(.01f, EditorGUILayout.FloatField("Random scale minimum", settings.scaleMin));
            settings.scaleMax = Mathf.Max(settings.scaleMin, EditorGUILayout.FloatField("Random scale maximum", settings.scaleMax));
            settings.slopeMin = EditorGUILayout.Slider("Minimum slope", settings.slopeMin, 0, 90);
            settings.slopeMax = EditorGUILayout.Slider("Maximum slope", settings.slopeMax, settings.slopeMin, 90);
            string[] names = new string[32];
            for (int i=0;i<32;i++) names[i] = string.IsNullOrEmpty(LayerMask.LayerToName(i)) ? "Layer " + i : LayerMask.LayerToName(i);
            settings.layers = EditorGUILayout.MaskField("Surface collider layers", settings.layers, names);
            EditorGUI.BeginChangeCheck();
            settings.seed = EditorGUILayout.IntField("Deterministic seed", settings.seed);
            if (EditorGUI.EndChangeCheck()) random = null;
            if (GUILayout.Button("Reset seed sequence")) random = null;
            erase = EditorGUILayout.Toggle("Erase mode", erase);
            settings.eraseRadius = EditorGUILayout.Slider("Erase radius (m)", settings.eraseRadius, .05f, 50);
            armed = GUILayout.Toggle(armed, armed ? "PAINTING ENABLED — click to disable" : "Enable Scene View painting", "Button");
            if (GUILayout.Button("Open Asset Gallery")) BTWManualDressingBuild.OpenGallery();
            EditorGUILayout.EndScrollView();
        }
        void EndStroke()
        {
            if (!stroke) return;
            Undo.CollapseUndoOperations(undoGroup); stroke = false;
        }
        void SceneGUI(SceneView view)
        {
            Event e = Event.current;
            if (e.rawType == EventType.MouseUp || e.type == EventType.MouseLeaveWindow) EndStroke();
            if (!armed || !BTWScatterEngine.ValidParent(destination) || e.alt) return;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
            if (!BTWScatterEngine.Hit(HandleUtility.GUIPointToWorldRay(e.mousePosition), settings.layers,
                BTWScatterEngine.FindBucket(destination), destination.gameObject.scene, out var hit)) return;
            Handles.color = erase ? Color.red : BTWScatterEngine.SlopeAllowed(hit.normal,settings) ? Color.green : Color.yellow;
            Handles.DrawWireDisc(hit.point, hit.normal, erase ? settings.eraseRadius : settings.radius);
            if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag) view.Repaint();
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && e.button == 0 && !e.control && !e.command)
            {
                if (!stroke)
                {
                    Undo.IncrementCurrentGroup(); undoGroup = Undo.GetCurrentGroup();
                    Undo.SetCurrentGroupName(erase ? "Erase BTW scatter stroke" : "Paint BTW scatter stroke");
                    stroke = true; random = random ?? new System.Random(settings.seed);
                    lastPoint = new Vector3(float.PositiveInfinity,0,0);
                }
                // Distance-gated dabs: density does not depend on repaint rate.
                if (Vector3.Distance(lastPoint,hit.point) >= Mathf.Max(.1f,settings.radius*.3f))
                {
                    if (erase) BTWScatterEngine.Erase(hit.point,destination,settings.eraseRadius);
                    else BTWScatterEngine.Paint(hit,destination,prefabs,settings,random);
                    lastPoint = hit.point;
                }
                e.Use();
            }
        }
    }
}
