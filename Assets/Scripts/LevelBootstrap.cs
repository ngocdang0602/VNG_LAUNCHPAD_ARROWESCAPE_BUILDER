using System;
using System.Collections.Generic;
using ArrowEscape.Core;
using ArrowEscape.Level;
using ArrowEscape.UI;
using ArrowEscape.View;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

namespace ArrowEscape
{
    /// <summary>
    /// Level flow: loads a level from Resources/Levels, builds the model and a GameSession,
    /// shows it, and tells listeners (the HUD) through LevelStarted.
    ///
    /// Debug keys (Editor and development builds only):
    ///   R reload,  N / P next / previous level,
    ///   Backspace remove the newest arrow,  A add a test arrow in the first free cell.
    /// The same actions are in the component's ⋮ menu in the Inspector.
    /// </summary>
    [RequireComponent(typeof(GridView))]
    public class LevelBootstrap : MonoBehaviour
    {
        [SerializeField] private int levelIndex;
        [Tooltip("Lives every level starts with. Refilled whenever a level starts or restarts.")]
        [FormerlySerializedAs("defaultLives")]
        [SerializeField, Min(1)] private int lives = 3;
        [Tooltip("Seconds to clear each level; the clock counts down and the level is lost at 0. 0 = no limit.")]
        [SerializeField, Min(0f)] private float timeLimitSeconds = 180f;
        [Tooltip("Max seconds between two cleared arrows to keep a combo going.")]
        [SerializeField, Min(0.1f)] private float comboWindowSeconds = 1.5f;
        [Tooltip("Play the drone-and-fog sweep when a level loads. Tune it on the Level Transition component " +
                 "(added to this object automatically on Play if it isn't there).")]
        [SerializeField] private bool useTransition = true;

        private GridView _view;
        private LevelTransition _transition;
        private List<TextAsset> _levelFiles;
        private GridModel _model;
        private GameSession _session;

        /// <summary>(session, level data, level index, level count). Fired every time a level (re)starts.</summary>
        public event Action<GameSession, LevelData, int, int> LevelStarted;

        public GridModel Model => _model;
        public GameSession Session => _session;
        public int LevelIndex => levelIndex;
        public int LevelCount => _levelFiles?.Count ?? 0;
        public bool IsLastLevel => levelIndex >= LevelCount - 1;

        private void Awake()
        {
            _view = GetComponent<GridView>();
            _levelFiles = LevelLoader.LoadAllLevelFiles();
            _transition = GetComponent<LevelTransition>();
            if (_transition == null && useTransition) _transition = gameObject.AddComponent<LevelTransition>();
        }

        private void Start()
        {
            LoadLevel(levelIndex);
        }

        private void OnDestroy() => _session?.Dispose();

        private void Update()
        {
            // Scaled time, so the clock stops while the pause menu has Time.timeScale at 0.
            // It also waits for the loading sweep to finish.
            if (!LevelTransition.IsPlaying) _session?.Tick(Time.deltaTime);

            if (!Debug.isDebugBuild || Time.timeScale == 0f) return; // no cheat keys in release builds or while paused
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.rKey.wasPressedThisFrame) ReloadLevel();
            if (kb.nKey.wasPressedThisFrame) NextLevel();
            if (kb.pKey.wasPressedThisFrame) PreviousLevel();
        }

        /// <summary>Loads a level, under the loading sweep when it's on. Ignored while a sweep is still running.</summary>
        public void LoadLevel(int index)
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("Enter Play mode first; levels are loaded at runtime.");
                return;
            }

            if (useTransition && _transition != null && _transition.isActiveAndEnabled)
            {
                if (LevelTransition.IsPlaying) return;
                _transition.Play(() => LoadLevelNow(index), firstLoad: _model == null);
            }
            else
            {
                LoadLevelNow(index);
            }
        }

        private void LoadLevelNow(int index)
        {
            if (_levelFiles.Count == 0)
            {
                Debug.LogError($"No level files found. Put .json files in Assets/Resources/{LevelLoader.LevelsFolder}/");
                return;
            }

            levelIndex = (index % _levelFiles.Count + _levelFiles.Count) % _levelFiles.Count; // wrap around
            var file = _levelFiles[levelIndex];

            LevelData data;
            try { data = LevelLoader.Parse(file); }
            catch (Exception e) { Debug.LogError(e.Message); return; }

            // Throw away the old attempt. A restart is just "load the same level again".
            _session?.Dispose();

            var errors = new List<string>();
            _model = LevelLoader.BuildModel(data, errors);
            foreach (var err in errors) Debug.LogWarning(err);

            _session = new GameSession(_model, lives, timeLimitSeconds, comboWindowSeconds); // a fresh session = full lives and a full clock

            bool singleColor = data.TryGetArrowColor(out var arrowColor);
            if (!singleColor && !string.IsNullOrWhiteSpace(data.arrowColor))
                Debug.LogWarning($"[{data.name}] arrowColor '{data.arrowColor}' isn't a color (use e.g. \"#7A5CFF\"); using multicolour.");
            _view.Show(_model, singleColor ? arrowColor : (Color?)null);
            Debug.Log($"Loaded level {levelIndex + 1}/{_levelFiles.Count}: '{data.name}' " +
                      $"({data.width}x{data.height}, {_model.ArrowCount} arrows, {lives} lives)");

            LevelStarted?.Invoke(_session, data, levelIndex, _levelFiles.Count);
        }

        [ContextMenu("Reload Level")]
        public void ReloadLevel() => LoadLevel(levelIndex);

        [ContextMenu("Next Level")]
        public void NextLevel() => LoadLevel(levelIndex + 1);

        [ContextMenu("Previous Level")]
        public void PreviousLevel() => LoadLevel(levelIndex - 1);
    }
}
