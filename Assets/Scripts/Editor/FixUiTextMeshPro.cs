using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace ArrowEscape.EditorTools
{
    /// <summary>
    /// Tools > Arrow Escape > Convert UI Text to TextMeshPro
    ///
    /// Works on what's open: the scene, or the prefab you're editing (double-click a prefab first to fix the asset).
    /// Every label inside a Canvas that is
    ///   - an old uGUI "Text (Legacy)", or
    ///   - a 3D "TextMeshPro - Text" (a world mesh: drawn behind Overlay UI and tiny)
    /// becomes "TextMeshPro - Text (UI)", keeping text, size, color, style and alignment.
    /// Any script slot that pointed at the old label (GameHud, PauseMenu...) is pointed at the new one.
    /// New labels use the TMP font most used in the open scene/prefab, so they match your other text.
    /// One Ctrl+Z undoes everything.
    /// </summary>
    public static class FixUiTextMeshPro
    {
        private struct Settings
        {
            public string Text;
            public float Size, SizeMin, SizeMax;
            public bool AutoSize, Wrap, Raycast;
            public Color Color;
            public FontStyles Style;
            public TextAlignmentOptions Alignment;
            public TMP_FontAsset Font;
        }

        [MenuItem("Tools/Arrow Escape/Convert UI Text to TextMeshPro")]
        private static void Convert()
        {
            var stage = StageUtility.GetCurrentStageHandle();
            var legacy = stage.FindComponentsOfType<Text>().Where(InCanvas).ToList();
            var world = stage.FindComponentsOfType<TextMeshPro>().Where(InCanvas).ToList();
            if (legacy.Count + world.Count == 0)
            {
                EditorUtility.DisplayDialog("Convert to TextMeshPro", "No old Text or 3D TextMeshPro inside a Canvas. Nothing to do.", "OK");
                return;
            }

            var font = MostUsedFont(stage) ?? TMP_Settings.defaultFontAsset;
            var behaviours = stage.FindComponentsOfType<MonoBehaviour>().ToList(); // anything that may reference a label

            Undo.SetCurrentGroupName("Convert UI Text to TextMeshPro");
            int group = Undo.GetCurrentGroup();
            int relinked = 0;

            foreach (var t in legacy)
            {
                var s = new Settings
                {
                    Text = t.text, Size = t.fontSize, AutoSize = t.resizeTextForBestFit,
                    SizeMin = t.resizeTextMinSize, SizeMax = t.resizeTextMaxSize,
                    Color = t.color, Style = ToTmp(t.fontStyle), Alignment = ToTmp(t.alignment),
                    Wrap = t.horizontalOverflow == HorizontalWrapMode.Wrap, Raycast = t.raycastTarget, Font = font,
                };
                relinked += Replace(t, s, behaviours);
            }

            foreach (var t in world)
            {
                var s = new Settings
                {
                    Text = t.text, Size = t.fontSize, AutoSize = t.enableAutoSizing,
                    SizeMin = t.fontSizeMin, SizeMax = t.fontSizeMax,
                    Color = t.color, Style = t.fontStyle, Alignment = t.alignment,
                    Wrap = true, Raycast = false, Font = t.font != null ? t.font : font,
                };
                var go = t.gameObject;
                relinked += Replace(t, s, behaviours);
                // The 3D component brings a MeshRenderer/MeshFilter and often a strange scale.
                if (go.TryGetComponent<MeshRenderer>(out var mr)) Undo.DestroyObjectImmediate(mr);
                if (go.TryGetComponent<MeshFilter>(out var mf)) Undo.DestroyObjectImmediate(mf);
                Undo.RecordObject(go.transform, "Reset label scale");
                go.transform.localScale = Vector3.one;
            }

            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkAllScenesDirty();

            EditorUtility.DisplayDialog("Convert to TextMeshPro",
                $"Converted {legacy.Count + world.Count} label(s), re-linked {relinked} script slot(s).\n\n" +
                "Check them, then save (Ctrl+S). If the HUD is a prefab, also open the prefab and run this again " +
                "(or use Overrides > Apply All on the HUD in the scene).",
                "OK");
        }

        /// <summary>Swaps one label for TextMeshProUGUI and re-points references. Returns how many references were moved.</summary>
        private static int Replace(Component old, Settings s, List<MonoBehaviour> behaviours)
        {
            var go = old.gameObject;

            // 1. Remember who points at the old label (before it's gone).
            var refs = new List<(SerializedObject so, string path)>();
            int oldId = old.GetInstanceID();
            foreach (var b in behaviours)
            {
                if (b == null || b == old) continue;
                var so = new SerializedObject(b);
                var it = so.GetIterator();
                while (it.Next(true))
                    if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceInstanceIDValue == oldId)
                        refs.Add((so, it.propertyPath));
            }

            // 2. Swap the component (a GameObject can only have one Graphic, so the old one goes first).
            Undo.DestroyObjectImmediate(old);
            var ui = Undo.AddComponent<TextMeshProUGUI>(go);
            if (s.Font != null) ui.font = s.Font;
            ui.text = s.Text;
            ui.fontSize = s.Size;
            ui.enableAutoSizing = s.AutoSize;
            ui.fontSizeMin = s.SizeMin;
            ui.fontSizeMax = s.SizeMax;
            ui.color = s.Color;
            ui.fontStyle = s.Style;
            ui.alignment = s.Alignment;
            ui.textWrappingMode = s.Wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            ui.overflowMode = TextOverflowModes.Overflow; // never hide text just because the box is a bit small
            ui.raycastTarget = s.Raycast;

            // 3. Point the remembered slots at the new label.
            foreach (var (so, path) in refs)
            {
                so.Update();
                so.FindProperty(path).objectReferenceValue = ui;
                so.ApplyModifiedProperties();
            }

            EditorUtility.SetDirty(go);
            Debug.Log($"'{go.name}' is now TextMeshPro - Text (UI){(refs.Count > 0 ? $", re-linked {refs.Count} slot(s)" : "")}", go);
            return refs.Count;
        }

        private static bool InCanvas(Component c) => c.GetComponentInParent<Canvas>(true) != null;

        private static TMP_FontAsset MostUsedFont(StageHandle stage) =>
            stage.FindComponentsOfType<TextMeshProUGUI>()
                .Where(t => t.font != null)
                .GroupBy(t => t.font)
                .OrderByDescending(g => g.Count())
                .Select(g => g.Key)
                .FirstOrDefault();

        private static FontStyles ToTmp(FontStyle style) => style switch
        {
            FontStyle.Bold => FontStyles.Bold,
            FontStyle.Italic => FontStyles.Italic,
            FontStyle.BoldAndItalic => FontStyles.Bold | FontStyles.Italic,
            _ => FontStyles.Normal,
        };

        private static TextAlignmentOptions ToTmp(TextAnchor anchor) => anchor switch
        {
            TextAnchor.UpperLeft => TextAlignmentOptions.TopLeft,
            TextAnchor.UpperCenter => TextAlignmentOptions.Top,
            TextAnchor.UpperRight => TextAlignmentOptions.TopRight,
            TextAnchor.MiddleLeft => TextAlignmentOptions.Left,
            TextAnchor.MiddleRight => TextAlignmentOptions.Right,
            TextAnchor.LowerLeft => TextAlignmentOptions.BottomLeft,
            TextAnchor.LowerCenter => TextAlignmentOptions.Bottom,
            TextAnchor.LowerRight => TextAlignmentOptions.BottomRight,
            _ => TextAlignmentOptions.Center,
        };
    }
}
