using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ArrowEscape.UI
{
    /// <summary>
    /// The pause button and the menu it opens (Sound, Haptics, Resume, Quit).
    /// Like GameHud it only wires up a uGUI hierarchy made in the editor: restyle it freely.
    /// Put this on an object that stays active (the HUD root), not on the panel itself,
    /// because a hidden panel's scripts don't run.
    ///
    /// Pausing sets Time.timeScale to 0, which freezes the level timer and arrow animations.
    /// The panel covers the screen, so taps can't reach the grid while it's open.
    /// Escape (Android back button) also opens and closes it.
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        [Tooltip("Found automatically if left empty.")]
        [SerializeField] private LevelBootstrap bootstrap;

        [SerializeField] private Button pauseButton;
        [SerializeField] private GameObject panel;
        public GameObject Panel => panel;

        [Header("Options: sliding switches")]
        [SerializeField] private ToggleSwitch soundSwitch;
        [SerializeField] private ToggleSwitch hapticsSwitch;

        [Header("Options: old buttons (optional, can be removed)")]
        [SerializeField] private Button soundButton;
        [SerializeField] private TMP_Text soundLabel;
        [SerializeField] private Button hapticsButton;
        [SerializeField] private TMP_Text hapticsLabel;

        [Header("Actions")]
        [SerializeField] private Button resumeButton;
        [Tooltip("Small X button (e.g. top-right of the panel). Closes the menu, same as Resume.")]
        [SerializeField] private Button closeButton;
        [SerializeField] private Button quitButton;

        [Header("Look")]
        [SerializeField] private string soundFormat = "Sound: {0}";
        [SerializeField] private string hapticsFormat = "Haptics: {0}";
        [SerializeField] private string onText = "On";
        [SerializeField] private string offText = "Off";
        [SerializeField] private Color onColor = new Color(0.45f, 0.85f, 0.5f);
        [SerializeField] private Color offColor = new Color(0.55f, 0.57f, 0.62f);

        public static bool IsPaused { get; private set; }

        private void Awake()
        {
            if (bootstrap == null) bootstrap = FindFirstObjectByType<LevelBootstrap>();
            if (panel != null) panel.SetActive(false);

            if (pauseButton != null) pauseButton.onClick.AddListener(Pause);
            if (resumeButton != null) resumeButton.onClick.AddListener(Resume);
            if (closeButton != null) closeButton.onClick.AddListener(Resume);
            if (quitButton != null) quitButton.onClick.AddListener(Quit);
            if (soundButton != null) soundButton.onClick.AddListener(ToggleSound);
            if (hapticsButton != null) hapticsButton.onClick.AddListener(ToggleHaptics);
            if (soundSwitch != null) soundSwitch.onValueChanged.AddListener(SetSound);
            if (hapticsSwitch != null) hapticsSwitch.onValueChanged.AddListener(SetHaptics);
            RefreshOptions();
        }

        private void OnEnable()
        {
            if (bootstrap != null) bootstrap.LevelStarted += OnLevelStarted;
        }

        private void OnDisable()
        {
            if (bootstrap != null) bootstrap.LevelStarted -= OnLevelStarted;
            if (IsPaused) Resume(); // never leave the game frozen
        }

        private void Update()
        {
            // When a BackToMenu is active it owns the Back/Escape key (it also closes this menu first).
            if (BackToMenu.HandlesBackKey) return;

            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                if (IsPaused) Resume();
                else Pause();
            }
        }

        private void OnLevelStarted(Core.GameSession session, Level.LevelData data, int index, int count)
        {
            if (IsPaused) Resume();
        }

        // ---------------------------------------------------------------- actions (public: usable from OnClick too)

        public void Pause()
        {
            if (IsPaused) return;
            IsPaused = true;
            Time.timeScale = 0f;
            RefreshOptions();
            if (panel != null) panel.SetActive(true);
        }

        public void Resume()
        {
            IsPaused = false;
            Time.timeScale = 1f;
            if (panel != null) panel.SetActive(false);
        }

        public void Quit()
        {
            IsPaused = false;
            Time.timeScale = 1f;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void ToggleSound() => SetSound(!GameSettings.SoundOn);
        public void ToggleHaptics() => SetHaptics(!GameSettings.HapticsOn);

        // The switches call these with their new value; the old buttons go through the Toggle methods above.
        public void SetSound(bool on)
        {
            GameSettings.SoundOn = on;
            RefreshOptions();
        }

        public void SetHaptics(bool on)
        {
            GameSettings.HapticsOn = on;
            RefreshOptions();
            Haptics.Bump(); // a little buzz so you feel it turn on (does nothing when turned off)
        }

        // ---------------------------------------------------------------- look

        private void RefreshOptions()
        {
            Show(soundButton, soundLabel, soundFormat, GameSettings.SoundOn);
            Show(hapticsButton, hapticsLabel, hapticsFormat, GameSettings.HapticsOn);

            // Show the saved values without firing onValueChanged (that would save them again in a loop).
            if (soundSwitch != null) soundSwitch.SetIsOnWithoutNotify(GameSettings.SoundOn);
            if (hapticsSwitch != null) hapticsSwitch.SetIsOnWithoutNotify(GameSettings.HapticsOn);
        }

        private void Show(Button button, TMP_Text label, string format, bool on)
        {
            if (label != null) label.text = string.Format(format, on ? onText : offText);
            if (button != null && button.targetGraphic != null) button.targetGraphic.color = on ? onColor : offColor;
        }

        // Static state survives Play mode restarts when domain reload is turned off; start clean each time.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            IsPaused = false;
            Time.timeScale = 1f;
        }
    }
}
