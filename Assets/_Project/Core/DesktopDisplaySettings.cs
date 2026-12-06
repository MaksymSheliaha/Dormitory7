using UnityEngine;

namespace Dormitory7.Core
{
    internal static class DesktopDisplaySettings
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Apply()
        {
#if UNITY_EDITOR || UNITY_STANDALONE
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
#endif
#if UNITY_STANDALONE && !UNITY_EDITOR
            Screen.SetResolution(1920, 1080, Screen.fullScreenMode);
#endif
        }
    }
}
