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
        private readonly List<int> _addedOrder = new List<int>(); // newest last, for "remove newest"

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

        /// <summary>Set by the main menu before loading this scene: which level to start on (0 = first).</summary>
        public static int RequestedStartLevel = -1;

        private void Start()
        {
            if (RequestedStartLevel >= 0) { levelIndex = RequestedStartLevel; RequestedStartLevel = -1; }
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
            if (kb.backspaceKey.wasPressedThisFrame) RemoveNewestArrow();
            if (kb.aKey.wasPressedThisFrame) AddTestArrow();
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
            if (_model != null) _model.ArrowAdded -= TrackAdded;
            _session?.Dispose();

            var errors = new List<string>();
            _model = LevelLoader.BuildModel(data, errors);
            foreach (var err in errors) Debug.LogWarning(err);

            _addedOrder.Clear();
            foreach (var a in _model.Arrows) _addedOrder.Add(a.Id);
            _model.ArrowAdded += TrackAdded;

            _session = new GameSession(_model, lives, timeLimitSeconds, comboWindowSeconds); // a fresh session = full lives and a full clock

            bool singleColor = data.TryGetArrowColor(out var arrowColor);
            if (!singleColor && !string.IsNullOrWhiteSpace(data.arrowColor))
                Debug.LogWarning($"[{data.name}] arrowColor '{data.arrowColor}' isn't a color (use e.g. \"#7A5CFF\"); using multicolour.");
            _view.Show(_model, singleColor ? arrowColor : (Color?)null);
            Debug.Log($"Loaded level {levelIndex + 1}/{_levelFiles.Count}: '{data.name}' " +
                      $"({data.width}x{data.height}, {_model.ArrowCount} arrows, {lives} lives)");

            int finished = levelIndex;
            _session.StateChanged += state => { if (state == SessionState.Won) GameSettings.UnlockUpTo(finished + 1); };
            LevelStarted?.Invoke(_session, data, levelIndex, _levelFiles.Count);
        }

        private void TrackAdded(Arrow a) => _addedOrder.Add(a.Id);

        [ContextMenu("Reload Level")]
        public void ReloadLevel() => LoadLevel(levelIndex);

        [ContextMenu("Next Level")]
        public void NextLevel() => LoadLevel(levelIndex + 1);

        [ContextMenu("Previous Level")]
        public void PreviousLevel() => LoadLevel(levelIndex - 1);

        [ContextMenu("Remove Newest Arrow")]
        public void RemoveNewestArrow()
        {
            if (_model == null) return;
            while (_addedOrder.Count > 0)
            {
                int id = _addedOrder[_addedOrder.Count - 1];
                _addedOrder.RemoveAt(_addedOrder.Count - 1);
                if (_model.RemoveArrow(id)) { Debug.Log($"Removed arrow {id}"); return; }
            }
        }

        /// <summary>Adds a 1-cell arrow pointing Up in the first empty cell, to show runtime adding works.</summary>
        [ContextMenu("Add Test Arrow")]
        public void AddTestArrow()
        {
            if (_model == null) return;
            for (int y = 0; y < _model.Height; y++)
            for (int x = 0; x < _model.Width; x++)
            {
                var p = new Vector2Int(x, y);
                if (!_model.IsEmpty(p)) continue;

                if (_model.TryAddArrow(Direction.Up, new[] { p }, out var arrow, out var error))
                    Debug.Log($"Added {arrow}");
                else
                    Debug.LogWarning(error);
                return;
            }
            Debug.Log("Grid is full");
        }
    }
}
