using System.Collections;
using ArrowEscape.Core;
using ArrowEscape.Level;
using UnityEngine;
using UnityEngine.UI;

namespace ArrowEscape.UI
{
    /// <summary>
    /// Screen-edge glow that flashes when you lose a life (ported from Iron Grid's TurnVignetteFlashUI).
    ///
    /// How it works:
    ///   - Builds its own Overlay canvas with one full-screen Image. The Image's sprite is made in code:
    ///     a white texture that is see-through in the middle and solid at the edges (a vignette).
    ///   - The Image color tints that white, and a CanvasGroup's alpha fades the whole thing:
    ///     quick fade in -> short hold -> slower fade out.
    ///   - It listens to LevelBootstrap.LevelStarted to get each new GameSession, then to
    ///     GameSession.LivesChanged, which only fires when a life is lost.
    ///
    /// Changes from Iron Grid: listens to lives instead of turns, portrait reference resolution,
    /// sits under the HUD (so hearts stay readable), uses unscaled time (a pause mid-flash can't freeze it),
    /// and makes the sprite once instead of on every call.
    ///
    /// Nothing to set up: if the scene has a LevelBootstrap, one is created automatically on Play.
    /// Add it to an object yourself if you want to tweak the values in the Inspector.
    /// Call VignetteFlashUI.Instance.Flash(color) from anywhere for other moments (e.g. a win in green).
    /// </summary>
    public class VignetteFlashUI : MonoBehaviour
    {
        public static VignetteFlashUI Instance { get; private set; }

        [Tooltip("Found automatically if left empty.")]
        [SerializeField] private LevelBootstrap bootstrap;

        [Header("Colors")]
        [Tooltip("Edge glow when a life is lost.")]
        public Color damageColor = new Color(0.95f, 0.15f, 0.20f, 1.0f); // Danger Red

        [Header("Flash Animation Settings")]
        [Range(0.1f, 1.0f)] public float peakAlpha = 0.55f;
        [Tooltip("Seconds to ramp up to peak brightness.")]
        public float fadeInDuration = 0.15f;
        [Tooltip("Seconds to hold at peak brightness.")]
        public float holdDuration = 0.05f;
        [Tooltip("Seconds to smoothly fade back to clear.")]
        public float fadeOutDuration = 0.65f;

        [Header("Vignette Smoothness")]
        [Tooltip("Where the glow starts (0 = screen centre, 1 = edge midpoints). Read once, when the sprite is made.")]
        [Range(0.1f, 0.9f)] public float vignetteInnerRadius = 0.45f;
        [Tooltip("Where the glow is fully solid (corners are at ~1.41).")]
        [Range(0.8f, 2.0f)] public float vignetteOuterRadius = 1.25f;

        [Header("Layering")]
        [Tooltip("Overlay canvases draw in this order. -1 = above the game but under the HUD (default canvas order is 0). " +
                 "Set above your HUD's order (e.g. 90) to glow over the UI too.")]
        public int sortingOrder = -1;

        private Image vignetteImage;
        private CanvasGroup canvasGroup;
        private Coroutine activeFlashRoutine;
        private GameSession session;
        private static Sprite cachedVignetteSprite;

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else if (Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            if (bootstrap == null) bootstrap = FindFirstObjectByType<LevelBootstrap>();
            EnsureVignetteUI();
        }

        // LevelBootstrap starts the first level in Start, after every OnEnable, so the first session isn't missed.
        private void OnEnable()
        {
            if (bootstrap != null) bootstrap.LevelStarted += OnLevelStarted;
        }

