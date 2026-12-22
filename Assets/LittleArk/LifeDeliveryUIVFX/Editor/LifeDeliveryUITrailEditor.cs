using UnityEditor;
using UnityEngine;

namespace LittleArk.UIVFX
{
    [CustomEditor(typeof(LifeDeliveryUITrail))]
    public sealed class LifeDeliveryUITrailEditor : UnityEditor.Editor
    {
        private bool preview;
        private double startTime;
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var fx = (LifeDeliveryUITrail)target;
            EditorGUILayout.Space();
            EditorGUILayout.HelpBox("Overlay-ready: generated particle quads render through CanvasRenderer. Position and size this RectTransform; sibling order controls UI layering.", MessageType.Info);
            if (Application.isPlaying)
            {
                if(GUILayout.Button("Play Delivery")) fx.PlayDelivery();
                if(GUILayout.Button("Stop Delivery")) fx.StopDelivery();
                return;
            }
            if (GUILayout.Button(preview ? "Stop Scene Preview" : "Preview Trail in Scene"))
            {
                if(preview) StopPreview();
                else if(!EditorUtility.IsPersistent(fx)) { preview=true; startTime=EditorApplication.timeSinceStartup; EditorApplication.update+=Tick; }
                else Debug.Log("Drag the prefab into the scene before previewing.",fx);
            }
        }
        private void Tick()
        {
            if(target==null || EditorApplication.isPlayingOrWillChangePlaymode) { StopPreview(); return; }
            var fx=(LifeDeliveryUITrail)target;
            if(!fx.isActiveAndEnabled) { StopPreview(); return; }
            fx.PreviewAt((float)(EditorApplication.timeSinceStartup-startTime));
            EditorApplication.QueuePlayerLoopUpdate(); SceneView.RepaintAll();
        }
        private void StopPreview()
        {
            preview=false; EditorApplication.update-=Tick;
            if(target!=null) ((LifeDeliveryUITrail)target).ClearPreview();
            EditorApplication.QueuePlayerLoopUpdate(); SceneView.RepaintAll();
        }
        private void OnDisable() { StopPreview(); }
        [MenuItem("GameObject/Little Ark/Life Delivery UI Trail",false,10)]
        private static void Create(MenuCommand command)
        {
            const string path="Assets/LittleArk/LifeDeliveryUIVFX/Prefabs/LifeDeliveryUITrail.prefab";
            GameObject prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            GameObject go;
            if(prefab!=null) go=(GameObject)PrefabUtility.InstantiatePrefab(prefab);
            else { go=new GameObject("Life Delivery UI Trail",typeof(RectTransform)); go.AddComponent<LifeDeliveryUITrail>().AssignShader(Shader.Find("LittleArk/UI/LifeRibbonAdditive")); }
            GameObjectUtility.SetParentAndAlign(go,command.context as GameObject);
            var rt=(RectTransform)go.transform; rt.localScale=Vector3.one; rt.anchoredPosition=Vector2.zero; rt.sizeDelta=new Vector2(650,430);
            Undo.RegisterCreatedObjectUndo(go,"Create Life Delivery Trail"); Selection.activeGameObject=go;
        }
    }
}
