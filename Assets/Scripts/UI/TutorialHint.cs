using System.Collections;
using ArrowEscape.Core;
using ArrowEscape.Level;
using ArrowEscape.View;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArrowEscape.UI
{
    /// <summary>
    /// First-level tutorial: a hand taps on an arrow that can escape, with a "Tap to move" line.
    /// It picks a FREE arrow (one CheckMove says escapes), so the first tap always succeeds.
    /// Hides after the first successful tap; after a wrong tap it moves to another free arrow.
    ///
    /// Setup: none (it creates itself, with a placeholder hand). To use your own art:
    ///   right-click the component > Build UI, then swap the Hand image's sprite / move the text.
    /// The hand image should point UP with its fingertip at the top-centre (or set Fingertip Offset).
    /// </summary>
    public class TutorialHint : MonoBehaviour
    {
        [Header("When")]
        [Tooltip("Level indexes (0 = first) that show the hint.")]
        [SerializeField] private int[] showOnLevels = { 0 };
        [Tooltip("Only show it until the player has done it once (saved on the device).")]
        [SerializeField] private bool onlyFirstTime = false;
        [Tooltip("Seconds after the level starts (lets the transition finish).")]
        [SerializeField] private float delay = 0.6f;

        [Header("UI (Build UI creates these)")]
        [Tooltip("Your hand icon, pointing UP. Empty = built-in placeholder hand.")]
        [SerializeField] private Sprite handSprite;
        [Tooltip("Hand height in UI pixels (width follows the sprite's shape).")]
        [SerializeField] private float handSize = 160f;
        [SerializeField, HideInInspector] private Image hand;
        [SerializeField] private TMP_Text label;
        [SerializeField] private string message = "Tap to move";
        [Tooltip("Where the fingertip is, from the hand's centre, in UI pixels. Placeholder: tip at the top.")]
        [SerializeField] private Vector2 fingertipOffset = new Vector2(0f, 70f);
        [Tooltip("Text position relative to the arrow (UI pixels).")]
        [SerializeField] private Vector2 labelOffset = new Vector2(0f, -190f);
        [SerializeField] private TMP_FontAsset font;

        [Header("Tap animation")]
        [SerializeField] private float tapPeriod = 1.1f;
        [SerializeField] private float pressScale = 0.85f;
        [SerializeField] private float liftDistance = 40f;

        private const string DoneKey = "ArrowEscape.TutorialDone";

        private LevelBootstrap _bootstrap;
        private GridView _grid;
        private GameSession _session;
        private Arrow _target;
        private Canvas _canvas;
        private CanvasGroup _group;
        private Coroutine _show;
        private float _t;

        private void Awake()
        {
            _bootstrap = FindFirstObjectByType<LevelBootstrap>();
            _grid = FindFirstObjectByType<GridView>();
            if (hand == null) BuildUI();
            ApplySprite();
            _canvas = hand.rectTransform.parent.GetComponentInParent<Canvas>().rootCanvas;
            _group = GetOrAdd<CanvasGroup>(hand.rectTransform.parent.gameObject);
            _group.blocksRaycasts = false; // taps go straight through to the arrows
            _group.interactable = false;
            Hide();
        }

        private void OnEnable()
        {
            if (_bootstrap == null) return;
            _bootstrap.LevelStarted += OnLevelStarted;
            if (_bootstrap.Session != null) OnLevelStarted(_bootstrap.Session, null, _bootstrap.LevelIndex, 0);
        }

        private void OnDisable()
        {
            if (_bootstrap != null) _bootstrap.LevelStarted -= OnLevelStarted;
            Unbind();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInitialize()
        {
            if (FindFirstObjectByType<TutorialHint>(FindObjectsInactive.Include) == null &&
                FindFirstObjectByType<LevelBootstrap>() != null)
                new GameObject("TutorialHint").AddComponent<TutorialHint>();
        }

        // ---------------------------------------------------------------- session

        private void OnLevelStarted(GameSession session, LevelData data, int index, int count)
        {
            Unbind();
            Hide();
            if (System.Array.IndexOf(showOnLevels, index) < 0) return;
            if (onlyFirstTime && PlayerPrefs.GetInt(DoneKey, 0) == 1) return;

            _session = session;
            _session.Model.ArrowEscaped += OnEscaped;
            _session.Model.ArrowBlocked += OnBlocked;
            _show = StartCoroutine(ShowAfterDelay());
        }

        private void Unbind()
        {
            if (_show != null) { StopCoroutine(_show); _show = null; }
            if (_session == null) return;
            _session.Model.ArrowEscaped -= OnEscaped;
            _session.Model.ArrowBlocked -= OnBlocked;
            _session = null;
        }

        private IEnumerator ShowAfterDelay()
        {
            yield return new WaitForSeconds(delay);
            while (LevelTransition.IsPlaying) yield return null;
            PickTarget();
            if (_target != null) _group.alpha = 1f;
            _show = null;
        }

        private void OnEscaped(MoveResult _)
        {
            PlayerPrefs.SetInt(DoneKey, 1);
            Unbind();
            Hide();
        }

        private void OnBlocked(MoveResult r)
        {
            // Wrong arrow: point at a free one (it may have changed).
            if (_show == null) { PickTarget(); if (_target != null) _group.alpha = 1f; }
        }

        /// <summary>Free arrow closest to the board centre (the easiest one to see).</summary>
        private void PickTarget()
        {
            _target = null;
            if (_session == null) return;
            var m = _session.Model;
            var centre = new Vector2((m.Width - 1) * 0.5f, (m.Height - 1) * 0.5f);
            float best = float.MaxValue;
            foreach (var a in m.Arrows)
            {
                if (m.CheckMove(a).Outcome != MoveOutcome.Escaped) continue;
                float d = (Mid(a) - centre).sqrMagnitude;
                if (d < best) { best = d; _target = a; }
            }
        }

        private static Vector2 Mid(Arrow a)
        {
            // Point on the body a bit behind the head: clearly "on" the arrow.
            int i = Mathf.Min(1, a.Length - 1);
            return Vector2.Lerp(a.Cells[0], a.Cells[i], 0.5f);
        }

        private void Hide()
        {
            _target = null;
            if (_group != null) _group.alpha = 0f;
        }

        // ---------------------------------------------------------------- animation

        private void LateUpdate()
        {
            if (_target == null || _grid == null || _group.alpha <= 0f) return;
            hand.rectTransform.parent.gameObject.SetActive(!PauseMenu.IsPaused); // hidden under the pause menu

            // Arrow -> screen -> canvas point.
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 screen = cam.WorldToScreenPoint(_grid.GridToWorld(Mid(_target)));
            var area = (RectTransform)hand.rectTransform.parent;
            var uiCam = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(area, screen, uiCam, out var at);

            // Tap loop: hover above -> press down (squash) -> lift.
            _t = (_t + Time.unscaledDeltaTime / tapPeriod) % 1f;
            float press = _t < 0.35f ? Mathf.SmoothStep(0f, 1f, _t / 0.35f)
                        : _t < 0.5f ? 1f
                        : 1f - Mathf.SmoothStep(0f, 1f, (_t - 0.5f) / 0.3f);
            float lift = (1f - press) * liftDistance;

            hand.rectTransform.anchoredPosition = at - fingertipOffset + new Vector2(lift * 0.4f, -lift);
            hand.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, pressScale, press);
            if (label != null) label.rectTransform.anchoredPosition = at + labelOffset;
        }

        // ---------------------------------------------------------------- build

        [ContextMenu("Build UI")]
        private void BuildUI()
        {
            // Inside a canvas already (e.g. your HUD)? Use its root canvas, so it fills the screen with the same
            // scaler (a canvas nested in another one is NOT full-screen: that was the confetti bug).
            var host = GetComponentInParent<Canvas>()?.rootCanvas;
            Transform parent;
            if (host != null) parent = host.transform;
            else
            {
                var canvasGo = new GameObject("TutorialCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                canvasGo.transform.SetParent(transform, false);
                var canvas = canvasGo.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                var scaler = canvasGo.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1080f, 1920f);
                scaler.matchWidthOrHeight = 0.5f;
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // never narrower than 1080 on tall phones
                parent = canvasGo.transform;
            }

            var root = new GameObject("TutorialHint", typeof(RectTransform), typeof(Canvas)).GetComponent<RectTransform>();
            root.SetParent(parent, false);
            var layer = root.GetComponent<Canvas>();
            layer.overrideSorting = true;
            layer.sortingOrder = (host != null ? host.sortingOrder : 0) + 4; // above the HUD, below combo/confetti
            root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;

            // ONE normal UI Image. Placeholder sprite is a drawn hand: just drag your own sprite onto it.
            hand = MakeImage("Hand", root, Color.white, HandSprite());
            hand.rectTransform.sizeDelta = new Vector2(128f, 160f);

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelGo.transform.SetParent(root, false);
            var tmp = labelGo.GetComponent<TextMeshProUGUI>();
            tmp.text = message;
            tmp.fontSize = 64f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.outlineWidth = 0.25f;
            tmp.outlineColor = new Color32(0, 0, 0, 200);
            tmp.raycastTarget = false;
            if (font != null) tmp.font = font;
            tmp.rectTransform.sizeDelta = new Vector2(800f, 100f);
            label = tmp;
        }

        private static Image MakeImage(string name, Transform parent, Color c, Sprite s)
        {
            var img = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            img.transform.SetParent(parent, false);
            img.color = c;
            img.sprite = s;
            img.raycastTarget = false;
            return img;
        }

        private void ApplySprite()
        {
            var sprite = handSprite != null ? handSprite : HandSprite();
            hand.sprite = sprite;
            hand.preserveAspect = true;
            float aspect = sprite.rect.width / Mathf.Max(1f, sprite.rect.height);
            hand.rectTransform.sizeDelta = new Vector2(handSize * aspect, handSize);
        }

        private void OnValidate()
        {
            if (hand != null && handSprite != null) ApplySprite();
        }

        private static Sprite _handSprite;
        /// <summary>Placeholder: a palm with one finger pointing up, fingertip near the top.</summary>
        private static Sprite HandSprite()
        {
            if (_handSprite != null) return _handSprite;
            const int w = 128, h = 160;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var skin = new Color(1f, 0.86f, 0.72f);
            var edge = new Color(0.35f, 0.2f, 0.12f);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                // Signed distance (negative = inside): palm circle + finger capsule.
                float palm = Vector2.Distance(p, new Vector2(64f, 48f)) - 44f;
                float fy = Mathf.Clamp(p.y, 60f, 132f);
                float finger = Vector2.Distance(p, new Vector2(64f, fy)) - 17f;
                float d = Mathf.Min(palm, finger);
                float a = Mathf.Clamp01(0.5f - d);                 // anti-aliased outside edge
                float inner = Mathf.Clamp01(-d - 4f);              // 5px dark outline
                var c = Color.Lerp(edge, skin, inner);
                c.a = a;
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            _handSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            return _handSprite;
        }

        private static Sprite _circle;
        private static Sprite Circle()
        {
            if (_circle != null) return _circle;
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(n * 0.5f - d)));
            }
            tex.Apply();
            _circle = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            return _circle;
        }

        private static T GetOrAdd<T>(GameObject go) where T : Component =>
            go.TryGetComponent<T>(out var c) ? c : go.AddComponent<T>();
    }
}
