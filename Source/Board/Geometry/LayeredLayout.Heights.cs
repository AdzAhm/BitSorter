using System;
using System.Collections.Generic;

namespace BitSorter.Board
{
    // Where each part stands down its column, and each wire that goes by it.
    public static partial class LayeredLayout
    {
        /// <summary>
        /// What stands in the columns: the parts, by their index, and after them a line for each net through each column it goes by.
        /// A line keeps its place among the parts as a part does, so a long wire runs between them where it was left room.
        /// </summary>
        private sealed class Columns
        {
            /// <summary>The most lines a drawing is given: past it, the wires that go furthest are given lanes over or under everything instead.</summary>
            private const int Most = 25000;

            /// <summary>The room round a line: from a part, and from the next line.</summary>
            private const double FromPart = 0.5, FromLine = 0.25;

            /// <summary>How much more a line is kept straight than a part is kept level with what it comes from.</summary>
            private const double Straight = 8;

            /// <summary>From one pin or line to the next, on one net.</summary>
            public readonly struct Step
            {
                public Step(int from, int to, double fromAt, double toAt, int net, bool under)
                {
                    From = from;
                    To = to;
                    FromAt = fromAt;
                    ToAt = toAt;
                    Net = net;
                    Under = under;
                }

                public readonly int From, To, Net;

                /// <summary>How far above the part's own height, or below, the wire leaves it and comes to it.</summary>
                public readonly double FromAt, ToAt;

                /// <summary>Whether it comes to a pin on the part's underside or top.</summary>
                public readonly bool Under;
            }

            public readonly int Parts, Count;
            public readonly List<Step> Steps = new List<Step>();
            public double[] Y;

            private readonly PartOutline[] _outlines;
            private readonly List<int> _column;
            private readonly ISet<int> _first;
            private readonly Dictionary<(int Net, int Column, bool Back), int> _lines = new Dictionary<(int, int, bool), int>();
            private readonly List<int>[] _order, _into, _outOf;
            private readonly double[] _place;

            /// <summary>Whether each has a wire to the column beside it that could be straight.</summary>
            private readonly bool[] _near;

            /// <summary>The furthest a net may go by and have lines.</summary>
            private readonly int _longest;

            public Columns(int columns, List<int>[] parts, int[] column, PartOutline[] outlines, IReadOnlyList<LayoutLink> links, ISet<int> first)
            {
                Parts = column.Length;
                _outlines = outlines;
                _first = first;
                _column = new List<int>(column);

                var by = new Dictionary<int, HashSet<(int, int, bool)>>();
                foreach (LayoutLink link in links)
                    if (Links(link))
                    {
                        (int start, int past, int step) = Way(link);
                        int far = Math.Abs(past - start);
                        if (!by.TryGetValue(far, out HashSet<(int, int, bool)> there))
                            by[far] = there = new HashSet<(int, int, bool)>();
                        there.Add((link.Net, column[link.From], step < 0));
                    }
                var fars = new List<int>(by.Keys);
                fars.Sort();
                long total = 0;
                _longest = 0;
                foreach (int far in fars)
                {
                    total += (long)far * by[far].Count;
                    if (total > Most)
                        break;
                    _longest = far;
                }

                var stepped = new HashSet<(int, int, double, double, int)>();
                foreach (LayoutLink link in links)
                {
                    if (!Links(link))
                        continue;
                    (int start, int past, int step) = Way(link);
                    if (Math.Abs(past - start) > _longest)
                    {
                        Far(link);
                        continue;
                    }
                    int before = link.From;
                    double at = Offset(link.From, link.FromPin, out bool _);
                    for (int c = start; c != past; c += step)
                    {
                        if (!_lines.TryGetValue((link.Net, c, step < 0), out int line))
                        {
                            _lines[(link.Net, c, step < 0)] = line = _column.Count;
                            _column.Add(c);
                        }
                        Add(new Step(before, line, at, 0, link.Net, false));
                        before = line;
                        at = 0;
                    }
                    double to = Offset(link.To, link.ToPin, out bool under);
                    Add(new Step(before, link.To, at, to, link.Net, under));
                }

                void Add(Step step)
                {
                    if (stepped.Add((step.From, step.To, step.FromAt, step.ToAt, step.Net)))
                        Steps.Add(step);
                }

                Count = _column.Count;
                Y = new double[Count];
                _place = new double[Count];
                _near = new bool[Count];
                _into = new List<int>[Count];
                _outOf = new List<int>[Count];
                for (int i = 0; i < Count; i++)
                {
                    _into[i] = new List<int>();
                    _outOf[i] = new List<int>();
                }
                for (int i = 0; i < Steps.Count; i++)
                {
                    _outOf[Steps[i].From].Add(i);
                    _into[Steps[i].To].Add(i);
                }
                _order = new List<int>[columns];
                for (int c = 0; c < columns; c++)
                    _order[c] = new List<int>(parts[c]);
                for (int i = Parts; i < Count; i++)
                    _order[_column[i]].Add(i);
                Order();
                Heights();
                Gather();
                Close();
                Straighten();
                Lay();
            }

