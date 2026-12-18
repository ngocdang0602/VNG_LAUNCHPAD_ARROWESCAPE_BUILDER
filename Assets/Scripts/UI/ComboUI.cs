using System;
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
    /// Shows the combo that GameSession counts (arrows cleared quickly one after another):
    ///   - a "x5" counter that pops each time it goes up, with a bar draining toward the timeout
    ///   - a word (Good / Great / Awesome / Amazing) at milestones, popping up near the arrow that did it
    ///
    /// Setup: none. If the scene has no ComboUI, one is created on Play and builds its own UI.
    /// To restyle: add ComboUI to an empty object, right-click the component > "Build UI", then change
    /// fonts / sprites / layout of what it made. Words and milestones are in the Inspector (Milestones).
    /// </summary>
    public class ComboUI : MonoBehaviour
    {
        [Serializable]
        public class Milestone
        {
            [Min(2)] public int combo = 3;
            public string word = "Good";
            public Color color = Color.white;
        }

        [Tooltip("Found automatically if left empty.")]
        [SerializeField] private LevelBootstrap bootstrap;
        [Tooltip("Used to place words near the arrow. Found automatically if left empty.")]
        [SerializeField] private GridView gridView;

        [Header("Parts (made by Build UI)")]
        [SerializeField] private RectTransform counterRoot;
        [SerializeField] private TMP_Text counterLabel;
        [Tooltip("Shrinks from full to empty as the combo window runs out. Filled Image = uses Fill Amount, otherwise scales X.")]
        [SerializeField] private Image counterBar;
        [SerializeField] private TMP_Text wordLabel;

        [Header("Counter")]
        [SerializeField] private string counterFormat = "x{0}";
        [Tooltip("Counter shows from this combo up.")]
        [SerializeField, Min(1)] private int showCounterFrom = 2;

        [Header("Milestones (word pops up when the combo reaches these)")]
        [SerializeField] private Milestone[] milestones =
        {
            new Milestone { combo = 3, word = "Good", color = Color.white },
            new Milestone { combo = 5, word = "Great", color = new Color(0.45f, 1f, 0.55f) },
            new Milestone { combo = 8, word = "Awesome", color = new Color(0.45f, 0.78f, 1f) },
            new Milestone { combo = 12, word = "Amazing", color = new Color(1f, 0.82f, 0.25f) },
        };
        [Tooltip("After the last milestone, show its word again every N more. 0 = don't repeat.")]
        [SerializeField, Min(0)] private int repeatLastEvery = 4;

        [Header("Word")]
        [Tooltip("Off: the word appears exactly where you placed the Word object in the editor.\n" +
                 "On: it pops up near the arrow that reached the milestone (plus Word Offset).")]
        [SerializeField] private bool wordFollowsArrow = false;
        [Tooltip("Only used when Word Follows Arrow is on: shift from the arrow's head, in UI pixels.")]
        [SerializeField] private Vector2 wordOffset = new Vector2(0f, 120f);
        [SerializeField] private float wordHold = 0.45f;
        [SerializeField] private float wordFadeTime = 0.3f;
        [SerializeField] private float wordRise = 60f;

        [Header("Build UI")]
        [Tooltip("Font for Build UI. Empty = TMP's default font.")]
        [SerializeField] private TMP_FontAsset font;

        private GameSession _session;
        private CanvasGroup _group;
        private Coroutine _wordRoutine, _popRoutine;
        private Vector3 _counterScale = Vector3.one;
        private Vector3 _wordHome;   // where the Word object was placed in the editor (localPosition)
        private Vector3 _wordScale = Vector3.one;

        private void Awake()
        {
            if (bootstrap == null) bootstrap = FindFirstObjectByType<LevelBootstrap>();
            if (gridView == null) gridView = FindFirstObjectByType<GridView>();
            if (counterLabel == null || wordLabel == null) BuildUI();

            _group = GetComponent<CanvasGroup>();
            if (counterRoot != null) _counterScale = counterRoot.localScale;
            if (wordLabel != null)
            {
                _wordHome = wordLabel.rectTransform.localPosition;
                _wordScale = wordLabel.rectTransform.localScale;
            }
            HideAll();
        }

        private void OnEnable()
        {
            if (bootstrap != null) bootstrap.LevelStarted += OnLevelStarted;
        }

        private void OnDisable()
        {
            if (bootstrap != null) bootstrap.LevelStarted -= OnLevelStarted;
            Unbind();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoInitialize()
        {
            if (FindFirstObjectByType<ComboUI>() == null && FindFirstObjectByType<LevelBootstrap>() != null)
                new GameObject("ComboUI").AddComponent<ComboUI>();
        }

        // ---------------------------------------------------------------- session

        private void OnLevelStarted(GameSession session, LevelData data, int index, int count)
        {
            Unbind();
            _session = session;
            _session.ComboChanged += OnComboChanged;
            HideAll();
        }

        private void Unbind()
        {
            if (_session != null) _session.ComboChanged -= OnComboChanged;
            _session = null;
        }

        private void Update()
        {
            // Hidden under the pause menu.
            if (_group != null) _group.alpha = PauseMenu.IsPaused ? 0f : 1f;

            if (_session == null || counterBar == null || !counterBar.gameObject.activeInHierarchy) return;
            float left = _session.ComboTimeLeft01;
            if (counterBar.type == Image.Type.Filled) counterBar.fillAmount = left;
            else counterBar.rectTransform.localScale = new Vector3(left, 1f, 1f);
        }

        private void OnComboChanged(int combo, Arrow arrow)
        {
            bool show = combo >= showCounterFrom;
            if (counterRoot != null) counterRoot.gameObject.SetActive(show);
            if (!show) return;

            if (counterLabel != null) counterLabel.text = string.Format(counterFormat, combo);
            if (_popRoutine != null) StopCoroutine(_popRoutine);
            _popRoutine = StartCoroutine(PopCounter());

            var milestone = MilestoneFor(combo);
            if (milestone != null) ShowWord(milestone, arrow);
        }

        private Milestone MilestoneFor(int combo)
        {
            if (milestones == null || milestones.Length == 0) return null;
            Milestone last = null;
            foreach (var m in milestones)
            {
                if (m.combo == combo) return m;
                if (last == null || m.combo > last.combo) last = m;
            }
            if (repeatLastEvery > 0 && combo > last.combo && (combo - last.combo) % repeatLastEvery == 0) return last;
            return null;
        }

        // ---------------------------------------------------------------- animation

        private IEnumerator PopCounter()
        {
            const float duration = 0.15f;
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                counterRoot.localScale = _counterScale * Mathf.Lerp(1.3f, 1f, t / duration);
                yield return null;
            }
            counterRoot.localScale = _counterScale;
            _popRoutine = null;
        }

        private void ShowWord(Milestone milestone, Arrow arrow)
        {
            if (wordLabel == null) return;
            if (_wordRoutine != null) StopCoroutine(_wordRoutine);

            wordLabel.text = milestone.word;
            wordLabel.color = milestone.color;
            // localPosition (not anchoredPosition): it doesn't depend on the label's anchors, so it matches the editor exactly.
            wordLabel.rectTransform.localPosition = WordPosition(arrow);
            _wordRoutine = StartCoroutine(WordRoutine(milestone.color));
        }

        /// <summary>Where you placed it in the editor, or above the arrow's head (kept inside the screen).</summary>
        private Vector3 WordPosition(Arrow arrow)
        {
            var parent = wordLabel.rectTransform.parent as RectTransform;
            var cam = Camera.main;
            if (!wordFollowsArrow || arrow == null || gridView == null || cam == null || parent == null) return _wordHome;

            Vector2 screen = cam.WorldToScreenPoint(gridView.GridToWorld(arrow.Head));
            // Overlay canvas -> no camera. 'local' is relative to the parent's pivot, same space as localPosition.
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, null, out var local)) return _wordHome;

            local += wordOffset;
            var r = parent.rect;
            var half = wordLabel.rectTransform.rect.size * 0.5f;
            local.x = Mathf.Clamp(local.x, r.xMin + half.x, r.xMax - half.x);
            local.y = Mathf.Clamp(local.y, r.yMin + half.y, r.yMax - half.y);
            return new Vector3(local.x, local.y, _wordHome.z);
        }

        private IEnumerator WordRoutine(Color color)
        {
            var rt = wordLabel.rectTransform;
            var start = rt.localPosition;
            wordLabel.gameObject.SetActive(true);

            // Pop in: 0 -> 1.25 -> 1 (relative to the scale you gave it)
            const float popTime = 0.18f;
            for (float t = 0f; t < popTime; t += Time.deltaTime)
            {
                float k = t / popTime;
                float s = k < 0.6f ? Mathf.Lerp(0f, 1.25f, k / 0.6f) : Mathf.Lerp(1.25f, 1f, (k - 0.6f) / 0.4f);
                rt.localScale = _wordScale * s;
                yield return null;
            }
            rt.localScale = _wordScale;

            yield return new WaitForSeconds(wordHold);

            // Rise and fade out
            for (float t = 0f; t < wordFadeTime; t += Time.deltaTime)
            {
                float k = t / wordFadeTime;
                rt.localPosition = start + new Vector3(0f, wordRise * k, 0f);
                wordLabel.color = new Color(color.r, color.g, color.b, color.a * (1f - k));
                yield return null;
            }

            wordLabel.gameObject.SetActive(false);
            rt.localPosition = _wordHome;
            rt.localScale = _wordScale;
            wordLabel.color = color;
            _wordRoutine = null;
        }

        private void HideAll()
        {
            if (_wordRoutine != null) StopCoroutine(_wordRoutine);
            if (_popRoutine != null) StopCoroutine(_popRoutine);
            _wordRoutine = _popRoutine = null;
            if (counterRoot != null)
            {
                counterRoot.localScale = _counterScale;
                counterRoot.gameObject.SetActive(false);
            }
            if (wordLabel != null)
            {
                // Interrupted mid-animation (new level): put it back where you placed it.
                if (_wordScale != Vector3.zero)
                {
                    wordLabel.rectTransform.localPosition = _wordHome;
                    wordLabel.rectTransform.localScale = _wordScale;
                }
                wordLabel.gameObject.SetActive(false);
            }
        }

        // ---------------------------------------------------------------- building

        /// <summary>Makes an overlay canvas with the counter, its bar and the word label. Safe to run again (rebuilds).</summary>
        [ContextMenu("Build UI")]
        private void BuildUI()
        {
            var old = transform.Find("ComboCanvasContent");
            if (old != null) DestroyNow(old.gameObject);

            if (!TryGetComponent<Canvas>(out var canvas))
            {
                canvas = gameObject.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 5; // above the HUD (0)
                var scaler = gameObject.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1080f, 1920f);
                scaler.matchWidthOrHeight = 0.5f;
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // never narrower than 1080 on tall phones
            }
            if (!TryGetComponent<CanvasGroup>(out var group)) group = gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false; // never steals taps
            group.interactable = false;

            var content = NewRect("ComboCanvasContent", transform);
            content.anchorMin = Vector2.zero;
            content.anchorMax = Vector2.one;
            content.offsetMin = content.offsetMax = Vector2.zero;

            // Counter: top middle, under the HUD's top bar.
            counterRoot = NewRect("ComboCounter", content);
            counterRoot.anchorMin = counterRoot.anchorMax = counterRoot.pivot = new Vector2(0.5f, 1f);
            counterRoot.anchoredPosition = new Vector2(0f, -330f);
            counterRoot.sizeDelta = new Vector2(320f, 150f);

            counterLabel = NewLabel("Count", counterRoot, 96f, "x2");
            var countRt = counterLabel.rectTransform;
            countRt.anchorMin = new Vector2(0f, 0.2f);
            countRt.anchorMax = Vector2.one;
            countRt.offsetMin = countRt.offsetMax = Vector2.zero;

            var barBack = NewRect("BarBack", counterRoot);
            barBack.anchorMin = barBack.anchorMax = barBack.pivot = new Vector2(0.5f, 0f);
            barBack.anchoredPosition = new Vector2(0f, 6f);
            barBack.sizeDelta = new Vector2(220f, 14f);
            var back = barBack.gameObject.AddComponent<Image>();
            back.color = new Color(1f, 1f, 1f, 0.2f);
            back.raycastTarget = false;

            var barFill = NewRect("BarFill", barBack);
            barFill.anchorMin = Vector2.zero;
            barFill.anchorMax = Vector2.one;
            barFill.pivot = new Vector2(0f, 0.5f); // shrinks toward the left
            barFill.offsetMin = barFill.offsetMax = Vector2.zero;
            counterBar = barFill.gameObject.AddComponent<Image>();
            counterBar.color = new Color(1f, 0.82f, 0.25f);
            counterBar.raycastTarget = false;

            // Word: placed per milestone (near the arrow), so it just needs a box.
            wordLabel = NewLabel("Word", content, 120f, "Great");
            wordLabel.rectTransform.sizeDelta = new Vector2(700f, 180f);

            MarkDirty();
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        private TMP_Text NewLabel(string name, Transform parent, float size, string text)
        {
            var rt = NewRect(name, parent);
            var label = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) label.font = font;
            label.text = text;
            label.fontSize = size;
            label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.Center;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.raycastTarget = false;
            return label;
        }

        private static void DestroyNow(GameObject go)
        {
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        private void MarkDirty()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEditor.EditorUtility.SetDirty(this);
                if (gameObject.scene.IsValid()) UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
            }
#endif
        }
    }
}
