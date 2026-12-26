using System;
using System.Collections.Generic;

namespace BitSorter.Board
{
    // The room between two columns, and who runs up and down it where.
    public static partial class LayeredLayout
    {
        /// <summary>
        /// The gap between two columns: each net that changes height there runs up or down it on a track of its own, the tracks in
        /// the order that makes the fewest wires cross.
        /// </summary>
        /// <remarks>
        /// A net comes into the gap at heights on its left side and goes out at heights on its right. Where one comes in at the
        /// height another goes out at, the first has to be left of the second, or the two would be drawn along each other. Where
        /// that goes round in a circle -- two nets that change places -- one of them takes two tracks, one at each side, and
        /// crosses between them at a height nobody else is at.
        /// </remarks>
        private sealed class Tracks
        {
            /// <summary>The most nets whose every order is weighed; more are put in the order of their heights.</summary>
            private const int Weighed = 400;

            private sealed class Run
            {
                public int Net;
                public readonly SortedSet<int> Left = new SortedSet<int>(), Right = new SortedSet<int>();
                public int[] In, Out;          // the same, once all are in
                public int Low, High;
                public int Track = -1, Other = -1, Across;   // the second track, and the height between the two, for one that has two
            }

            private readonly Dictionary<int, Run> _runs = new Dictionary<int, Run>();
            private readonly HashSet<int> _taken = new HashSet<int>();

            /// <summary>How many tracks there are side by side.</summary>
            public int Count { get; private set; }

            /// <summary>Where the first track is, and how far each is from the next.</summary>
            public double First, Pitch;

            private static int Key(double height) => (int)Math.Round(height * 4);

            public void Comes(int net, double height, bool left)
            {
                if (!_runs.TryGetValue(net, out Run run))
                    _runs[net] = run = new Run { Net = net };
                (left ? run.Left : run.Right).Add(Key(height));
                _taken.Add(Key(height));
            }

            /// <summary>The bends a net's wire makes in the gap, from one height, on its left side or its right, to another.</summary>
            public void Bends(int net, double from, bool fromLeft, double to, bool toLeft, List<Point> bends)
            {
                if (Key(from) == Key(to) && fromLeft != toLeft)
                    return;
                Run run = _runs[net];
                double first = First + (fromLeft || run.Other < 0 ? run.Track : run.Other) * Pitch, second = First + (toLeft || run.Other < 0 ? run.Track : run.Other) * Pitch;
                bends.Add(new Point(first, from));
                if (first != second)
                {
                    bends.Add(new Point(first, run.Across / 4.0));
                    bends.Add(new Point(second, run.Across / 4.0));
                }
                bends.Add(new Point(second, to));
            }

            public void Settle()
            {
                var runs = new List<Run>();
                foreach (Run run in _runs.Values)
                {
                    run.In = new int[run.Left.Count];
                    run.Left.CopyTo(run.In);
                    run.Out = new int[run.Right.Count];
                    run.Right.CopyTo(run.Out);
                    run.Low = Math.Min(run.In.Length > 0 ? run.In[0] : int.MaxValue, run.Out.Length > 0 ? run.Out[0] : int.MaxValue);
                    run.High = Math.Max(run.In.Length > 0 ? run.In[run.In.Length - 1] : int.MinValue, run.Out.Length > 0 ? run.Out[run.Out.Length - 1] : int.MinValue);
                    if (run.Low < run.High)
                        runs.Add(run);
                }
                if (runs.Count == 0)
                    return;
                runs.Sort((a, b) => a.Net.CompareTo(b.Net));

                // Who has to be left of whom.
                var goesOut = new Dictionary<int, int>();
                for (int i = 0; i < runs.Count; i++)
                    foreach (int height in runs[i].Out)
                        goesOut[height] = i;
                var must = new List<(int Left, int Right)>();
                for (int i = 0; i < runs.Count; i++)
                    foreach (int height in runs[i].In)
                        if (goesOut.TryGetValue(height, out int other) && other != i)
                            must.Add((i, other));

                int[] order = runs.Count <= Weighed ? Weigh(runs, must) : ByHeight(runs);
                var at = new int[runs.Count];
                for (int k = 0; k < order.Length; k++)
                    at[order[k]] = k;

                // The ones in the way of the most others take two tracks, until nobody is.
                var twice = new List<Run>();
                var split = new bool[runs.Count];
                while (true)
                {
                    var wrong = new int[runs.Count];
                    int worst = -1;
                    foreach ((int left, int right) in must)
                        if (!split[left] && !split[right] && at[left] > at[right])
                        {
                            wrong[left]++;
                            wrong[right]++;
                        }
                    for (int i = 0; i < wrong.Length; i++)
                        if (wrong[i] > 0 && (worst < 0 || wrong[i] > wrong[worst]))
                            worst = i;
                    if (worst < 0)
                        break;
                    split[worst] = true;
                    Run run = runs[worst];
                    int middle = (run.Low + run.High) / 2;
                    for (int off = 0; ; off = off <= 0 ? 1 - off : -off)
                        if (_taken.Add(middle + off))
                        {
                            run.Across = middle + off;
                            break;
                        }
                    twice.Add(run);
                }

                // Each on the first track past everyone before it that it would touch.
                var stood = new List<(int Low, int High, int Track)>();
                foreach (Run run in twice)
                    if (run.In.Length > 0)
                        run.Track = run.Out.Length > 0 ? Stand(Math.Min(run.In[0], run.Across), Math.Max(run.In[run.In.Length - 1], run.Across)) : Stand(run.Low, run.High);
                foreach (int i in order)
                    if (!split[i])
                        runs[i].Track = Stand(runs[i].Low, runs[i].High);
                foreach (Run run in twice)
                    if (run.In.Length == 0)
                        run.Track = Stand(run.Low, run.High);
                    else if (run.Out.Length > 0)
                        run.Other = Stand(Math.Min(run.Out[0], run.Across), Math.Max(run.Out[run.Out.Length - 1], run.Across));

                int Stand(int low, int high)
                {
                    int track = 0;
                    foreach ((int Low, int High, int Track) other in stood)
                        if (other.Track >= track && low <= other.High && high >= other.Low)
                            track = other.Track + 1;
                    stood.Add((low, high, track));
                    Count = Math.Max(Count, track + 1);
                    return track;
                }
            }