            public static bool Links(LayoutLink link) => link.From >= 0 && link.To >= 0;

            public int ColumnOf(int v) => _column[v];

            /// <summary>The columns a link goes by: forward, those between; back, or to its own column, its two ends' as well, which it goes round.</summary>
            private (int First, int Past, int Step) Way(LayoutLink link)
            {
                int from = _column[link.From], to = _column[link.To];
                return to > from ? (from + 1, to, 1) : (from, to - 1, -1);
            }

            /// <summary>What a link goes through, its two parts and the lines between; null for one that goes by a lane (<see cref="LaneOf"/>).</summary>
            public List<int> Through(LayoutLink link)
            {
                (int start, int past, int step) = Way(link);
                if (Math.Abs(past - start) > _longest)
                    return null;
                var through = new List<int> { link.From };
                for (int c = start; c != past; c += step)
                    through.Add(_lines[(link.Net, c, step < 0)]);
                through.Add(link.To);
                return through;
            }

            /// <summary>
            /// How far above a part's own height the wire to or from a pin of it runs beside it: at the pin, or, for one on the
            /// underside or the top, clear of the part, the pins further along further out so that no wire crosses another's.
            /// </summary>
            public double Offset(int part, string name, out bool under)
            {
                under = false;
                if (name == null || !_outlines[part].TryPin(name, out PinSpot spot))
                    return 0;
                under = spot.Facing == Facing.Up || spot.Facing == Facing.Down;
                if (!under)
                    return spot.At.Y;
                int before = 0;
                foreach (PinSpot pin in _outlines[part].Pins)
                    if (pin.Facing == spot.Facing && pin.At.X < spot.At.X)
                        before++;
                double off = WireGeometry.Stub + 0.25 * before;
                return spot.Facing == Facing.Down ? Math.Min(spot.At.Y, _outlines[part].Bottom) - off : Math.Max(spot.At.Y, _outlines[part].Top) + off;
            }

            /// <summary>
            /// A net's lane: a height clear over the whole drawing, or under it, that it runs along from the gap beside its driver
            /// to the gaps beside its readers. An adder of 800 bits is 1,600 columns of carries, and a line through each for every
            /// bit still waiting for its carry is over a million.
            /// </summary>
            public sealed class Lane
            {
                public int Net, First = int.MaxValue, Last = -1;
                public double Y;
            }

            /// <summary>Every net's lane, for the nets that have one.</summary>
            public readonly Dictionary<int, Lane> Lanes = new Dictionary<int, Lane>();

            /// <summary>The links that go by one.</summary>
            public readonly List<LayoutLink> ByLane = new List<LayoutLink>();

            /// <summary>For each part with a link that goes by a lane, the parts at the other ends.</summary>
            private readonly Dictionary<int, List<int>> _far = new Dictionary<int, List<int>>();

            private void Far(LayoutLink link)
            {
                if (!Lanes.TryGetValue(link.Net, out Lane lane))
                    Lanes[link.Net] = lane = new Lane { Net = link.Net };
                int leaves = _column[link.From] + 1, comes = _column[link.To];
                lane.First = Math.Min(lane.First, Math.Min(leaves, comes));
                lane.Last = Math.Max(lane.Last, Math.Max(leaves, comes));
                ByLane.Add(link);
                Other(link.From, link.To);
                Other(link.To, link.From);

                void Other(int v, int u)
                {
                    if (!_far.TryGetValue(v, out List<int> others))
                        _far[v] = others = new List<int>();
                    others.Add(u);
                }
            }

