using System.Collections.Generic;
using ArrowEscape.Core;
using ArrowEscape.Level;
using ArrowEscape.UI;
using ArrowEscape.View;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ArrowEscape.Audio
{
    /// <summary>
    /// Plays the game's sounds. Fully separate: no game script calls it; it LISTENS to events the game already
    /// has (arrow escaped, bump impact, lives, combo, win/lose, level start, buttons, switches).
    /// Remove this file and the game still works, just silent.
    ///
    /// Setup, either:
    ///   - nothing: it creates itself and uses the first SoundLibrary found ANYWHERE under a Resources folder, or
    ///   - put a SoundManager on an object in your FIRST scene (Loading) and drag your library into its slot.
    /// It lives across scenes; a second SoundManager in a later scene removes itself. No library = placeholders.
    /// Respects the Sound switch (GameSettings.SoundOn).
    ///
    /// From your own code: SoundManager.Play(SoundId.Win);
    /// </summary>
    public class SoundManager : MonoBehaviour
    {
        private const int Voices = 8; // how many sounds can overlap

        public static SoundManager Instance { get; private set; }

        [Tooltip("Your sound settings asset. Empty = the first SoundLibrary found in any Resources folder.")]
        [SerializeField] private SoundLibrary library;

        public SoundLibrary Library => _library;
        private SoundLibrary _library;
        private readonly List<AudioSource> _sources = new List<AudioSource>();
        private int _nextSource;
        private readonly Dictionary<SoundId, float> _lastPlayed = new Dictionary<SoundId, float>();
        private readonly Dictionary<SoundId, int> _lastClip = new Dictionary<SoundId, int>();
        private readonly HashSet<Object> _hooked = new HashSet<Object>();

        private LevelBootstrap _bootstrap;
        private GameSession _session;
        private int _lives;

        // ---------------------------------------------------------------- startup

        // Runs after the first scene's Awake but before its Start (when the level begins): if you didn't place a
        // SoundManager in the scene, make one; then connect to the scene. (Also covers Enter Play Mode Options
        // with no scene reload, where sceneLoaded doesn't fire when you press Play.)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateAndHook()
        {
            if (Instance == null) new GameObject("SoundManager").AddComponent<SoundManager>();
            Instance.HookScene();
        }

        private static SoundLibrary _handOver; // library passed from a placed SoundManager to its own object

        private void Awake()
        {
            // Never touch the object this sits on: it may hold other important things (e.g. LevelBootstrap).
            // A duplicate (one already carried over from an earlier scene) removes only ITSELF.
            if (Instance != null && Instance != this) { Destroy(this); return; }

            // Placed on a shared object (other components, or a child)? Move to a dedicated "SoundManager" object
            // so keeping it alive across scenes doesn't drag the host object along.
            if (transform.parent != null || GetComponents<Component>().Length > 2)
            {
                _handOver = library;
                new GameObject("SoundManager").AddComponent<SoundManager>(); // its Awake takes over below
                Destroy(this);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            _library = library != null ? library : _handOver;
            _handOver = null;
            if (_library == null)
            {
                var found = Resources.LoadAll<SoundLibrary>(""); // any Resources folder, any subfolder
                if (found.Length > 0) _library = found[0];
                if (found.Length > 1)
                    Debug.LogWarning($"SoundManager: {found.Length} SoundLibrary assets in Resources, using '{_library.name}'. " +
                                     "Assign one in the SoundManager's slot to choose.", _library);
            }
            Debug.Log(_library != null
                ? $"SoundManager: using SoundLibrary '{_library.name}'."
                : "SoundManager: no SoundLibrary found, playing placeholder notes.", _library);
            for (int i = 0; i < Voices; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f; // 2D: same volume wherever the camera is
                _sources.Add(s);
            }
            SceneManager.sceneLoaded += OnSceneLoaded;
            GridView.BumpImpact += OnBumpImpact;
            StartCoroutine(MusicLoop());
        }

        // ---------------------------------------------------------------- music

        private readonly AudioSource[] _music = new AudioSource[2]; // two, so tracks can crossfade

        private void Update()
        {
            bool mute = !GameSettings.MusicOn; // the menu's Music switch
            foreach (var m in _music) if (m != null) m.mute = mute;
        }

        /// <summary>Background music: runs for the whole game, across scenes. The Sound switch mutes it too.</summary>
        private System.Collections.IEnumerator MusicLoop()
        {
            if (_library != null && !_library.playMusic) yield break;

            for (int i = 0; i < 2; i++)
            {
                _music[i] = gameObject.AddComponent<AudioSource>();
                _music[i].playOnAwake = false;
                _music[i].spatialBlend = 0f;
                _music[i].priority = 0; // never cut off by sound effects
            }

            var tracks = new List<AudioClip>();
            if (_library != null) foreach (var c in _library.music) if (c != null) tracks.Add(c);
            if (tracks.Count == 0) tracks.Add(PlaceholderSounds.Music());

            float volume = (_library != null ? _library.musicVolume : 0.35f) * (_library != null ? _library.masterVolume : 1f);
            float fade = Mathf.Max(0.01f, _library != null ? _library.musicFade : 2f);
            bool shuffle = _library == null || _library.shuffleMusic;

            // One track: loop it forever.
            if (tracks.Count == 1)
            {
                _music[0].clip = tracks[0];
                _music[0].loop = true;
                _music[0].volume = 0f;
                _music[0].Play();
                yield return FadeMusic(_music[0], 0f, volume, fade);
                yield break;
            }

            // Several: play one after another, crossfading, never the same track twice in a row.
            int current = 0, last = -1;
            while (true)
            {
                int pick = shuffle ? Random.Range(0, tracks.Count) : (last + 1) % tracks.Count;
                if (shuffle && pick == last) pick = (pick + 1) % tracks.Count;
                last = pick;

                var next = _music[current];
                var prev = _music[1 - current];
                next.clip = tracks[pick];
                next.loop = false;
                next.volume = 0f;
                next.Play();
                StartCoroutine(FadeMusic(prev, prev.volume, 0f, fade));
                yield return FadeMusic(next, 0f, volume, fade);

                // Wait until it's time to start the crossfade into the next track.
                while (next.isPlaying && next.clip.length - next.time > fade) yield return null;
                current = 1 - current;
            }
        }

        private static System.Collections.IEnumerator FadeMusic(AudioSource source, float from, float to, float time)
        {
            for (float t = 0f; t < time; t += Time.unscaledDeltaTime)
            {
                source.volume = Mathf.Lerp(from, to, t / time);
                yield return null;
            }
            source.volume = to;
            if (to <= 0f) source.Stop();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            GridView.BumpImpact -= OnBumpImpact;
            UnbindSession();
            if (Instance == this) Instance = null;
        }

        // ---------------------------------------------------------------- playing

        /// <summary>Play a sound. pitchScale multiplies the random pitch (used by Combo to rise).</summary>
        public static void Play(SoundId id, float pitchScale = 1f)
        {
            if (Instance != null) Instance.PlayInternal(id, pitchScale);
        }

        private void PlayInternal(SoundId id, float pitchScale)
        {
            if (!GameSettings.SoundOn) return;

            var entry = _library != null ? _library.Find(id) : null;
            float cooldown = entry?.cooldown ?? 0.03f;
            float now = Time.unscaledTime;
            if (_lastPlayed.TryGetValue(id, out float last) && now - last < cooldown) return;
            _lastPlayed[id] = now;

            var clip = PickClip(id, entry);
            if (clip == null) return;

            Vector2 pitch = entry?.pitch ?? new Vector2(0.97f, 1.03f);
            float volume = (entry?.volume ?? 0.8f) * (_library != null ? _library.masterVolume : 1f);

            var source = _sources[_nextSource];
            _nextSource = (_nextSource + 1) % _sources.Count;
            source.Stop();
            source.clip = clip;
            source.volume = volume;
            source.pitch = Random.Range(pitch.x, pitch.y) * pitchScale;
            source.Play();
        }

        private AudioClip PickClip(SoundId id, SoundLibrary.Entry entry)
        {
            var clips = entry?.clips;
            int count = 0;
            if (clips != null) foreach (var c in clips) if (c != null) count++;
            if (count == 0) return PlaceholderSounds.Get(id);

            // Random pick, never the same clip twice in a row (when there are 2+).
            int index;
            do index = Random.Range(0, clips.Count);
            while (clips[index] == null || (count > 1 && _lastClip.TryGetValue(id, out int prev) && prev == index));
            _lastClip[id] = index;
            return clips[index];
        }

        // ---------------------------------------------------------------- hooking into the game

        // Your project uses Enter Play Mode Options with "no scene reload": then pressing Play does NOT fire
        // sceneLoaded for the open scene. This runs after every scene's Awake (but before Start, when the first
        // level begins), so we connect in time either way. Calling it twice is harmless.
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => HookScene();

        private void HookScene()
        {
            if (_bootstrap != null) _bootstrap.LevelStarted -= OnLevelStarted;
            _bootstrap = FindFirstObjectByType<LevelBootstrap>();
            if (_bootstrap != null)
            {
                _bootstrap.LevelStarted += OnLevelStarted;
                // A level already running (we connected late)? Listen to it now.
                if (_bootstrap.Session != null && _bootstrap.Session != _session)
                    OnLevelStarted(_bootstrap.Session, null, _bootstrap.LevelIndex, 0);
            }
            HookUi();
        }

        /// <summary>Right-click the SoundManager component (in Play mode, under DontDestroyOnLoad) to hear every sound.</summary>
        [ContextMenu("Play All Sounds (test)")]
        private void PlayAllTest() => StartCoroutine(PlayAllRoutine());

        private System.Collections.IEnumerator PlayAllRoutine()
        {
            Debug.Log($"SoundManager test: Sound {(GameSettings.SoundOn ? "ON" : "OFF")}, listener volume {AudioListener.volume}, " +
                      $"library {(_library != null ? "found" : "missing (placeholders)")}");
            foreach (SoundId id in System.Enum.GetValues(typeof(SoundId)))
            {
                Debug.Log("Playing " + id);
                Play(id);
                yield return new WaitForSecondsRealtime(0.8f);
            }
        }

        private void OnLevelStarted(GameSession session, LevelData data, int index, int count)
        {
            UnbindSession();
            _session = session;
            _lives = session.Lives;
            session.Model.ArrowEscaped += OnEscaped;
            session.LivesChanged += OnLivesChanged;
            session.ComboChanged += OnComboChanged;
            session.StateChanged += OnStateChanged;
            Play(SoundId.LevelStart);
            HookUi(); // catch buttons made since the scene loaded
        }

        private void UnbindSession()
        {
            if (_session == null) return;
            _session.Model.ArrowEscaped -= OnEscaped;
            _session.LivesChanged -= OnLivesChanged;
            _session.ComboChanged -= OnComboChanged;
            _session.StateChanged -= OnStateChanged;
            _session = null;
        }

        private void OnEscaped(MoveResult _) => Play(SoundId.ArrowEscape);
        private void OnBumpImpact(MoveResult _) => Play(SoundId.ArrowBump);

        private void OnLivesChanged(int lives)
        {
            if (lives < _lives) Play(SoundId.HeartLost);
            _lives = lives;
        }

        private void OnComboChanged(int combo, Arrow _)
        {
            // Each step up the combo plays a little higher (x2 = normal, x3 = +1 step...), capped.
            if (combo >= 2) Play(SoundId.Combo, Mathf.Pow(1.06f, Mathf.Min(combo - 2, 12)));
        }

        private void OnStateChanged(SessionState state)
        {
            if (state == SessionState.Won) Play(SoundId.Win);
            else if (state == SessionState.Lost) Play(SoundId.Lose);
        }

        /// <summary>Adds the click / toggle sound to every Button and ToggleSwitch (once each).</summary>
        private void HookUi()
        {
            foreach (var b in FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (_hooked.Add(b)) b.onClick.AddListener(() => Play(SoundId.ButtonClick));
            foreach (var t in FindObjectsByType<ToggleSwitch>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (_hooked.Add(t)) t.onValueChanged.AddListener(_ => Play(SoundId.Toggle));
        }
    }
}
