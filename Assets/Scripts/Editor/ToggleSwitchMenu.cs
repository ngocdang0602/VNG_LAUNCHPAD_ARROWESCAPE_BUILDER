using ArrowEscape.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace ArrowEscape.EditorTools
{
    /// <summary>
    /// Right-click a UI object in the Hierarchy > UI > Toggle Switch (Arrow Escape).
    /// Creates a ready-wired switch: a pill-shaped track with a round knob. Swap the sprites afterwards.
    /// </summary>
    public static class ToggleSwitchMenu
    {
        [MenuItem("GameObject/UI/Toggle Switch (Arrow Escape)", false, 2031)]
        private static void Create(MenuCommand command)
        {
            var parent = (command.context as GameObject)?.transform ?? Selection.activeTransform;
            if (parent == null || parent.GetComponentInParent<Canvas>() == null)
            {
                EditorUtility.DisplayDialog("Toggle Switch", "Select an object inside a Canvas first.", "OK");
                return;
            }

            // Track: rounded UI sprite, 9-sliced. A low Pixels Per Unit Multiplier makes the corners
            // bigger, so the ends become half-circles (a pill) instead of slightly rounded corners.
            var root = new GameObject("ToggleSwitch", typeof(RectTransform), typeof(Image), typeof(ToggleSwitch));
            var rt = (RectTransform)root.transform;
            rt.SetParent(parent, false);
            rt.sizeDelta = new Vector2(150f, 76f);
            var track = root.GetComponent<Image>();
            track.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            track.type = Image.Type.Sliced;
            track.pixelsPerUnitMultiplier = 0.25f;

            // Knob: a white circle in the middle; ToggleSwitch slides it left/right.
            var knobGo = new GameObject("Knob", typeof(RectTransform), typeof(Image));
            var knob = (RectTransform)knobGo.transform;
            knob.SetParent(rt, false);
            knob.sizeDelta = new Vector2(64f, 64f);
            var knobImage = knobGo.GetComponent<Image>();
            knobImage.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            knobImage.raycastTarget = false; // the track catches the tap

            var so = new SerializedObject(root.GetComponent<ToggleSwitch>());
            so.FindProperty("track").objectReferenceValue = track;
            so.FindProperty("knob").objectReferenceValue = knob;
            so.FindProperty("knobGraphic").objectReferenceValue = knobImage;
            so.ApplyModifiedPropertiesWithoutUndo();

            Undo.RegisterCreatedObjectUndo(root, "Create Toggle Switch");
            Selection.activeGameObject = root;
        }
    }
}
