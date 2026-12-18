using System;
using System.Collections.Generic;
using UnityEngine;

namespace ArrowEscape.Audio
{
    /// <summary>
    /// Every sound the game can play. To add a new one: add a name here, then call SoundManager.Play(SoundId.X)
    /// where it should happen (or hook it in SoundManager.Bind... like the others).
    /// </summary>
    public enum SoundId
    {
        ArrowEscape,  // arrow flies off the board
        ArrowBump,    // arrow hits something (plays at the moment of impact)
        HeartLost,
        Combo,        // combo x2, x3... (pitch rises with the combo)
        Win,
        Lose,
        LevelStart,
        ButtonClick,  // any UI Button
        Toggle,       // sound / haptics switches
    }

    /// <summary>
    /// The sound settings, as an asset (Assets/Resources/SoundLibrary.asset): one row per sound you want to set.
    /// Each row can hold ANY number of clips: 0 = code-made placeholder note, 1 = always that clip,
    /// 2+ = a random one each time (never the same twice in a row). Sounds without a row use the placeholder.
    ///
    /// Why an asset and not fields on a script: it isn't tied to one scene, so the Boot, game and (later)
    /// menu scenes all share it, and you can edit it in the Project window without opening a scene.
    /// Create it: right-click in Assets/Resources > Create > Arrow Escape > Sound Library (name it SoundLibrary).
    /// </summary>
    [CreateAssetMenu(menuName = "Arrow Escape/Sound Library", fileName = "SoundLibrary")]
    public class SoundLibrary : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public SoundId id;
            [Tooltip("Any number of clips. Empty = placeholder note. Several = random pick each time.")]
            public List<AudioClip> clips = new List<AudioClip>();
            [Range(0f, 1f)] public float volume = 0.8f;
            [Tooltip("Random pitch range each play (1 = normal). A little variation stops repeats sounding robotic.")]
            public Vector2 pitch = new Vector2(0.95f, 1.05f);
            [Tooltip("Ignore new plays of this sound for this many seconds (stops spam when tapping fast).")]
            public float cooldown = 0.03f;
        }

        [Range(0f, 1f)] public float masterVolume = 1f;
        public List<Entry> entries = new List<Entry>();

        [Header("Background music")]
        public bool playMusic = true;
        [Tooltip("Music tracks. Empty = a calm placeholder loop made in code. 1 = loops forever. " +
                 "2+ = plays them one after another, crossfading.")]
        public List<AudioClip> music = new List<AudioClip>();
        [Tooltip("Shuffle the order (with 2+ tracks).")]
        public bool shuffleMusic = true;
        [Range(0f, 1f)] public float musicVolume = 0.35f;
        [Tooltip("Seconds to fade the music in at start, and to crossfade between tracks.")]
        public float musicFade = 2f;

        public Entry Find(SoundId id)
        {
            foreach (var e in entries)
                if (e != null && e.id == id) return e;
            return null;
        }

        /// <summary>Fill in a row for every sound (keeps rows you already have). Handy after adding new ids.</summary>
        [ContextMenu("Add Missing Rows")]
        private void AddMissingRows()
        {
            foreach (SoundId id in Enum.GetValues(typeof(SoundId)))
                if (Find(id) == null) entries.Add(new Entry { id = id });
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
#endif
        }

        private void Reset() => AddMissingRows();
    }
}
