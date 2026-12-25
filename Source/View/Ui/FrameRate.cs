namespace BitSorter.View
{
    /// <summary>
    /// Whether the frame-rate counter is in the corner, remembered. How often the page is drawn is the browser's to say, in the
    /// download as well, so there is no vertical sync and no cap to set here.
    /// </summary>
    public static class FrameRate
    {
        /// <summary>Where the frame-rate counter's switch is kept.</summary>
        public const string CounterKey = "bitsorter.fpsCounter";

        /// <summary>
        /// Whether <see cref="FrameRateCounter"/> is in the corner: off until the player asks for it.
        /// </summary>
        public static bool ShowsCounter => Preferences.GetInt(CounterKey, 0) != 0;

        /// <summary>Stores whether the counter is shown. The counter itself notices on its next frame.</summary>
        public static void SetCounter(bool on) => Preferences.SetInt(CounterKey, on ? 1 : 0);
    }
}