            /// <summary>
            /// Each lane its height: over the drawing for a net that starts nearer the left end than it stops from the right, under
            /// it for the rest, the shortest nearest the parts, so that one that turns down crosses only those shorter.
            /// </summary>
            private void Lay()
            {
                if (Lanes.Count == 0)
                    return;
                double top = double.MinValue, bottom = double.MaxValue;
                for (int v = 0; v < Count; v++)
                {
                    top = Math.Max(top, Y[v] + Top(v) + (v < Parts ? Beside(v, Facing.Up) : 0));
                    bottom = Math.Min(bottom, Y[v] + Bottom(v) - (v < Parts ? Beside(v, Facing.Down) : 0));
                }
                top = Math.Ceiling(top + 1);
                bottom = Math.Floor(bottom - 1);
                var lanes = new List<Lane>(Lanes.Values);
                lanes.Sort((a, b) => a.Last - a.First != b.Last - b.First ? (a.Last - a.First).CompareTo(b.Last - b.First) : a.Net.CompareTo(b.Net));
                // How many lanes lie so far over each gap, and under it: one goes outside all that lie anywhere along it.
                int gaps = _order.Length + 1;
                var over = new int[gaps];
                var under = new int[gaps];
                foreach (Lane lane in lanes)
                {
                    bool up = lane.First <= gaps - 1 - lane.Last;
                    int[] there = up ? over : under;
                    int level = 0;
                    for (int g = lane.First; g <= lane.Last; g++)
                        level = Math.Max(level, there[g]);
                    for (int g = lane.First; g <= lane.Last; g++)
                        there[g] = level + 1;
                    lane.Y = up ? top + 0.25 * level : bottom - 0.25 * level;
                }
            }

            /// <summary>The order down each column: each by the mean place of what it links to in the column beside, back and forth.</summary>
            private void Order()
            {
                int columns = _order.Length;
                var key = new double[Count];
                for (int c = 0; c < columns; c++)
                    Number(c);
                for (int sweep = 0; sweep < (Count > Many ? 6 : 8); sweep++)
                    for (int s = 0; s < columns; s++)
                    {
                        int c = sweep % 2 == 0 ? s : columns - 1 - s, towards = sweep % 2 == 0 ? c - 1 : c + 1;
                        foreach (int v in _order[c])
                        {
                            double sum = 0;
                            int count = 0;
                            foreach (int i in _into[v])
                                Take(Steps[i].From);
                            foreach (int i in _outOf[v])
                                Take(Steps[i].To);
                            key[v] = count > 0 ? sum / count : _place[v];

                            void Take(int u)
                            {
                                if (_column[u] != towards)
                                    return;
                                sum += _place[u];
                                count++;
                            }
                        }
                        _order[c].Sort((a, b) => key[a] != key[b] ? key[a].CompareTo(key[b]) : _place[a] != _place[b] ? _place[a].CompareTo(_place[b]) : a.CompareTo(b));
                        Number(c);
                    }

                // Places from 0 to 1 down the column, so a column of few and one of many compare.
                void Number(int c)
                {
                    for (int k = 0; k < _order[c].Count; k++)
                        _place[_order[c][k]] = (k + 0.5) / _order[c].Count;
                }
            }

            /// <summary>Parts and lines past which a drawing is swept fewer times, to open in good time.</summary>
            private const int Many = 4000;

            /// <summary>How many times the columns are stood, forward and back in turn.</summary>
            private const int Sweeps = 9;

            /// <summary>Whether every column has been stood once, so that a height is one chosen and not where the part was first put.</summary>
            private bool _stood;

            private void Heights()
            {
                for (int v = 0; v < Count; v++)
                {
                    foreach (int i in _into[v])
                        _near[v] |= !Steps[i].Under && _column[Steps[i].From] != _column[v];
                    foreach (int i in _outOf[v])
                        _near[v] |= !Steps[i].Under && _column[Steps[i].To] != _column[v];
                }
                // Each by what it comes from, then back by what it goes to, and again: a wire that had to step aside in one column is
                // brought to where it stepped to from the other side, and is straight.
                for (int sweep = 0; sweep < (Count > Many ? 5 : Sweeps); sweep++)
                    for (int s = 0; s < _order.Length; s++)
                        if (sweep % 2 == 0)
                            Stand(s, true);
                        else
                        {
                            _stood = true;
                            Stand(_order.Length - 1 - s, false);
                        }
            }

