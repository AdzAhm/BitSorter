namespace BitSorter.View
{
    /// <summary>
    /// In place of the Unity build's statistics, which go to Unity: this build counts nothing and sends nothing, and says so
    /// by standing at off whatever is asked of it.
    /// </summary>
    public static class GameAnalytics
    {
        public static bool Reporting => false;
        public static void SetReporting(bool reporting) { }
        public static void ExerciseStarted(string id) { }
        public static void ExerciseSolved(string id) { }
    }
}
