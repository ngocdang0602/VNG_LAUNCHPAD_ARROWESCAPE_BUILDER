using UnityEngine;

namespace ArrowEscape
{
    /// <summary>
    /// Runs once when the app starts, before the first scene. Needs no object in any scene.
    ///
    /// Why: on Android (and iOS) Unity runs at 30 FPS unless told otherwise, which feels laggy even in a
    /// light game. This asks for the phone's refresh rate (60, 90, 120...), capped at MaxFps to save battery.
    /// </summary>
    public static class AppSettings
    {
        private const int MaxFps = 120;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Apply()
        {
            QualitySettings.vSyncCount = 0; // targetFrameRate is ignored while VSync is on
            int refresh = Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);
            Application.targetFrameRate = Mathf.Clamp(refresh > 0 ? refresh : 60, 60, MaxFps);
            Screen.sleepTimeout = SleepTimeout.NeverSleep; // screen doesn't dim mid-level
        }
    }
}