            /// <summary>
            /// What hangs together moved as one towards what it is wired to. Stood one at a time, a few parts level with each other
            /// each stay for the others' sake, however far the rest of the drawing is: a processor's forwarding drew twice as tall
            /// as it needed. What hangs together is what wires join that climb no more than so far, further each time round.
            /// </summary>
            private void Gather()
            {
                (int[] above, int[] below) = Beside();
                var group = new int[Count];
                var members = new List<int>[Count];
                for (int round = 0; round < (Count > Many ? 1 : 2); round++)
                    foreach (double climb in _climbs)
                    {
                        for (int v = 0; v < Count; v++)
                        {
                            group[v] = v;
                            members[v] = null;
                        }
                        foreach (Step step in Steps)
                            if (Math.Abs(Climb(step)) <= climb)
                                group[Root(step.From)] = Root(step.To);
                        for (int v = 0; v < Count; v++)
                            (members[Root(v)] ??= new List<int>()).Add(v);
                        for (int g = 0; g < Count; g++)
                            if (members[g] != null && members[g].Count < Count)
                                Move(g);
                    }

                int Root(int v)
                {
                    while (group[v] != v)
                        v = group[v] = group[group[v]];
                    return v;
                }

                void Move(int g)
                {
                    _wants.Clear();
                    double up = double.MaxValue, down = double.MaxValue;   // the room over it and under it
                    foreach (int v in members[g])
                    {
                        foreach (int i in _outOf[v])
                            if (Root(Steps[i].To) != g)
                                _wants.Add(Climb(Steps[i]));
                        foreach (int i in _into[v])
                            if (Root(Steps[i].From) != g)
                                _wants.Add(-Climb(Steps[i]));
                        if (above[v] >= 0 && Root(above[v]) != g)
                            up = Math.Min(up, Y[above[v]] + Bottom(above[v]) - Between(above[v], v) - Y[v] - Top(v));
                        if (below[v] >= 0 && Root(below[v]) != g)
                            down = Math.Min(down, Y[v] + Bottom(v) - Between(v, below[v]) - Y[below[v]] - Top(below[v]));
                    }
                    if (_wants.Count == 0)
                        return;
                    _wants.Sort();
                    double low = _wants[(_wants.Count - 1) / 2], high = _wants[_wants.Count / 2];
                    double by = low > 0 ? Math.Min(low, up) : high < 0 ? Math.Max(high, -down) : 0;
                    by = by > 0 ? Math.Floor(by * 4 + 1e-6) / 4 : Math.Ceiling(by * 4 - 1e-6) / 4;
                    if (low > 0 ? by <= 0 : by >= 0)
                        return;
                    foreach (int v in members[g])
                        Y[v] += by;
                }
            }

            /// <summary>How far a wire may climb and its two ends still hang together, each time round of <see cref="Gather"/>.</summary>
            private static readonly double[] _climbs = { 0, 1.5, 3, 6, 12 };

            /// <summary>How far up a wire goes from one end to the other; down is less than nothing.</summary>
            private double Climb(Step step) => Y[step.To] + step.ToAt - Y[step.From] - step.FromAt;

            /// <summary>Every band right across the drawing that nothing stands in, no line either, made no taller than the room between two parts.</summary>
            private void Close()
            {
                var spans = new List<(double Top, double Bottom, int Node)>(Count);
                for (int v = 0; v < Count; v++)
                    spans.Add((Y[v] + Top(v) + (v < Parts ? Beside(v, Facing.Up) : 0), Y[v] + Bottom(v) - (v < Parts ? Beside(v, Facing.Down) : 0), v));
                spans.Sort((a, b) => a.Top != b.Top ? b.Top.CompareTo(a.Top) : a.Node.CompareTo(b.Node));
                double reached = double.MaxValue, raise = 0;
                foreach ((double top, double bottom, int v) in spans)
                {
                    if (reached != double.MaxValue && reached - top > RowGap)
                        raise += Math.Floor((reached - top - RowGap) * 4 + 1e-6) / 4;
                    reached = Math.Min(reached, bottom);
                    Y[v] += raise;
                }
            }

            /// <summary>What stands next over each in its column, and next under it; -1 for nothing.</summary>
            private (int[] Above, int[] Below) Beside()
            {
                var above = new int[Count];
                var below = new int[Count];
                foreach (List<int> here in _order)
                    for (int k = 0; k < here.Count; k++)
                    {
                        above[here[k]] = k > 0 ? here[k - 1] : -1;
                        below[here[k]] = k + 1 < here.Count ? here[k + 1] : -1;
                    }
                return (above, below);
            }