            /// <summary>
            /// The order with few crossings: for each two nets that pass each other, which way round crosses less is found, and the
            /// nets then taken from the left or the right, the one with the least against it each time.
            /// </summary>
            private static int[] Weigh(List<Run> runs, List<(int Left, int Right)> must)
            {
                int n = runs.Count;
                var better = new int[n, n];    // how much better i is left of j than right of it
                for (int i = 0; i < n; i++)
                    for (int j = i + 1; j < n; j++)
                    {
                        Run a = runs[i], b = runs[j];
                        if (a.Low > b.High || b.Low > a.High)
                            continue;
                        int leftOf = Within(a.Out, b) + Within(b.In, a), rightOf = Within(b.Out, a) + Within(a.In, b);
                        better[i, j] = rightOf - leftOf;
                        better[j, i] = leftOf - rightOf;
                    }
                const int always = 100000;
                foreach ((int left, int right) in must)
                {
                    better[left, right] += always;
                    better[right, left] -= always;
                }

                // Those with nobody better left of them go to the left, those with nobody better right of them to the right, and
                // between, whoever has the most for being left and the least against it.
                var by = new long[n];
                var against = new int[n];
                var with = new int[n];
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < n; j++)
                    {
                        by[i] += better[i, j];
                        if (better[i, j] < 0)
                            against[i]++;
                        else if (better[i, j] > 0)
                            with[i]++;
                    }
                var done = new bool[n];
                var order = new int[n];
                int first = 0, last = n - 1;
                while (first <= last)
                {
                    int next = -1;
                    bool left = true;
                    for (int i = 0; i < n && next < 0; i++)
                        if (!done[i] && against[i] == 0)
                            next = i;
                    for (int i = n - 1; i >= 0 && next < 0; i--)
                        if (!done[i] && with[i] == 0)
                        {
                            next = i;
                            left = false;
                        }
                    if (next < 0)
                        for (int i = 0; i < n; i++)
                            if (!done[i] && (next < 0 || by[i] > by[next]))
                                next = i;
                    done[next] = true;
                    order[left ? first++ : last--] = next;
                    for (int i = 0; i < n; i++)
                    {
                        by[i] -= better[i, next];
                        if (better[i, next] < 0)
                            against[i]--;
                        else if (better[i, next] > 0)
                            with[i]--;
                    }
                }
                return order;

                static int Within(int[] heights, Run run)
                {
                    int count = 0;
                    foreach (int height in heights)
                        if (height >= run.Low && height <= run.High)
                            count++;
                    return count;
                }
            }

            /// <summary>The order of a great many: those that go down, the lowest on the left, then those that go up, the highest first.</summary>
            private static int[] ByHeight(List<Run> runs)
            {
                var order = new int[runs.Count];
                for (int i = 0; i < order.Length; i++)
                    order[i] = i;
                Array.Sort(order, (i, j) =>
                {
                    bool up = Up(runs[i]), other = Up(runs[j]);
                    if (up != other)
                        return up ? 1 : -1;
                    int by = runs[i].Low.CompareTo(runs[j].Low);
                    return by != 0 ? up ? -by : by : i.CompareTo(j);
                });
                return order;

                static bool Up(Run run) => run.In.Length > 0 && run.In[0] == run.Low;
            }
        }
    }
}
