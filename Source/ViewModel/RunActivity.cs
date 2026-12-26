using System;

namespace BitSorter.ViewModel
{
    /// <summary>
    /// Where in a run its signals change: the run cut into equal stretches, each with how much happens in it, for the time
    /// slider to draw along its length. Counted from the settled changes of every signal drawn, on the circuit or the waves.
    /// </summary>
    public static class RunActivity
    {
        /// <summary>The least a stretch with any change in it shows, so that one change beside a thousand is still seen.</summary>
        public const float Least = 0.3f;

        /// <summary>
        /// Fills <paramref name="into"/>, a stretch of the run each from its start to its end, with 0 where nothing changes and
        /// otherwise <see cref="Least"/> to 1, the busiest stretch 1. A signal's starting value is no change.
        /// </summary>
        public static void Fill(WorkbenchModel model, float[] into)
        {
            if (into == null)
                throw new ArgumentNullException(nameof(into));
            Array.Clear(into, 0, into.Length);
            if (model == null || into.Length == 0 || model.End <= 0)
                return;

            for (int signal = 0; signal < model.SignalCount; signal++)
            {
                SignalTrack track = model.TrackOf(signal);
                for (int i = 1; track != null && i < track.Count; i++)
                {
                    long time = track.TimeOf(i);
                    if (time < 0 || time > model.End)
                        continue;
                    into[Math.Min(into.Length - 1, (int)((double)time / model.End * into.Length))]++;
                }
            }

            float most = 0f;
            foreach (float count in into)
                most = Math.Max(most, count);
            // By its root: a clock's edge moves a whole datapath, and beside it the changes after it would all be the least.
            for (int i = 0; i < into.Length; i++)
                if (into[i] > 0f)
                    into[i] = Least + (1f - Least) * (float)Math.Sqrt(into[i] / most);
        }
    }
}