            /// <summary>
            /// Every long wire once more, by itself: as much of it as can stand at one height between its neighbours put at one, at
            /// the pin's at either end where it can be. The columns, stood one at a time, leave a step here and there that nothing asks for.
            /// </summary>
            private void Straighten()
            {
                (int[] above, int[] below) = Beside();
                for (int pass = 0; pass < 2; pass++)
                    for (int v = Parts; v < Count; v++)
                    {
                        // From the line a wire's way through the columns starts at, on along the lines after it.
                        if (_into[v].Count != 1 || Steps[_into[v][0]].From >= Parts)
                            continue;
                        int at = v;
                        double? want = Y[Steps[_into[v][0]].From] + Steps[_into[v][0]].FromAt;
                        while (at >= 0)
                        {
                            _run.Clear();
                            double low = double.MinValue, high = double.MaxValue;
                            double? end = null;
                            while (at >= 0)
                            {
                                double bottom = Math.Max(low, below[at] < 0 ? double.MinValue : Y[below[at]] + Top(below[at]) + Between(at, below[at]));
                                double top = Math.Min(high, above[at] < 0 ? double.MaxValue : Y[above[at]] + Bottom(above[at]) - Between(above[at], at));
                                if (bottom > top + 1e-9)
                                    break;
                                (low, high) = (bottom, top);
                                _run.Add(at);
                                int next = -1;
                                foreach (int i in _outOf[at])
                                    if (Steps[i].To >= Parts)
                                        next = Steps[i].To;
                                    else if (!Steps[i].Under)
                                        end = Y[Steps[i].To] + Steps[i].ToAt;
                                at = next;
                            }
                            if (_run.Count == 0)
                                break; // squeezed closer than it should stand: left where it is
                            double height;
                            if (want is double start && start >= low - 1e-9 && start <= high + 1e-9)
                                height = start;
                            else if (end is double stop && stop >= low - 1e-9 && stop <= high + 1e-9)
                                height = stop;
                            else
                            {
                                _wants.Clear();
                                foreach (int u in _run)
                                    _wants.Add(Y[u]);
                                _wants.Sort();
                                double near = want ?? end ?? _wants[_wants.Count / 2];
                                height = Math.Max(low, Math.Min(high, near));
                            }
                            height = height == high ? Math.Floor(height * 4 + 1e-6) / 4 : height == low ? Math.Ceiling(height * 4 - 1e-6) / 4 : Snap(height);
                            foreach (int u in _run)
                                Y[u] = height;
                            want = height;
                        }
                    }
            }

            private readonly List<int> _run = new List<int>();

            private double Top(int v) => v < Parts ? _outlines[v].Top : 0;
            private double Bottom(int v) => v < Parts ? _outlines[v].Bottom : 0;

            /// <summary>The room between two that stand one under the other.</summary>
            private double Between(int above, int below)
            {
                bool part = above < Parts, other = below < Parts;
                double gap = part && other ? RowGap : part || other ? FromPart : FromLine;
                if (part)
                    gap = Math.Max(gap, Beside(above, Facing.Down) + (other ? FromPart : FromLine));
                if (other)
                    gap = Math.Max(gap, Beside(below, Facing.Up) + (part ? FromPart : FromLine));
                return gap;
            }

            /// <summary>How far under a part, or over it, the wires to its pins there run.</summary>
            private double Beside(int v, Facing facing)
            {
                int pins = 0;
                foreach (PinSpot pin in _outlines[v].Pins)
                    if (pin.Facing == facing)
                        pins++;
                return pins == 0 ? 0 : WireGeometry.Stub + 0.25 * (pins - 1);
            }

