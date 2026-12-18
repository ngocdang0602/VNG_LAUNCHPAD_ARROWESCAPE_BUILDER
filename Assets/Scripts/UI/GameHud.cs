using System.Collections;
using System.Collections.Generic;
using ArrowEscape.Core;
using ArrowEscape.Level;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ArrowEscape.UI
{
    /// <summary>
    /// Connects a normal uGUI hierarchy (made in the editor, see Tools > Arrow Escape > Create HUD)
    /// to the game. It does not build anything itself: restyle, move or swap sprites freely,
    /// as long as the references below stay assigned. Every reference is optional (null = skipped).
    ///
    /// Lives can be shown as text, as icons, or both. For icons, give a container and one
    /// template Image inside it; the template is copied once per life when a level starts.
    /// </summary>
    public class GameHud : MonoBehaviour
    {
        [Tooltip("Found automatically if left empty.")]
        [SerializeField] private LevelBootstrap bootstrap;

        [Header("Top bar")]
        [SerializeField] private TMP_Text levelLabel;
        [SerializeField] private TMP_Text livesLabel;
        [SerializeField] private Button restartButton;
        [Tooltip("Shows the level clock: counts down the time left (or counts up if LevelBootstrap has no time limit).")]
        [SerializeField] private TMP_Text timerLabel;

        [Header("Life icons (optional)")]
        [SerializeField] private Transform lifeIconContainer;
        [Tooltip("An Image inside the container. It is hidden and copied once per life.")]
        [SerializeField] private Image lifeIconTemplate;
        [Tooltip("Sprite for a life you still have. Empty = keep the template's sprite.")]
        [SerializeField] private Sprite fullLifeSprite;
        [Tooltip("Sprite for a lost life. Empty = same sprite, tinted with Lost Life Tint.")]
        [SerializeField] private Sprite lostLifeSprite;
        [SerializeField] private Color lostLifeTint = new Color(1f, 1f, 1f, 0.25f);

        [Header("Heart lost vibration")]
        [Tooltip("Short phone buzz when a heart is lost (only if the Haptics switch is on).")]
        [SerializeField] private bool vibrateOnHeartLost = true;
        [SerializeField, Range(10, 300)] private int heartVibrationMs = 60;
        [Tooltip("1 = barely felt, 255 = strongest. Android 8+ only.")]
        [SerializeField, Range(1, 255)] private int heartVibrationStrength = 160;

        [Header("End panel")]
        [SerializeField] private GameObject endPanel;
        public GameObject EndPanel => endPanel;
        [SerializeField] private TMP_Text endTitle;
        [SerializeField] private TMP_Text endStats;
        [SerializeField] private Button primaryButton;
        [SerializeField] private TMP_Text primaryLabel;
        [SerializeField] private Button secondaryButton;
        [SerializeField] private TMP_Text secondaryLabel;

        [Header("Lose panel (optional)")]
        [Tooltip("A separate panel shown when the player loses. Empty = the End Panel above is used for losing too.\n" +
                 "Right-click GameHud > Build Lose Panel to create one to style.")]
        [SerializeField] private GameObject losePanel;
        public GameObject LosePanel => losePanel;
        [SerializeField] private TMP_Text loseTitleLabel;
        [Tooltip("Optional stats line (time, taps, mistakes).")]
        [SerializeField] private TMP_Text loseStatsLabel;
        [SerializeField] private Button loseRetryButton;
        [Tooltip("Optional second button, e.g. back to the menu. Wire its OnClick in the Inspector.")]
        [SerializeField] private Button loseOtherButton;

        [Header("End panel animation")]
        [Tooltip("Add a PanelPopIn to the end panel on Play if it has none (bounce + one-by-one pop-in).")]
        [SerializeField] private bool popInEndPanel = true;
        [SerializeField] private bool confettiOnWin = true;
        [Tooltip("Found or created automatically if left empty.")]
        [SerializeField] private ConfettiBurst confetti;

        [Header("Wording")]
        [Tooltip("{0} = level number, {1} = number of levels (optional), e.g. \"Level {0}/{1}\".")]
        [SerializeField] private string levelNumberFormat = "Level {0}";
        [SerializeField] private string livesFormat = "Lives: {0}/{1}";
        [SerializeField] private string winTitle = "Level cleared!";
        [SerializeField] private string loseTitle = "Out of lives";
        [SerializeField] private string timeUpTitle = "Time's up!";
        [SerializeField] private string nextLevelText = "Next level";
        [SerializeField] private string backToStartText = "Play from level 1";
        [SerializeField] private string replayText = "Replay";
        [SerializeField] private string retryText = "Try again";

        [Header("Feel")]
        [Tooltip("Wait so the last arrow can fly out before the panel shows.")]
        [SerializeField] private float winPanelDelay = 0.6f;
        [Tooltip("Wait so the last bump can finish before the panel shows.")]
        [SerializeField] private float losePanelDelay = 0.7f;
        [SerializeField] private Color lifeLostFlashColor = new Color(1f, 0.35f, 0.35f);
        [Tooltip("The timer turns this color when this many seconds (or fewer) are left. 0 = never.")]
        [SerializeField] private float timerWarningSeconds = 10f;
        [SerializeField] private Color timerWarningColor = new Color(1f, 0.3f, 0.3f);

        [Header("Heart hit (the life just lost)")]
        [Tooltip("Seconds for the whole squash + shake.")]
        [SerializeField] private float heartHitDuration = 0.35f;
        [Tooltip("How small the heart gets at the bottom of the squash (0.75 = 75% of its size).")]
        [Range(0.3f, 1f)] [SerializeField] private float heartSquash = 0.75f;
        [Tooltip("How far it shakes left/right, in UI pixels.")]
        [SerializeField] private float heartShakeDistance = 12f;
        [Tooltip("How many left-right shakes during the hit.")]
        [SerializeField] private int heartShakeCount = 4;

        private GameSession _session;
        private readonly List<Image> _lifeIcons = new List<Image>();
        private Color _livesLabelColor = Color.white;
        private Color _timerLabelColor = Color.white;
        private System.Action _primaryAction, _secondaryAction;
        private Coroutine _endRoutine, _flashRoutine, _heartRoutine;
        // The heart being animated and where/how big it was before, so it always lands back exactly there.
        private RectTransform _hitHeart;
        private Vector2 _hitHeartPos;
        private Vector3 _hitHeartScale;
        private int _shownSeconds = -1;

        private void Awake()
        {
            if (bootstrap == null) bootstrap = FindFirstObjectByType<LevelBootstrap>();
            if (bootstrap == null) Debug.LogError("GameHud: no LevelBootstrap in the scene.", this);

            if (livesLabel != null) _livesLabelColor = livesLabel.color;
            if (timerLabel != null) _timerLabelColor = timerLabel.color;
            if (lifeIconTemplate != null) lifeIconTemplate.gameObject.SetActive(false);
            if (endPanel != null) endPanel.SetActive(false);
            if (popInEndPanel && endPanel != null && endPanel.GetComponent<PanelPopIn>() == null)
                endPanel.AddComponent<PanelPopIn>();
            if (losePanel != null)
            {
                losePanel.SetActive(false);
                if (popInEndPanel && losePanel.GetComponent<PanelPopIn>() == null) losePanel.AddComponent<PanelPopIn>();
            }
            if (loseRetryButton != null) loseRetryButton.onClick.AddListener(OnRestartPressed);

            // Hooked up in code so the buttons work without setting OnClick in the Inspector.
            if (restartButton != null) restartButton.onClick.AddListener(OnRestartPressed);
            if (primaryButton != null) primaryButton.onClick.AddListener(() => _primaryAction?.Invoke());
            if (secondaryButton != null) secondaryButton.onClick.AddListener(() => _secondaryAction?.Invoke());
        }

        // LevelBootstrap loads the first level in Start, which runs after every OnEnable, so we never miss it.
        private void OnEnable()
        {
            if (bootstrap != null) bootstrap.LevelStarted += OnLevelStarted;
        }

        private void OnDisable()
        {
            if (bootstrap != null) bootstrap.LevelStarted -= OnLevelStarted;
            UnbindSession();
        }

        private void Update()
        {
            if (_session == null || timerLabel == null) return;
            // Countdown rounds UP, so it shows 03:00 at the start and only reads 00:00 when time is really out.
            int seconds = _session.HasTimeLimit
                ? Mathf.CeilToInt(_session.RemainingSeconds)
                : Mathf.FloorToInt(_session.ElapsedSeconds);
            if (seconds == _shownSeconds) return; // only rebuild the text once a second
            _shownSeconds = seconds;
            timerLabel.text = FormatTime(seconds);

            bool warning = _session.HasTimeLimit && timerWarningSeconds > 0f && seconds <= timerWarningSeconds;
            timerLabel.color = warning ? timerWarningColor : _timerLabelColor;
        }

        /// <summary>"01:23", or "1:02:03" past an hour.</summary>
        public static string FormatTime(float seconds)
        {
            int total = Mathf.FloorToInt(seconds);
            int h = total / 3600, m = total / 60 % 60, s = total % 60;
            return h > 0 ? $"{h}:{m:00}:{s:00}" : $"{m:00}:{s:00}";
        }

        /// <summary>Public so it can also be wired from any Button's OnClick in the Inspector.</summary>
        public void OnRestartPressed() => bootstrap.ReloadLevel();
        public void OnNextLevelPressed() => bootstrap.NextLevel();

        // ---------------------------------------------------------------- events

        private void OnLevelStarted(GameSession session, LevelData data, int index, int count)
        {
            UnbindSession();
            _session = session;
            _session.LivesChanged += OnLivesChanged;
            _session.StateChanged += OnStateChanged;

            if (_endRoutine != null) StopCoroutine(_endRoutine);
            if (_flashRoutine != null) StopCoroutine(_flashRoutine);
            StopHeartHit();
            if (endPanel != null) endPanel.SetActive(false);
            if (losePanel != null) losePanel.SetActive(false);

            SetText(levelLabel, string.Format(levelNumberFormat, index + 1, count));
            _shownSeconds = -1; // force the timer text to refresh (full time again)
            if (timerLabel != null) timerLabel.color = _timerLabelColor;
            if (livesLabel != null) livesLabel.color = _livesLabelColor;

            BuildLifeIcons(session.MaxLives);
            UpdateLives();
        }

        private void UnbindSession()
        {
            if (_session == null) return;
            _session.LivesChanged -= OnLivesChanged;
            _session.StateChanged -= OnStateChanged;
            _session = null;
        }

        private void OnLivesChanged(int lives)
        {
            UpdateLives();
            if (vibrateOnHeartLost) Haptics.Pulse(heartVibrationMs, heartVibrationStrength); // respects the Haptics switch
            if (_flashRoutine != null) StopCoroutine(_flashRoutine);
            _flashRoutine = StartCoroutine(FlashLifeLost(lives));

            // The heart for the life just lost: with 3 lives left, that's icon index 3 (the 4th heart).
            StopHeartHit();
            if (lives >= 0 && lives < _lifeIcons.Count && _lifeIcons[lives] != null)
                _heartRoutine = StartCoroutine(HeartHit(_lifeIcons[lives].rectTransform));
        }

        private void OnStateChanged(SessionState state)
        {
            if (_endRoutine != null) StopCoroutine(_endRoutine);
            _endRoutine = StartCoroutine(ShowEndPanel(state));
        }

        // ---------------------------------------------------------------- lives

        private void BuildLifeIcons(int count)
        {
            foreach (var icon in _lifeIcons)
                if (icon != null) Destroy(icon.gameObject);
            _lifeIcons.Clear();

            if (lifeIconContainer == null || lifeIconTemplate == null) return;
            for (int i = 0; i < count; i++)
            {
                var icon = Instantiate(lifeIconTemplate, lifeIconContainer);
                icon.name = $"Life_{i + 1}";
                icon.gameObject.SetActive(true);
                _lifeIcons.Add(icon);
            }
        }

        private void UpdateLives()
        {
            SetText(livesLabel, string.Format(livesFormat, _session.Lives, _session.MaxLives));

            for (int i = 0; i < _lifeIcons.Count; i++)
            {
                bool alive = i < _session.Lives;
                var icon = _lifeIcons[i];
                if (alive)
                {
                    if (fullLifeSprite != null) icon.sprite = fullLifeSprite;
                    icon.color = lifeIconTemplate.color;
                }
                else
                {
                    if (lostLifeSprite != null) icon.sprite = lostLifeSprite;
                    icon.color = lostLifeSprite != null ? lifeIconTemplate.color : lifeIconTemplate.color * lostLifeTint;
                }
            }
        }

        /// <summary>Flashes the lives text red and fades it back. Nothing changes size.</summary>
        private IEnumerator FlashLifeLost(int livesLeft)
        {
            const float duration = 0.4f;
            if (livesLabel != null)
            {
                for (float t = 0f; t < duration; t += Time.deltaTime)
                {
                    livesLabel.color = Color.Lerp(lifeLostFlashColor, _livesLabelColor, t / duration);
                    yield return null;
                }
                livesLabel.color = _livesLabelColor;
            }
            _flashRoutine = null;
        }

        /// <summary>
        /// The "ouch": the heart (already showing the damaged sprite, see UpdateLives) shrinks and grows
        /// back to its exact size while shaking left-right fast, the shake dying out by the end.
        /// </summary>
        private IEnumerator HeartHit(RectTransform heart)
        {
            _hitHeart = heart;
            _hitHeartPos = heart.anchoredPosition;
            _hitHeartScale = heart.localScale;

            float duration = Mathf.Max(0.05f, heartHitDuration);
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                float k = t / duration; // 0 -> 1

                // Size: dips to heartSquash halfway, back to 100% at the end (half a sine wave).
                float squash = 1f - (1f - heartSquash) * Mathf.Sin(Mathf.PI * k);
                heart.localScale = _hitHeartScale * squash;

                // Position: fast left-right wiggle that gets smaller as it ends (1 - k).
                float shake = Mathf.Sin(k * heartShakeCount * 2f * Mathf.PI) * heartShakeDistance * (1f - k);
                heart.anchoredPosition = _hitHeartPos + new Vector2(shake, 0f);

                yield return null;
            }
            StopHeartHit();
        }

        /// <summary>Ends the heart hit early (or normally) and puts the heart exactly back.</summary>
        private void StopHeartHit()
        {
            if (_heartRoutine != null) StopCoroutine(_heartRoutine);
            _heartRoutine = null;
            if (_hitHeart != null)
            {
                _hitHeart.localScale = _hitHeartScale;
                _hitHeart.anchoredPosition = _hitHeartPos;
            }
            _hitHeart = null;
        }

        // ---------------------------------------------------------------- end panel

#if UNITY_EDITOR
        /// <summary>Creates a simple, wired lose panel next to the End Panel (dim background, box, title, stats, Retry).</summary>
        [ContextMenu("Build Lose Panel")]
        private void BuildLosePanel()
        {
            Transform parent = endPanel != null ? endPanel.transform.parent : GetComponentInParent<Canvas>()?.transform;
            if (parent == null) { Debug.LogError("GameHud: put GameHud in a Canvas (or set the End Panel) first.", this); return; }
            var font = endTitle != null ? endTitle.font : null;

            var panel = NewUi("LosePanel", parent);
            Stretch(panel);
            var dim = panel.gameObject.AddComponent<Image>();
            dim.color = new Color(0f, 0f, 0f, 0.6f); // also blocks taps on the board behind it

            var box = NewUi("Box", panel);
            box.sizeDelta = new Vector2(820f, 640f);
            var boxImage = box.gameObject.AddComponent<Image>();
            var endBox = endPanel != null ? endPanel.transform.Find("Box") : null;
            var endBoxImage = endBox != null ? endBox.GetComponent<Image>() : null;
            if (endBoxImage != null) { boxImage.sprite = endBoxImage.sprite; boxImage.type = endBoxImage.type; boxImage.color = endBoxImage.color; }
            else boxImage.color = new Color(0.16f, 0.17f, 0.22f);

            loseTitleLabel = NewText("Title", box, font, 80f, new Vector2(0f, 190f), new Vector2(760f, 120f));
            loseTitleLabel.text = loseTitle;
            loseStatsLabel = NewText("Stats", box, font, 36f, new Vector2(0f, 40f), new Vector2(760f, 120f));
            loseStatsLabel.text = "Time: 0:00   Taps: 0   Mistakes: 0";

            var retry = NewUi("RetryButton", box);
            retry.sizeDelta = new Vector2(460f, 130f);
            retry.anchoredPosition = new Vector2(0f, -180f);
            var retryImage = retry.gameObject.AddComponent<Image>();
            retryImage.color = new Color(1f, 0.78f, 0.25f);
            loseRetryButton = retry.gameObject.AddComponent<Button>();
            loseRetryButton.targetGraphic = retryImage;
            var label = NewText("Label", retry, font, 56f, Vector2.zero, Vector2.zero);
            Stretch(label.rectTransform);
            label.text = retryText;
            label.color = new Color(0.15f, 0.12f, 0.05f);

            losePanel = panel.gameObject;
            losePanel.SetActive(false);
            UnityEditor.Undo.RegisterCreatedObjectUndo(losePanel, "Build Lose Panel");
            UnityEditor.EditorUtility.SetDirty(this);
            UnityEditor.Selection.activeGameObject = losePanel;
        }

        private static RectTransform NewUi(string name, Transform parent)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        private static TextMeshProUGUI NewText(string name, Transform parent, TMP_FontAsset font, float size, Vector2 pos, Vector2 box)
        {
            var t = NewUi(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.fontSize = size;
            t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.raycastTarget = false;
            t.rectTransform.anchoredPosition = pos;
            t.rectTransform.sizeDelta = box;
            return t;
        }
#endif

        private IEnumerator ShowEndPanel(SessionState state)
        {
            yield return new WaitForSeconds(state == SessionState.Won ? winPanelDelay : losePanelDelay);
            string combo = _session.BestCombo >= 2 ? $"   Best combo: x{_session.BestCombo}" : "";
            string stats = $"Time: {FormatTime(_session.ElapsedSeconds)}   Taps: {_session.Moves}   Mistakes: {_session.Mistakes}{combo}";

            // Separate lose panel, if one is set.
            if (state == SessionState.Lost && losePanel != null)
            {
                SetText(loseTitleLabel, _session.TimeRanOut ? timeUpTitle : loseTitle);
                SetText(loseStatsLabel, stats);
                losePanel.SetActive(true); // PanelPopIn on it plays the entrance
                _endRoutine = null;
                yield break;
            }

            if (state == SessionState.Won)
            {
                SetText(endTitle, winTitle);
                SetButton(primaryButton, primaryLabel, ref _primaryAction,
                    bootstrap.IsLastLevel ? backToStartText : nextLevelText, bootstrap.NextLevel);
                SetButton(secondaryButton, secondaryLabel, ref _secondaryAction, replayText, bootstrap.ReloadLevel);
            }
            else
            {
                SetText(endTitle, _session.TimeRanOut ? timeUpTitle : loseTitle);
                SetButton(primaryButton, primaryLabel, ref _primaryAction, retryText, bootstrap.ReloadLevel);
                SetButton(secondaryButton, secondaryLabel, ref _secondaryAction, null, null);
            }

            SetText(endStats, stats);
            if (endPanel != null) endPanel.SetActive(true); // PanelPopIn on it plays the entrance
            if (state == SessionState.Won && confettiOnWin) Confetti().Play();
            _endRoutine = null;
        }

        private ConfettiBurst Confetti()
        {
            if (confetti == null) confetti = FindFirstObjectByType<ConfettiBurst>();
            if (confetti == null) confetti = new GameObject("Confetti").AddComponent<ConfettiBurst>();
            return confetti;
        }

        /// <summary>Shows the button with this label and action, or hides it when text is null.</summary>
        private static void SetButton(Button button, TMP_Text label, ref System.Action slot, string text, System.Action action)
        {
            slot = action;
            if (button == null) return;
            button.gameObject.SetActive(text != null);
            if (text != null) SetText(label, text);
        }

        private static void SetText(TMP_Text target, string value)
        {
            if (target != null) target.text = value;
        }
    }
}
