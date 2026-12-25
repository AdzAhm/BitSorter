using UnityEngine;

namespace BitSorter.View
{
    /// <summary>
    /// Puts the player's chosen look on before the first scene.
    /// </summary>
    /// <remarks>
    /// Everything a look decides is read by whatever draws it, as it builds, so the look only has to be the current
    /// one before the scene loads. Hooked before the first scene loads, so no
    /// component in the scene has to remember to do it.
    ///
    /// **Never while the view's tests run** (<c>Application.isEditor</c> is true for them), or each would be drawn in
    /// whatever look the last one picked.
    ///
    /// It put the current look's bloom on every scene as it loaded as well, until Part 16b took bloom out: the overlay
    /// canvas and the shell panel are drawn after post-processing, so it never showed.
    /// </remarks>
    internal static class LookBoot
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Hook()
        {
            if (!Application.isEditor)
                Look.Use(Look.Chosen);
        }
    }
}