        private void OnDisable()
        {
            if (bootstrap != null) bootstrap.LevelStarted -= OnLevelStarted;
            UnbindSession();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>No setup needed: spawns itself in any scene that has a LevelBootstrap.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInitialize()
        {
            if (Instance == null && FindFirstObjectByType<LevelBootstrap>() != null)
                new GameObject("VignetteFlashManager").AddComponent<VignetteFlashUI>();
        }

        // Static state survives Play mode restarts when domain reload is off; start clean.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Instance = null;

        // ---------------------------------------------------------------- hooks

        private void OnLevelStarted(GameSession newSession, LevelData data, int index, int count)
        {
            UnbindSession();
            session = newSession;
            session.LivesChanged += OnLivesChanged;

            // A new level starts clean: no leftover glow from the last mistake.
            if (activeFlashRoutine != null) StopCoroutine(activeFlashRoutine);
            activeFlashRoutine = null;
            if (canvasGroup != null) canvasGroup.alpha = 0f;
        }

        private void UnbindSession()
        {
            if (session != null) session.LivesChanged -= OnLivesChanged;
            session = null;
        }

        private void OnLivesChanged(int livesLeft) => FlashDamage();

        // ---------------------------------------------------------------- flash

        public void FlashDamage() => Flash(damageColor);

        public void Flash(Color color)
        {
            EnsureVignetteUI();
            if (vignetteImage == null || canvasGroup == null) return;

            if (activeFlashRoutine != null) StopCoroutine(activeFlashRoutine);
            activeFlashRoutine = StartCoroutine(FlashRoutine(color));
        }

        private IEnumerator FlashRoutine(Color color)
        {
            vignetteImage.color = new Color(color.r, color.g, color.b, 1.0f);
            float start = canvasGroup.alpha; // a second hit mid-flash ramps up from where it is, no blink

            // 1. Quick fade in
            for (float elapsed = 0f; elapsed < fadeInDuration; elapsed += Time.unscaledDeltaTime)
            {
                canvasGroup.alpha = Mathf.SmoothStep(start, peakAlpha, elapsed / fadeInDuration);
                yield return null;
            }
            canvasGroup.alpha = peakAlpha;

            // 2. Hold peak
            if (holdDuration > 0f) yield return new WaitForSecondsRealtime(holdDuration);

            // 3. Smooth fade out
            for (float elapsed = 0f; elapsed < fadeOutDuration; elapsed += Time.unscaledDeltaTime)
            {
                canvasGroup.alpha = Mathf.SmoothStep(peakAlpha, 0f, elapsed / fadeOutDuration);
                yield return null;
            }

            canvasGroup.alpha = 0f;
            activeFlashRoutine = null;
        }

        // ---------------------------------------------------------------- building the overlay

        private void EnsureVignetteUI()
        {
            if (vignetteImage != null && canvasGroup != null) return;

            // 1. Overlay canvas of its own, so it never depends on (or messes up) the HUD's layout.
            var canvasObj = new GameObject("VignetteCanvas");
            canvasObj.transform.SetParent(transform, false);

            var canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;

            var scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f); // portrait phone
            scaler.matchWidthOrHeight = 0.5f;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // never narrower than 1080 on tall phones

            canvasGroup = canvasObj.AddComponent<CanvasGroup>();
            canvasGroup.alpha = 0f;
            canvasGroup.blocksRaycasts = false; // never steals taps from the grid or buttons
            canvasGroup.interactable = false;

            // 2. Full-screen vignette image, stretched to every edge.
            var imgObj = new GameObject("VignetteOverlay", typeof(RectTransform));
            imgObj.transform.SetParent(canvasObj.transform, false);

            vignetteImage = imgObj.AddComponent<Image>();
            vignetteImage.raycastTarget = false;
            vignetteImage.sprite = GetOrCreateVignetteSprite();
            vignetteImage.type = Image.Type.Simple;

            var rect = vignetteImage.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        /// <summary>White texture, clear in the middle and solid at the edges. Made once and shared.</summary>
        private Sprite GetOrCreateVignetteSprite()
        {
            if (cachedVignetteSprite != null) return cachedVignetteSprite;

            const int size = 256;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "ProceduralVignetteTexture",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };

            var pixels = new Color[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // -1..1 across the texture; stretched to the screen, so it follows the screen's shape.
                    float u = (x - half) / half;
                    float v = (y - half) / half;
                    float dist = Mathf.Sqrt(u * u + v * v);

                    float alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(vignetteInnerRadius, vignetteOuterRadius, dist));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            cachedVignetteSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return cachedVignetteSprite;
        }
    }
}
