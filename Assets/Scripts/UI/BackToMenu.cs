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
    /// Setup: put this on the HUD root (an object that stays active) and drag in the back button,
    /// the confirm panel and its Yes / No buttons.
    /// While the panel is open the game is frozen (Time.timeScale = 0), so the timer and combo wait.
    /// </summary>
    public class BackToMenu : MonoBehaviour
    {
        [Header("Parts")]
        [SerializeField] private Button backButton;
        [Tooltip("The confirm panel. Hidden on Play; shown by the back button.")]
        [SerializeField] private GameObject confirmPanel;
        public GameObject ConfirmPanel => confirmPanel;
        [SerializeField] private Button yesButton;
        [SerializeField] private Button noButton;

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
    }
}
