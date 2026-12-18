using UnityEngine;

namespace ArrowEscape
{
    /// <summary>
    /// Player options that last between runs (saved in PlayerPrefs).
    /// Sound off mutes everything through AudioListener.volume, so any AudioSource added later obeys it for free.
    /// </summary>
    public static class GameSettings
    {
        private const string SoundKey = "ArrowEscape.SoundOn";
        private const string HapticsKey = "ArrowEscape.HapticsOn";

        public static bool SoundOn
        {
            get => PlayerPrefs.GetInt(SoundKey, 1) == 1;
            set
            {
                PlayerPrefs.SetInt(SoundKey, value ? 1 : 0);
                PlayerPrefs.Save();
                ApplySound();
            }
        }

        private const string MusicKey = "ArrowEscape.MusicOn";
        private const string UnlockedKey = "ArrowEscape.UnlockedLevels";

        /// <summary>Background music on/off (the Sound switch still mutes everything).</summary>
        public static bool MusicOn
        {
            get => PlayerPrefs.GetInt(MusicKey, 1) == 1;
            set { PlayerPrefs.SetInt(MusicKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>How many levels are unlocked (at least 1). Winning level N unlocks level N+1.</summary>
        public static int UnlockedLevels => Mathf.Max(1, PlayerPrefs.GetInt(UnlockedKey, 1));

        /// <summary>Make sure level index 'index' (0-based) is unlocked.</summary>
        public static void UnlockUpTo(int index)
        {
            if (index + 1 <= UnlockedLevels) return;
            PlayerPrefs.SetInt(UnlockedKey, index + 1);
            PlayerPrefs.Save();
        }

        public static bool HapticsOn
        {
            get => PlayerPrefs.GetInt(HapticsKey, 1) == 1;
            set
            {
                PlayerPrefs.SetInt(HapticsKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ApplySound() => AudioListener.volume = SoundOn ? 1f : 0f;
    }

    /// <summary>Phone vibration that respects the Haptics setting. Does nothing in the editor or on desktop.</summary>
    public static class Haptics
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        private static AndroidJavaObject _vibrator;
        private static int _sdk = -1;
#endif

        /// <summary>A short, light buzz. milliseconds = length, strength = 1..255 (Android 8+; older phones ignore it).</summary>
        public static void Pulse(long milliseconds = 60, int strength = 160)
        {
            if (!GameSettings.HapticsOn) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                if (_vibrator == null)
                {
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                        _vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                    using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                        _sdk = version.GetStatic<int>("SDK_INT");
                }
                if (_sdk >= 26)
                {
                    using (var effects = new AndroidJavaClass("android.os.VibrationEffect"))
                    using (var effect = effects.CallStatic<AndroidJavaObject>("createOneShot", milliseconds, Mathf.Clamp(strength, 1, 255)))
                        _vibrator.Call("vibrate", effect);
                }
                else _vibrator.Call("vibrate", milliseconds);
                return;
            }
            catch (System.Exception e) { Debug.LogWarning("Haptics: short vibration failed, using the default one. " + e.Message); }
            Handheld.Vibrate(); // fallback; also makes Unity add the VIBRATE permission to the build
#elif UNITY_IOS && !UNITY_EDITOR
            Handheld.Vibrate(); // iOS has no length control here
#endif
        }

        /// <summary>Old name, kept so nothing breaks.</summary>
        public static void Bump() => Pulse();
    }
}
