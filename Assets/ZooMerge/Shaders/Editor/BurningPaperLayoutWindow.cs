using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace LittleArk.Editor
{
    public sealed class BurningPaperShaderGUI : ShaderGUI
    {
        public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
        {
            if (materialEditor.target is Material material &&
                GUILayout.Button("Edit Ignition Spots…"))
                BurningPaperLayoutWindow.Open(material);

            base.OnGUI(materialEditor, properties);
        }
    }

    internal sealed class BurningPaperLayoutWindow : EditorWindow
    {
        private const string ShaderName = "Custom/UI/BurningPaper";
        internal const int Resolution = 256;
        private const string LayoutTag = "LittleArkBurnLayout:v1:";

        [Serializable]
        internal sealed class Layout
        {
            public string ownerGuid;
            public float aspect = 9f / 16f;
            public List<Vector2> spots = new List<Vector2>
            {
                new Vector2(.13f, .19f), new Vector2(.84f, .27f),
                new Vector2(.43f, .52f), new Vector2(.23f, .86f),
                new Vector2(.82f, .75f)
            };
        }

        private Material material;
        private Layout layout = new Layout();
        private int selected;
        private bool dirty;
        private string feedback;

        internal static void Open(Material source)
        {
            var window = GetWindow<BurningPaperLayoutWindow>("Burning Paper");
            window.minSize = new Vector2(330, 500);
            window.LoadLayout(source);
            window.Show();
        }

        private void LoadLayout(Material source)
        {
            material = source;
            layout = new Layout();
            feedback = null;
            selected = 0;
            dirty = false;
            if (!SupportsLayout(material))
                return;

            var field = material.GetTexture("_BurnField");
            if (field && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(field)) is TextureImporter importer &&
                importer.userData.StartsWith(LayoutTag, StringComparison.Ordinal))
            {
                var saved = JsonUtility.FromJson<Layout>(importer.userData.Substring(LayoutTag.Length));
                if (saved?.spots != null && saved.spots.Count >= 2 && saved.spots.Count <= 100)
                    layout = saved;
            }
        }

        private static bool SupportsLayout(Material target) =>
            target && target.shader && target.shader.name == ShaderName;

        private void OnGUI()
        {
            EditorGUI.BeginChangeCheck();
            var target = (Material)EditorGUILayout.ObjectField("Material", material, typeof(Material), false);
            if (EditorGUI.EndChangeCheck()) LoadLayout(target);
            if (!SupportsLayout(material))
            {
                EditorGUILayout.HelpBox("Choose a Burning Paper material.", MessageType.Info);
                return;
            }

            int count = EditorGUILayout.IntSlider("Spot Count", layout.spots.Count, 2, 100);
            if (count != layout.spots.Count)
            {
                while (layout.spots.Count < count)
                    layout.spots.Add(Spread(layout.spots.Count));
                if (layout.spots.Count > count)
                    layout.spots.RemoveRange(count, layout.spots.Count - count);
                selected = Mathf.Min(selected, count - 1);
                dirty = true;
            }

            float aspect = EditorGUILayout.Slider("Width / Height", layout.aspect, .25f, 4f);
            if (!Mathf.Approximately(aspect, layout.aspect)) { layout.aspect = aspect; dirty = true; }

            EditorGUILayout.LabelField("Drag spots on the canvas, or edit the selected spot below.");
            DrawLayout();

            selected = EditorGUILayout.IntSlider("Selected Spot", selected + 1, 1, count) - 1;
            Vector2 position = EditorGUILayout.Vector2Field("Position (0–1)", layout.spots[selected]);
            position = new Vector2(Mathf.Clamp01(position.x), Mathf.Clamp01(position.y));
            if (position != layout.spots[selected]) { layout.spots[selected] = position; dirty = true; }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Spread Spots"))
                {
                    for (int i = 0; i < count; i++) layout.spots[i] = Spread(i);
                    dirty = true;
                }
                if (GUILayout.Button("Reload From Material")) LoadLayout(material);
            }

            if (GUILayout.Button("Bake To Material"))
            {
                try
                {
                    BakeToMaterial(material, layout);
                    dirty = false;
                    feedback = $"Baked {layout.spots.Count} spots. Scrub Burn Progress on the material.";
                }
                catch (Exception ex) { feedback = ex.Message; }
            }

            if (!string.IsNullOrEmpty(feedback)) EditorGUILayout.HelpBox(feedback, MessageType.Info);
            else if (dirty) EditorGUILayout.HelpBox("Bake to apply these positions to the material.", MessageType.Info);
        }

        private void DrawLayout()
        {
            Rect slot = GUILayoutUtility.GetRect(1f, 240f, GUILayout.ExpandWidth(true));
            float height = Mathf.Min(slot.height - 8, (slot.width - 12) / layout.aspect);
            float width = height * layout.aspect;
            var rect = new Rect(slot.center.x - width / 2, slot.center.y - height / 2, width, height);
            EditorGUI.DrawRect(rect, new Color(.065f, .085f, .13f));
            int control = GUIUtility.GetControlID(FocusType.Passive, rect);
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && rect.Contains(e.mousePosition))
            {
                float nearest = float.PositiveInfinity;
                for (int i = 0; i < layout.spots.Count; i++)
                {
                    float distance = (ToGUI(rect, layout.spots[i]) - e.mousePosition).sqrMagnitude;
                    if (distance < nearest) { nearest = distance; selected = i; }
                }
                GUIUtility.hotControl = control;
                e.Use();
                Repaint();
            }
            else if (GUIUtility.hotControl == control && e.type == EventType.MouseDrag)
            {
                layout.spots[selected] = new Vector2(
                    Mathf.Clamp01((e.mousePosition.x - rect.xMin) / rect.width),
                    Mathf.Clamp01((rect.yMax - e.mousePosition.y) / rect.height));
                dirty = true;
                e.Use();
                Repaint();
            }
            else if (GUIUtility.hotControl == control && e.type == EventType.MouseUp)
            {
                GUIUtility.hotControl = 0;
                e.Use();
            }

            for (int i = 0; i < layout.spots.Count; i++)
            {
                Vector2 point = ToGUI(rect, layout.spots[i]);
                float radius = i == selected ? 5f : 3f;
                EditorGUI.DrawRect(new Rect(point.x-radius, point.y-radius, radius*2, radius*2),
                    i == selected ? Color.white : new Color(.99f, .53f, .22f));
            }
        }

        private static Vector2 ToGUI(Rect rect, Vector2 uv) =>
            new Vector2(rect.xMin + uv.x * rect.width, rect.yMax - uv.y * rect.height);

        private static Vector2 Spread(int index) => new Vector2(
            .045f + .91f * Mathf.Repeat(.31f + index * .75487767f, 1),
            .045f + .91f * Mathf.Repeat(.22f + index * .56984029f, 1));

        internal static Color32[] BuildField(Layout data, out float maxDistance)
        {
            if (data.spots.Count < 2 || data.spots.Count > 100)
                throw new ArgumentException("Use between 2 and 100 spots.");

            float aspect = Mathf.Clamp(data.aspect, .25f, 4f);
            float sx = Mathf.Min(aspect, 1f);
            float sy = Mathf.Min(1f / aspect, 1f);
            var scaled = new Vector2[data.spots.Count];
            for (int i = 0; i < scaled.Length; i++)
                scaled[i] = new Vector2(Mathf.Clamp01(data.spots[i].x) * sx, Mathf.Clamp01(data.spots[i].y) * sy);

            var samples = new float[Resolution * Resolution];
            float maxSquared = 0;
            for (int y = 0, k = 0; y < Resolution; y++)
            {
                float gy = (y + .5f) * sy / Resolution;
                for (int x = 0; x < Resolution; x++, k++)
                {
                    float gx = (x + .5f) * sx / Resolution;
                    float min = float.MaxValue;
                    foreach (Vector2 seed in scaled)
                    {
                        float dx = gx - seed.x, dy = gy - seed.y;
                        float squared = dx*dx + dy*dy;
                        if (squared < min) min = squared;
                    }
                    samples[k] = min;
                    if (min > maxSquared) maxSquared = min;
                }
            }

            maxDistance = Mathf.Max(Mathf.Sqrt(maxSquared), 0.0001f);
            var pixels = new Color32[samples.Length];
            for (int k = 0; k < pixels.Length; k++)
            {
                int value = Mathf.RoundToInt(Mathf.Sqrt(samples[k]) / maxDistance * 65535f);
                pixels[k] = new Color32((byte)(value >> 8), (byte)(value & 255), 0, 255);
            }
            return pixels;
        }

        internal static void BakeToMaterial(Material target, Layout data)
        {
            string materialPath = AssetDatabase.GetAssetPath(target);
            if (!materialPath.StartsWith("Assets/", StringComparison.Ordinal) ||
                !materialPath.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Save the material as a .mat under Assets first.");

            string guid = AssetDatabase.AssetPathToGUID(materialPath);
            string path = materialPath.Substring(0, materialPath.Length - 4) + "_BurnField.png";
            if (File.Exists(path))
            {
                var old = AssetImporter.GetAtPath(path) as TextureImporter;
                var oldData = old != null && old.userData.StartsWith(LayoutTag, StringComparison.Ordinal)
                    ? JsonUtility.FromJson<Layout>(old.userData.Substring(LayoutTag.Length)) : null;
                if (oldData?.ownerGuid != guid)
                    throw new InvalidOperationException("A different asset already uses the layout texture name. Rename or duplicate this material first.");
            }

            var pixels = BuildField(data, out float maxDistance);
            var transient = new Texture2D(Resolution, Resolution, TextureFormat.RGBA32, false, true);
            try
            {
                transient.SetPixels32(pixels);
                transient.Apply(false);
                File.WriteAllBytes(path, transient.EncodeToPNG());
            }
            finally { DestroyImmediate(transient); }

            data.ownerGuid = guid;
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.mipmapEnabled = false;
            importer.isReadable = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.userData = LayoutTag + JsonUtility.ToJson(data);
            importer.SaveAndReimport();
            var field = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            Undo.RecordObject(target, "Apply Burning Paper Layout");
            target.SetTexture("_BurnField", field);
            target.SetVector("_BurnFieldData", new Vector4(maxDistance, 1, 0, 0));
            EditorUtility.SetDirty(target);
            AssetDatabase.SaveAssetIfDirty(target);
        }
    }
}
