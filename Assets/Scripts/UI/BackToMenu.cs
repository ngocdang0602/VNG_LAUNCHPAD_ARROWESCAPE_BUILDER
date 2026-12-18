using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ArrowEscape.UI
{
    /// <summary>
    /// "Back" button -> confirm panel -> Yes quits the game (no main menu), No closes the panel.
    ///
    /// Setup: put this on the HUD root (an object that stays active), right-click the component >
    /// "Build UI" to create the button and panel, then restyle them. Or make your own and drag them in.
    /// While the panel is open the game is frozen (Time.timeScale = 0), so the timer and combo wait.
    /// </summary>
    public class BackToMenu : MonoBehaviour
    {
        [Tooltip("Exact name of the menu scene (as in the Scene List of Build Profiles).")]

        [Header("Parts")]
        [SerializeField] private Button backButton;
        [Tooltip("The confirm panel. Hidden on Play; shown by the back button.")]
        [SerializeField] private GameObject confirmPanel;
        public GameObject ConfirmPanel => confirmPanel;
        [SerializeField] private Button yesButton;
        [SerializeField] private Button noButton;

        [Header("Build UI")]
        [Tooltip("Font for Build UI. Empty = TMP's default font.")]
        [SerializeField] private TMP_FontAsset font;

        [Space]
        [Tooltip("Extra things to do right before leaving (save progress, stop music...).")]
        public UnityEvent onLeaving = new UnityEvent();

        [Tooltip("Phone Back button (Android's ◁ arrow; Escape on a keyboard) opens this confirm panel.")]
        [SerializeField] private bool phoneBackButtonOpensPanel = true;

        public bool IsOpen => confirmPanel != null && confirmPanel.activeSelf;
        /// <summary>True while a BackToMenu is listening to Back/Escape, so PauseMenu leaves that key alone.</summary>
        public static bool HandlesBackKey { get; private set; }

        private float _timeScaleBefore = 1f;
        private PauseMenu _pauseMenu;

        private void OnEnable() => HandlesBackKey = phoneBackButtonOpensPanel;

        // Static state survives Play mode restarts when domain reload is off; start clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => HandlesBackKey = false;

        /// <summary>
        /// Back pressed:  confirm open -> close it (Stay)  |  pause menu open -> resume  |  playing -> open confirm.
        /// One step per press, like most phone games. Android's Back button arrives as the Escape key.
        /// </summary>
        private void Update()
        {
            if (!phoneBackButtonOpensPanel) return;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null || !kb.escapeKey.wasPressedThisFrame) return;

            if (IsOpen) Close();
            else if (PauseMenu.IsPaused && _pauseMenu != null) _pauseMenu.Resume();
            else Open();
        }

        private void Awake()
        {
            _pauseMenu = FindFirstObjectByType<PauseMenu>();
            if (confirmPanel != null) confirmPanel.SetActive(false);
            if (backButton != null) backButton.onClick.AddListener(Open);
            if (yesButton != null) yesButton.onClick.AddListener(Leave);
            if (noButton != null) noButton.onClick.AddListener(Close);
        }

        private void OnDisable()
        {
            HandlesBackKey = false; // give the key back to PauseMenu
            if (IsOpen) Close();    // never leave the game frozen
        }

        // Public so they can also be used from any Button's OnClick.
        public void Open()
        {
            if (confirmPanel == null || IsOpen) return;
            _timeScaleBefore = Time.timeScale;
            Time.timeScale = 0f;
            confirmPanel.SetActive(true);
            confirmPanel.transform.SetAsLastSibling(); // drawn above the rest of the HUD
        }

        public void Close()
        {
            if (confirmPanel != null) confirmPanel.SetActive(false);
            Time.timeScale = _timeScaleBefore > 0f ? _timeScaleBefore : 1f;
        }

        /// <summary>Quits the game (there is no main menu to go back to). In the editor it stops Play mode.</summary>
        public void Leave()
        {
            onLeaving.Invoke();
            Time.timeScale = 1f;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---------------------------------------------------------------- Build UI

        [ContextMenu("Build UI")]
        private void BuildUI()
        {
            var canvas = GetComponentInParent<Canvas>(true);
            if (canvas == null)
            {
                Debug.LogWarning("BackToMenu: put this on an object inside a Canvas (e.g. the HUD) before Build UI.", this);
                return;
            }
            var root = canvas.transform;

            // Back button: top-left corner.
            backButton = MakeButton("BackButton", root, new Vector2(0f, 1f), new Vector2(40f, -40f), new Vector2(170f, 100f),
                                    "Back", new Color(0.98f, 0.78f, 0.25f));

            // Confirm panel: full-screen dim (blocks taps on the grid) + box in the middle.
            var panel = Rect("BackConfirmPanel", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            panel.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.65f);
            confirmPanel = panel.gameObject;

            var box = Rect("Box", panel, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820f, 520f));
            var boxImage = box.gameObject.AddComponent<Image>();
            boxImage.color = new Color(0.13f, 0.14f, 0.18f);

            var title = Label("Title", box, "Quit the game?", 64f);
            var tr = title.rectTransform;
            tr.anchorMin = tr.anchorMax = tr.pivot = new Vector2(0.5f, 1f);
            tr.anchoredPosition = new Vector2(0f, -60f);
            tr.sizeDelta = new Vector2(760f, 100f);

            var note = Label("Note", box, "Your progress on this level will be lost.", 36f);
            var nr = note.rectTransform;
            nr.anchorMin = nr.anchorMax = nr.pivot = new Vector2(0.5f, 1f);
            nr.anchoredPosition = new Vector2(0f, -170f);
            nr.sizeDelta = new Vector2(760f, 80f);

            yesButton = MakeButton("YesButton", box, new Vector2(0.5f, 0f), new Vector2(-190f, 60f), new Vector2(320f, 120f),
                                   "Leave", new Color(0.93f, 0.42f, 0.42f));
            noButton = MakeButton("NoButton", box, new Vector2(0.5f, 0f), new Vector2(190f, 60f), new Vector2(320f, 120f),
                                  "Stay", new Color(0.45f, 0.85f, 0.5f));
            // Centre the two buttons on their x position.
            ((RectTransform)yesButton.transform).pivot = ((RectTransform)noButton.transform).pivot = new Vector2(0.5f, 0f);

            panel.gameObject.SetActive(false); // hidden while editing so it doesn't cover the Game view; tick it to style it

#if UNITY_EDITOR
            UnityEditor.Undo.RegisterCreatedObjectUndo(backButton.gameObject, "Build Back UI");
            UnityEditor.Undo.RegisterCreatedObjectUndo(panel.gameObject, "Build Back UI");
            UnityEditor.EditorUtility.SetDirty(this);
            if (gameObject.scene.IsValid()) UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
#endif
        }

        private Button MakeButton(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, string text, Color color)
        {
            var rt = Rect(name, parent, anchor, anchor, anchor, position, size);
            var image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            var button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;

            var label = Label("Label", rt, text, 44f);
            label.color = new Color(0.12f, 0.12f, 0.12f);
            var lr = label.rectTransform;
            lr.anchorMin = Vector2.zero;
            lr.anchorMax = Vector2.one;
            lr.offsetMin = lr.offsetMax = Vector2.zero;
            return button;
        }

        private TextMeshProUGUI Label(string name, Transform parent, string text, float size)
        {
            var rt = Rect(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(300f, 80f));
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.text = text;
            t.fontSize = size;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            return t;
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
                                          Vector2 position, Vector2 size)
        {
            var rt = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            return rt;
        }
    }
}
