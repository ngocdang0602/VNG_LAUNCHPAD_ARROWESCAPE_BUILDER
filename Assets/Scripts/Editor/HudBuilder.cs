using ArrowEscape.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ArrowEscape.EditorTools
{
    /// <summary>
    /// Builds the HUD as an ordinary uGUI hierarchy, wires every GameHud / PauseMenu reference,
    /// and saves it as Assets/Prefabs/HUD.prefab. After that it's a normal UI: change sprites,
    /// fonts, colors and layout by hand.
    ///
    ///   Tools > Arrow Escape > Create HUD
    ///       Builds a whole new HUD in the open scene (delete the old one first).
    ///   Tools > Arrow Escape > Add Pause Menu + Timer to HUD prefab
    ///       Adds the pause button, pause menu and timer to the existing HUD.prefab, keeping
    ///       everything else. Skips pieces that are already there. It runs by itself once per
    ///       project, the first time these scripts compile.
    /// </summary>
    public static class HudBuilder
    {
        private const string PrefabFolder = "Assets/Prefabs";
        private const string HudPrefabPath = PrefabFolder + "/HUD.prefab";

        private static readonly Color ButtonYellow = new Color(0.98f, 0.78f, 0.25f);
        private static readonly Color ButtonRed = new Color(0.93f, 0.42f, 0.42f);
        private static readonly Color BoxColor = new Color(0.13f, 0.14f, 0.18f);

        private static readonly Vector2 TopLeft = new Vector2(0f, 1f), TopRight = new Vector2(1f, 1f);
        private static readonly Vector2 Center = new Vector2(0.5f, 0.5f), Top = new Vector2(0.5f, 1f);

        private static Sprite _panelSprite;
        private static Sprite _circleSprite;

        // ================================================================== full HUD

        [MenuItem("Tools/Arrow Escape/Create HUD")]
        public static void CreateHud()
        {
            LoadStyle();
            EnsureEventSystem();

            // Canvas
            var root = new GameObject("HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f); // portrait phone
            scaler.matchWidthOrHeight = 0.5f;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // never narrower than 1080 on tall phones
            var hud = root.AddComponent<GameHud>();

            // Top bar
            var topBar = Rect("TopBar", root.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), Top, Vector2.zero, new Vector2(0f, 300f));
            var levelLabel = MakeLabel("LevelLabel", topBar, TopLeft, new Vector2(40f, -40f), new Vector2(600f, 80f), 44, TextAlignmentOptions.TopLeft, "Level 1");
            var livesLabel = MakeLabel("LivesLabel", topBar, TopLeft, new Vector2(40f, -120f), new Vector2(400f, 70f), 44, TextAlignmentOptions.TopLeft, "Lives: 3/3");

            var icons = Rect("LifeIcons", topBar, TopLeft, TopLeft, TopLeft, new Vector2(40f, -200f), new Vector2(600f, 80f));
            var row = icons.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 16f;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = false;
            row.childForceExpandWidth = row.childForceExpandHeight = false;

            var lifeTemplate = Rect("LifeIconTemplate", icons, Center, Center, Center, Vector2.zero, new Vector2(70f, 70f));
            var lifeImage = lifeTemplate.gameObject.AddComponent<Image>();
            lifeImage.sprite = _circleSprite;
            lifeImage.color = new Color(1f, 0.35f, 0.4f);
            lifeImage.raycastTarget = false;

            var restart = MakeButton("RestartButton", topBar, TopRight, new Vector2(-170f, -40f), new Vector2(240f, 100f), "Restart", out _);

            // End panel: full-screen dim overlay (also blocks taps) with a box in the middle
            var endPanel = Rect("EndPanel", root.transform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            endPanel.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);

            var box = MakeBox(endPanel, new Vector2(820f, 660f));
            var title = MakeLabel("Title", box, Top, new Vector2(0f, -50f), new Vector2(760f, 110f), 72, TextAlignmentOptions.Center, "Level cleared!");
            var stats = MakeLabel("Stats", box, Top, new Vector2(0f, -170f), new Vector2(760f, 70f), 38, TextAlignmentOptions.Center, "Time: 00:00   Taps: 0   Mistakes: 0");
            var primary = MakeButton("PrimaryButton", box, Center, new Vector2(0f, -40f), new Vector2(560f, 130f), "Next level", out var primaryLabel);
            var secondary = MakeButton("SecondaryButton", box, Center, new Vector2(0f, -200f), new Vector2(560f, 110f), "Replay", out var secondaryLabel);

            // Wire GameHud's private [SerializeField]s (names must match the fields in GameHud.cs)
            var so = new SerializedObject(hud);
            so.FindProperty("bootstrap").objectReferenceValue = Object.FindFirstObjectByType<LevelBootstrap>();
            so.FindProperty("levelLabel").objectReferenceValue = levelLabel;
            so.FindProperty("livesLabel").objectReferenceValue = livesLabel;
            so.FindProperty("restartButton").objectReferenceValue = restart;
            so.FindProperty("lifeIconContainer").objectReferenceValue = icons;
            so.FindProperty("lifeIconTemplate").objectReferenceValue = lifeImage;
            so.FindProperty("endPanel").objectReferenceValue = endPanel.gameObject;
            so.FindProperty("endTitle").objectReferenceValue = title;
            so.FindProperty("endStats").objectReferenceValue = stats;
            so.FindProperty("primaryButton").objectReferenceValue = primary;
            so.FindProperty("primaryLabel").objectReferenceValue = primaryLabel;
            so.FindProperty("secondaryButton").objectReferenceValue = secondary;
            so.FindProperty("secondaryLabel").objectReferenceValue = secondaryLabel;
            so.ApplyModifiedPropertiesWithoutUndo();

            AddPauseMenuAndTimer(root, topBar, hud);

            // Panels stay visible while editing so you can style them; the scripts hide them on Play.
            Undo.RegisterCreatedObjectUndo(root, "Create HUD");

            if (!AssetDatabase.IsValidFolder(PrefabFolder)) AssetDatabase.CreateFolder("Assets", "Prefabs");
            string path = AssetDatabase.GenerateUniqueAssetPath(HudPrefabPath);
            PrefabUtility.SaveAsPrefabAssetAndConnect(root, path, InteractionMode.UserAction);

            EditorSceneManager.MarkSceneDirty(root.scene);
            Selection.activeGameObject = root;
            Debug.Log($"HUD created in the scene and saved as {path}. Save the scene to keep it.");
        }

        // ================================================================== add to existing prefab

        [MenuItem("Tools/Arrow Escape/Add Pause Menu + Timer to HUD prefab")]
        public static void AddToHudPrefabMenu() => AddToHudPrefab(true);

        /// <summary>Runs the upgrade once per project so the new UI shows up without clicking anything.</summary>
        [InitializeOnLoadMethod]
        private static void AddToHudPrefabOnce()
        {
            string key = "ArrowEscape.HudPauseTimer.v1:" + Application.dataPath;
            if (EditorPrefs.GetBool(key)) return;

            EditorApplication.delayCall += () =>
            {
                // Not now? It tries again after the next recompile.
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                if (AddToHudPrefab(false)) EditorPrefs.SetBool(key, true);
            };
        }

        /// <summary>Returns true when the prefab now has the pause menu and timer (added now or already there).</summary>
        private static bool AddToHudPrefab(bool fromMenu)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefabPath) == null)
            {
                if (fromMenu) Debug.LogWarning($"No HUD prefab at {HudPrefabPath}. Use Tools > Arrow Escape > Create HUD instead.");
                return false;
            }

            LoadStyle();
            var root = PrefabUtility.LoadPrefabContents(HudPrefabPath);
            try
            {
                var hud = root.GetComponent<GameHud>();
                var topBar = root.transform.Find("TopBar") as RectTransform;
                if (hud == null || topBar == null)
                {
                    Debug.LogWarning($"{HudPrefabPath} has no GameHud or no TopBar child, so the pause menu and timer were not added.");
                    return false;
                }

                // Make room for the pause button in the top-right corner, left of where it goes.
                var restart = topBar.Find("RestartButton") as RectTransform;
                bool needsPauseButton = topBar.Find("PauseButton") == null;
                if (restart != null && needsPauseButton && restart.anchoredPosition == new Vector2(-40f, -40f))
                    restart.anchoredPosition = new Vector2(-170f, -40f);

                if (!AddPauseMenuAndTimer(root, topBar, hud))
                {
                    if (fromMenu) Debug.Log($"{HudPrefabPath} already has the pause menu and timer.");
                    return true;
                }

                PrefabUtility.SaveAsPrefabAsset(root, HudPrefabPath);
                Debug.Log($"Added PauseButton, TimerLabel and PauseMenu to {HudPrefabPath}. " +
                          "Open the prefab to restyle them. (Tools > Arrow Escape > Add Pause Menu + Timer to HUD prefab re-adds any you delete.)");
                return true;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // ================================================================== pause menu + timer

        /// <summary>Adds whichever of PauseButton, TimerLabel and PauseMenu are missing, and wires them. True if anything changed.</summary>
        private static bool AddPauseMenuAndTimer(GameObject root, RectTransform topBar, GameHud hud)
        {
            bool changed = false;

            // Timer, top-right under the buttons
            var timerTransform = topBar.Find("TimerLabel");
            var timer = timerTransform != null ? timerTransform.GetComponent<TMP_Text>() : null;
            if (timerTransform == null)
            {
                timer = MakeLabel("TimerLabel", topBar, TopRight, new Vector2(-40f, -160f), new Vector2(350f, 80f), 56, TextAlignmentOptions.TopRight, "00:00");
                changed = true;
            }
            var hudSo = new SerializedObject(hud);
            var timerProp = hudSo.FindProperty("timerLabel");
            if (timerProp.objectReferenceValue == null)
            {
                timerProp.objectReferenceValue = timer;
                hudSo.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
            }

            // Pause button, top-right corner
            var pauseButton = topBar.Find("PauseButton")?.GetComponent<Button>();
            if (pauseButton == null)
            {
                pauseButton = MakeButton("PauseButton", topBar, TopRight, new Vector2(-40f, -40f), new Vector2(110f, 100f), "II", out var pauseText);
                pauseText.fontStyle = FontStyles.Bold;
                pauseText.fontSize = 48;
                changed = true;
            }

            // The menu: full-screen dim overlay (blocks taps on the grid) with a box in the middle
            var menuRoot = root.transform.Find("PauseMenu") as RectTransform;
            if (menuRoot == null)
            {
                menuRoot = Rect("PauseMenu", root.transform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
                menuRoot.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);

                var box = MakeBox(menuRoot, new Vector2(820f, 900f));
                MakeLabel("Title", box, Top, new Vector2(0f, -50f), new Vector2(760f, 110f), 72, TextAlignmentOptions.Center, "Paused");
                MakeButton("SoundButton", box, Center, new Vector2(0f, 190f), new Vector2(560f, 120f), "Sound: On", out _);
                MakeButton("HapticsButton", box, Center, new Vector2(0f, 40f), new Vector2(560f, 120f), "Haptics: On", out _);
                MakeButton("ResumeButton", box, Center, new Vector2(0f, -150f), new Vector2(560f, 130f), "Resume", out _);
                var quit = MakeButton("QuitButton", box, Center, new Vector2(0f, -300f), new Vector2(560f, 110f), "Quit", out _);
                quit.targetGraphic.color = ButtonRed;
                menuRoot.gameObject.SetActive(false); // hidden while editing so it doesn't cover the Game view; tick it to style it
                changed = true;
            }
            menuRoot.SetAsLastSibling(); // drawn above the end panel

            var menu = root.GetComponent<PauseMenu>();
            if (menu == null)
            {
                menu = root.AddComponent<PauseMenu>();
                changed = true;
            }

            // Wire only what's empty, so hand-made changes to the references are kept.
            var box2 = menuRoot.Find("Box");
            var so = new SerializedObject(menu);
            changed |= Wire(so, "pauseButton", pauseButton);
            changed |= Wire(so, "panel", menuRoot.gameObject);
            changed |= Wire(so, "soundButton", FindIn<Button>(box2, "SoundButton"));
            changed |= Wire(so, "soundLabel", FindIn<TMP_Text>(box2, "SoundButton/Label"));
            changed |= Wire(so, "hapticsButton", FindIn<Button>(box2, "HapticsButton"));
            changed |= Wire(so, "hapticsLabel", FindIn<TMP_Text>(box2, "HapticsButton/Label"));
            changed |= Wire(so, "resumeButton", FindIn<Button>(box2, "ResumeButton"));
            changed |= Wire(so, "quitButton", FindIn<Button>(box2, "QuitButton"));
            so.ApplyModifiedPropertiesWithoutUndo();

            return changed;
        }

        private static bool Wire(SerializedObject so, string field, Object value)
        {
            var prop = so.FindProperty(field);
            if (prop == null || prop.objectReferenceValue != null || value == null) return false;
            prop.objectReferenceValue = value;
            return true;
        }

        private static T FindIn<T>(Transform parent, string path) where T : Component
        {
            var t = parent != null ? parent.Find(path) : null;
            return t != null ? t.GetComponent<T>() : null;
        }

        // ================================================================== helpers

        private static void LoadStyle()
        {
            _panelSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"); // rounded, 9-sliced
            _circleSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
        }

        private static void EnsureEventSystem()
        {
            if (Object.FindFirstObjectByType<EventSystem>() != null) return;
            // The project uses the new Input System only, so the UI needs InputSystemUIInputModule.
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            Undo.RegisterCreatedObjectUndo(es, "Create EventSystem");
        }

        private static RectTransform MakeBox(Transform parent, Vector2 size)
        {
            var box = Rect("Box", parent, Center, Center, Center, Vector2.zero, size);
            var image = box.gameObject.AddComponent<Image>();
            image.sprite = _panelSprite;
            image.type = Image.Type.Sliced;
            image.color = BoxColor;
            return box;
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax,
                                          Vector2 pivot, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            return rt;
        }

        private static TextMeshProUGUI MakeLabel(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size,
                                      int fontSize, TextAlignmentOptions alignment, string text)
        {
            var rt = Rect(name, parent, anchor, anchor, anchor, position, size);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>(); // font = the default from TMP Settings
            t.fontSize = fontSize;
            t.alignment = alignment;
            t.color = Color.white;
            t.text = text;
            t.raycastTarget = false;
            return t;
        }

        private static Button MakeButton(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size,
                                         string text, out TextMeshProUGUI label)
        {
            var rt = Rect(name, parent, anchor, anchor, anchor, position, size);
            var image = rt.gameObject.AddComponent<Image>();
            image.sprite = _panelSprite;
            image.type = Image.Type.Sliced;
            image.color = ButtonYellow;
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;

            label = MakeLabel("Label", rt, Center, Vector2.zero, size, 44, TextAlignmentOptions.Center, text);
            label.color = new Color(0.12f, 0.12f, 0.12f);
            return button;
        }
    }
}
