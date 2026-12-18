using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ArrowEscape.UI
{
    /// <summary>
    /// Boot loading screen: shows your splash art + a progress bar while the game scene loads in the
    /// background, stays up at least Min Display Time, then fades out OVER the loaded scene.
    ///
    /// Setup (once):
    ///   1. File > New Scene (Basic), save it as Assets/Scenes/Boot.unity.
    ///   2. Create an empty object, Add Component > Loading Screen. Drag your splash into Splash Art.
    ///   3. File > Build Profiles > Scene List: add Boot and drag it to the TOP (index 0), then your game scene.
    ///   4. Set Next Scene to the game scene's name (later: "MainMenu").
    /// No canvas or objects needed; it builds its own UI when the game starts.
    /// </summary>
    public class LoadingScreen : MonoBehaviour
    {
        [Header("What to load")]
        [Tooltip("Scene name to load (must be in the Build Profile's scene list).")]
        [SerializeField] private string nextScene = "SampleScene";
        [Tooltip("Shortest time the splash stays FULLY visible (after fading in), in seconds, even if loading is instant.")]
        [SerializeField] private float minDisplayTime = 2f;
        [Tooltip("Extra pause on the full bar before fading out, so players see it reach 100%.")]
        [SerializeField] private float holdAtFull = 0.3f;
        [SerializeField] private float fadeInTime = 0.3f;
        [SerializeField] private float fadeOutTime = 0.5f;

        [Header("Look")]
        [Tooltip("Your splash art. Empty = just the background color.")]
        [SerializeField] private Sprite splashArt;
        [Tooltip("Fill = covers the screen (may crop the edges). Off = whole image visible (bars at the sides).")]
        [SerializeField] private bool fillScreen = true;
        [SerializeField] private Color backgroundColor = new Color(0.08f, 0.09f, 0.12f);

        [Header("Progress bar")]
        [SerializeField] private bool showProgressBar = true;
        [Tooltip("Optional sprites (e.g. your rounded UISprite). Empty = plain bars.")]
        [SerializeField] private Sprite barBackSprite;
        [SerializeField] private Sprite barFillSprite;
        [SerializeField] private Color barBackColor = new Color(0f, 0f, 0f, 0.45f);
        [SerializeField] private Color barFillColor = new Color(1f, 0.78f, 0.25f);
        [Tooltip("Bar size in UI pixels (reference 1080x1920).")]
        [SerializeField] private Vector2 barSize = new Vector2(600f, 28f);
        [Tooltip("Distance of the bar from the bottom of the screen.")]
        [SerializeField] private float barFromBottom = 220f;

        [Header("Text")]
        [Tooltip("Empty = no text. {0} = percent, e.g. \"Loading... {0}%\".")]
        [SerializeField] private string loadingText = "Loading...";
        [SerializeField] private TMP_FontAsset font;
        [SerializeField] private float fontSize = 44f;
        [SerializeField] private Color textColor = Color.white;

        [Header("Your own canvas (optional)")]
        [Tooltip("A canvas you designed for the loading screen (right-click this component > Build UI makes one to edit).\n" +
                 "Empty = built automatically from the settings above.")]
        [SerializeField] private Canvas screenCanvas;
        [Tooltip("Image whose Fill Amount shows progress (Image Type = Filled). Optional.")]
        [SerializeField] private Image progressFill;
        [Tooltip("Text showing Loading Text (use {0} for percent). Optional.")]
        [SerializeField] private TMP_Text progressLabel;

        private CanvasGroup _group;
        private Image _fill;
        private TMP_Text _label;

        private void Start() => StartCoroutine(Run());

        private IEnumerator Run()
        {
            GameObject root;
            if (screenCanvas != null)
            {
                root = screenCanvas.gameObject;
                _fill = progressFill;
                _label = progressLabel;
                if (_fill != null) _fill.fillAmount = 0f;
                _group = root.TryGetComponent<CanvasGroup>(out var g) ? g : root.AddComponent<CanvasGroup>();
                _group.alpha = 0f;
                _group.blocksRaycasts = true;
                if (screenCanvas.sortingOrder < 1000) screenCanvas.sortingOrder = 1000; // over the next scene's UI
            }
            else root = BuildUI();
            // Keep the UI AND this script alive across the scene change: loading the next scene unloads the
            // Boot scene, which would otherwise destroy this component mid-way and leave the splash stuck.
            root.transform.SetParent(transform, false);
            transform.SetParent(null);
            DontDestroyOnLoad(gameObject);

            yield return Fade(0f, 1f, fadeInTime);
            float start = Time.unscaledTime; // the minimum time counts from when the splash is fully shown

            AsyncOperation op = null;
            if (Application.CanStreamedLevelBeLoaded(nextScene))
            {
                op = SceneManager.LoadSceneAsync(nextScene);
                op.allowSceneActivation = false; // hold at 90% until the minimum time has passed
            }
            else
            {
                Debug.LogError($"LoadingScreen: scene '{nextScene}' isn't in the Build Profile's scene list.", this);
            }

            float shown = 0f;
            while (true)
            {
                float loadProgress = op == null ? 1f : Mathf.Clamp01(op.progress / 0.9f); // Unity stops at 0.9 until activation
                float timeProgress = minDisplayTime <= 0f ? 1f : Mathf.Clamp01((Time.unscaledTime - start) / minDisplayTime);
                float target = Mathf.Min(loadProgress, timeProgress);
                shown = Mathf.MoveTowards(shown, target, Time.unscaledDeltaTime * 2f); // smooth, never jumps back
                SetProgress(shown);
                if (shown >= 1f) break;
                yield return null;
            }
            yield return new WaitForSecondsRealtime(holdAtFull);

            if (op != null)
            {
                op.allowSceneActivation = true;
                while (!op.isDone) yield return null;
            }
            yield return null; // let the new scene draw its first frame under us
            yield return Fade(1f, 0f, fadeOutTime);
            // Remove only the splash UI and this component. If other components share this object (e.g. a
            // SoundManager that must keep running in the game scene), the object stays; if not, it goes too.
            Destroy(root);
            if (GetComponents<Component>().Length <= 2) Destroy(gameObject); // just Transform + this
            else Destroy(this);
        }

        private void SetProgress(float t)
        {
            if (_fill != null) _fill.fillAmount = t;
            if (_label != null && loadingText.Contains("{0}")) _label.text = string.Format(loadingText, Mathf.RoundToInt(t * 100f));
        }

        private IEnumerator Fade(float from, float to, float time)
        {
            for (float t = 0f; t < time; t += Time.unscaledDeltaTime)
            {
                _group.alpha = Mathf.Lerp(from, to, t / time);
                yield return null;
            }
            _group.alpha = to;
        }

        // ---------------------------------------------------------------- UI

#if UNITY_EDITOR
        /// <summary>Creates the loading canvas in the scene so you can lay it out by hand (splash, bar, text).</summary>
        [ContextMenu("Build UI")]
        private void BuildUIInEditor()
        {
            if (screenCanvas != null &&
                !UnityEditor.EditorUtility.DisplayDialog("Build UI", "A canvas is already assigned. Build a new one?", "Build", "Cancel"))
                return;
            var root = BuildUI();
            root.transform.SetParent(transform, false);
            _group.alpha = 1f; // visible while editing; it fades in from 0 when the game runs
            screenCanvas = root.GetComponent<Canvas>();
            progressFill = _fill;
            progressLabel = _label;
            UnityEditor.Undo.RegisterCreatedObjectUndo(root, "Build Loading UI");
            UnityEditor.EditorUtility.SetDirty(this);
        }
#endif

        private GameObject BuildUI()
        {
            var go = new GameObject("LoadingScreen", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                                    typeof(GraphicRaycaster), typeof(CanvasGroup));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000; // above everything, including the next scene's UI while fading
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // never narrower than 1080 on tall phones
            _group = go.GetComponent<CanvasGroup>();
            _group.alpha = 0f;
            _group.blocksRaycasts = true; // no taps reach the game until it's gone

            var bg = MakeImage("Background", go.transform, backgroundColor, null);
            Stretch(bg.rectTransform);

            if (splashArt != null)
            {
                var art = MakeImage("Splash", go.transform, Color.white, splashArt);
                Stretch(art.rectTransform);
                var fitter = art.gameObject.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = fillScreen ? AspectRatioFitter.AspectMode.EnvelopeParent
                                               : AspectRatioFitter.AspectMode.FitInParent;
                fitter.aspectRatio = splashArt.rect.width / splashArt.rect.height;
            }

            if (showProgressBar)
            {
                var back = MakeImage("BarBack", go.transform, barBackColor, barBackSprite);
                Place(back.rectTransform, barSize, barFromBottom);
                if (barBackSprite != null) back.type = Image.Type.Sliced;

                _fill = MakeImage("BarFill", back.transform, barFillColor, barFillSprite);
                Stretch(_fill.rectTransform);
                _fill.type = Image.Type.Filled;          // fillAmount works on Filled images
                _fill.fillMethod = Image.FillMethod.Horizontal;
                _fill.fillOrigin = (int)Image.OriginHorizontal.Left;
                _fill.fillAmount = 0f;
            }

            if (!string.IsNullOrEmpty(loadingText))
            {
                var labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                labelGo.transform.SetParent(go.transform, false);
                var tmp = labelGo.GetComponent<TextMeshProUGUI>();
                if (font != null) tmp.font = font;
                tmp.fontSize = fontSize;
                tmp.color = textColor;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                tmp.raycastTarget = false;
                tmp.text = string.Format(loadingText, 0);
                Place(tmp.rectTransform, new Vector2(900f, 80f), barFromBottom + barSize.y + 50f);
                _label = tmp;
            }
            return go;
        }

        private static Image MakeImage(string name, Transform parent, Color color, Sprite sprite)
        {
            var img = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            img.transform.SetParent(parent, false);
            img.color = color;
            img.sprite = sprite;
            img.raycastTarget = false;
            return img;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        /// <summary>Centred horizontally, a fixed distance up from the bottom edge.</summary>
        private static void Place(RectTransform rt, Vector2 size, float fromBottom)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = new Vector2(0f, fromBottom);
        }
    }
}
