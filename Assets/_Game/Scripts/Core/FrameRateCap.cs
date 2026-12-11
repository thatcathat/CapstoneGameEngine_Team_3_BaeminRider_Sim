using UnityEngine;

namespace DeliveryRider
{
    // The frame rate is capped at 144 (user decision 2026-12-11). Uncapped, a fast PC ran 220-260 fps flat out
    // (heat, fan noise, laptop battery). vSync is off in every quality level, so this cap is what limits it.
    // The measure bot sets its own -1 when it starts.
    internal static class FrameRateCap
    {
        internal const int Fps = 144;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Apply() => Application.targetFrameRate = Fps;
    }
}