            /// <summary>
            /// A column stood down in its order, the whole as near where each wants to be as the room between them lets it: a run of
            /// them that want the same place takes the middle one's, so that its wire at least is straight.
            /// </summary>
            private void Stand(int c, bool before)
            {
                List<int> here = _order[c];
                if (here.Count == 0)
                    return;
                var under = new double[here.Count];   // how far below the first each stands at the least
                for (int k = 1; k < here.Count; k++)
                    under[k] = under[k - 1] - Bottom(here[k - 1]) + Between(here[k - 1], here[k]) + Top(here[k]);

                var runs = new List<(List<(double At, double Weight)> Wants, double Weight, double Middle, int Last)>();   // no list for a run of one
                double last = 0;
                for (int k = 0; k < here.Count; k++)
                {
                    double? wanted = Wanted(here[k], c, before, out double weight);
                    if (wanted == null)
                        weight = 1e-3;
                    last = wanted + under[k] ?? last;
                    var run = (Wants: (List<(double At, double Weight)>)null, Weight: weight, Middle: last, Last: k);
                    while (runs.Count > 0 && run.Middle > runs[runs.Count - 1].Middle)
                    {
                        var above = runs[runs.Count - 1];
                        runs.RemoveAt(runs.Count - 1);
                        List<(double At, double Weight)> more = above.Wants ?? new List<(double At, double Weight)> { (above.Middle, above.Weight) };
                        List<(double At, double Weight)> fewer = run.Wants ?? new List<(double At, double Weight)> { (run.Middle, run.Weight) };
                        if (more.Count < fewer.Count)
                            (more, fewer) = (fewer, more);
                        foreach ((double At, double Weight) want in fewer)
                        {
                            int at = more.BinarySearch(want);
                            more.Insert(at < 0 ? ~at : at, want);
                        }
                        run = (more, above.Weight + run.Weight, Middle(more, above.Weight + run.Weight), run.Last);
                    }
                    runs.Add(run);
                }

                int next = 0;
                double ceiling = double.MaxValue;
                foreach (var run in runs)
                    for (; next <= run.Last; next++)
                    {
                        double at = Math.Min(Snap(run.Middle - under[next]), ceiling);
                        Y[here[next]] = at;
                        if (next + 1 < here.Count)
                            ceiling = Math.Floor((at - (under[next + 1] - under[next])) * 4 + 1e-6) / 4;
                    }
            }

            private static double Middle(List<(double At, double Weight)> wants, double weight)
            {
                double passed = 0;
                foreach ((double At, double Weight) want in wants)
                    if ((passed += want.Weight) >= weight / 2 - 1e-9)
                        return want.At;
                return wants[wants.Count - 1].At;
            }

            private readonly List<double> _wants = new List<double>();

            /// <summary>The height that makes the most of a part's or a line's wires straight; null for one that nothing placed yet links to.</summary>
            private double? Wanted(int v, int c, bool before, out double weight)
            {
                _wants.Clear();
                weight = 1;
                foreach (int i in _into[v])
                {
                    Step step = Steps[i];
                    if (before ? _column[step.From] < c : _column[step.From] > c)
                        if (!step.Under)
                            _wants.Add(Y[step.From] + step.FromAt - step.ToAt);
                }
                foreach (int i in _outOf[v])
                {
                    Step step = Steps[i];
                    if (before ? _column[step.To] < c : _column[step.To] > c)
                        if (!step.Under)
                            _wants.Add(Y[step.To] + step.ToAt - step.FromAt);
                }
                // A line that turns back beside its own part keeps by it, and brings the rest of the way back with it.
                if (v >= Parts)
                {
                    int beside = -1;
                    foreach (int i in _into[v])
                        if (Steps[i].From < Parts && _column[Steps[i].From] == c)
                            beside = Steps[i].From;
                    foreach (int i in _outOf[v])
                        if (Steps[i].To < Parts && _column[Steps[i].To] == c)
                            beside = Steps[i].To;
                    if (beside >= 0 && _stood)
                    {
                        _wants.Clear();
                        _wants.Add(Y[beside]);
                    }
                }
                if (_wants.Count == 0)
                {
                    if (!_stood)
                        return null;
                    if (_near[v])
                        return Y[v];
                    // Nothing beside it to be level with: by what it is wired to all the same -- a pin underneath a part, a line
                    // back round its own column -- so that it stands near that and not wherever it was first put.
                    foreach (int i in _into[v])
                        _wants.Add(Y[Steps[i].From] + Steps[i].FromAt - Steps[i].ToAt);
                    foreach (int i in _outOf[v])
                        _wants.Add(Y[Steps[i].To] + Steps[i].ToAt - Steps[i].FromAt);
                    if (_wants.Count == 0 && _far.TryGetValue(v, out List<int> others))
                        foreach (int u in others)
                            _wants.Add(Y[u]);
                    if (_wants.Count == 0)
                        return Y[v];
                }
                _wants.Sort();
                int middle = (_wants.Count - 1) / 2;
                if (v >= Parts)
                    weight = Straight;
                return _wants[middle];
            }
        }
    }
}
