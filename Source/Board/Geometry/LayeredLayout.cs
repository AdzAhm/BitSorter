using System;
using System.Collections.Generic;

namespace BitSorter.Board
{
    /// <summary>One wire for <see cref="LayeredLayout"/>: the parts it joins, by their index, driver first; its net; and the pin at each end.</summary>
    public readonly struct LayoutLink
    {
        public LayoutLink(int from, int to, int net, string fromPin, string toPin)
        {
            From = from;
            To = to;
            Net = net;
            FromPin = fromPin;
            ToPin = toPin;
        }

        public readonly int From, To, Net;
        public readonly string FromPin, ToPin;

        public void Deconstruct(out int from, out int to, out int net, out string fromPin, out string toPin) =>
            (from, to, net, fromPin, toPin) = (From, To, Net, FromPin, ToPin);
    }

    /// <summary>
    /// Parts placed in columns by how far they are from the inputs (Part 15h-4): the inputs on the left, each part a column
    /// past everything that feeds it, the outputs on the right, a register after the logic that gives it its next value --
    /// so a value runs left to right, as the textbook draws a circuit, and a register's output comes back round. Within a
    /// column, the parts are ordered to cross fewer wires and stood level with what feeds them, as near as they fit; a
    /// column far taller than the drawing is wide stands as several side by side (Part 15h-6).
    /// </summary>
    /// <remarks>
    /// The same parts and links lay out the same every time: no dictionary's order and no randomness decides anything, so a
    /// drawing of code stays where it was as the code changes elsewhere.
    /// </remarks>
    public static partial class LayeredLayout
    {
        /// <summary>The room between columns, in cells: wide enough for wires to turn and pass.</summary>
        public const double ColumnGap = 3;

        /// <summary>The room between parts in one column, in cells.</summary>
        public const double RowGap = 1;

        /// <summary>
        /// Where each of <paramref name="parts"/> stands. <paramref name="links"/> are what feeds what, from a driver to a
        /// reader; <paramref name="first"/> stand in the first column and <paramref name="last"/> in
        /// the last -- in the first few and the last few, where there are too many for one column to stand (Part 15h-6) --
        /// and a link into one of <paramref name="cuts"/> -- a register -- from its own loop does not count, so it ends the loop.
        /// <paramref name="ways"/> are the way the layout left each link's wire, from pin to pin, clear of every part and every
        /// other net's: null for one it left none, which finds its own (<see cref="WireGeometry.Avoiding"/>).
        /// </summary>
        public static Placement[] Arrange(Project project, IReadOnlyList<Part> parts, IReadOnlyList<LayoutLink> links,
            ISet<int> first, ISet<int> last, ISet<int> cuts, out Point[][] ways)
        {
            int n = parts.Count;
            var into = new List<int>[n];
            var outOf = new List<int>[n];
            for (int i = 0; i < n; i++)
            {
                into[i] = new List<int>();
                outOf[i] = new List<int>();
            }
            int[] loop = Loops(n, links, first);
            foreach ((int from, int to, int _, string _, string _) in links)
            {
                if (from == to || from < 0 || to < 0 || first.Contains(to) || (cuts.Contains(to) && loop[from] == loop[to]))
                    continue;
                if (!outOf[from].Contains(to))
                {
                    outOf[from].Add(to);
                    into[to].Add(from);
                }
            }
            BreakLoops(n, into, outOf);

            // Columns: the longest way in from anything with nothing before it, a loop at a time, what feeds it before it. In a loop,
            // a register stands a column past what gives it its next value, and what is fed from the loop stands past that.
            var column = new int[n];
            List<int> order = TopologicalOrder(n, into, outOf);
            var members = new List<int>[n];
            foreach (int v in order)
                (members[loop[v]] ??= new List<int>()).Add(v);
            var nextOf = new List<int>[n];
            foreach ((int from, int to, int _, string _, string _) in links)
                if (from >= 0 && to >= 0 && from != to && cuts.Contains(to) && !cuts.Contains(from) && loop[from] == loop[to])
                    (nextOf[to] ??= new List<int>()).Add(from);
            for (int l = n - 1; l >= 0; l--)
            {
                if (members[l] == null)
                    continue;
                foreach (int v in members[l])
                    foreach (int u in into[v])
                        column[v] = Math.Max(column[v], column[u] + 1);
                foreach (int v in members[l])
                    if (nextOf[v] != null)
                        foreach (int u in nextOf[v])
                            column[v] = Math.Max(column[v], column[u] + 1);
            }

            // The outputs stand last of all.
            int lastColumn = 0;
            for (int i = 0; i < n; i++)
                if (!last.Contains(i))
                    lastColumn = Math.Max(lastColumn, column[i]);
            for (int i = 0; i < n; i++)
            {
                if (first.Contains(i))
                    column[i] = 0;
                else if (last.Contains(i))
                    column[i] = lastColumn + 1;
                else if (column[i] == 0 && first.Count > 0)
                    column[i] = Math.Min(1, lastColumn);   // a constant or a box fed by nothing: beside the inputs, not among them
            }

            // A part fed by nothing -- a constant -- stands in the column just before its first reader, not by the inputs with a
            // wire across the whole drawing to it (Part 15h-4e, the samples of 2026-10-29).
            for (int i = 0; i < n; i++)
            {
                if (first.Contains(i) || last.Contains(i) || into[i].Count > 0 || outOf[i].Count == 0)
                    continue;
                int reader = int.MaxValue;
                foreach (int v in outOf[i])
                    reader = Math.Min(reader, column[v]);
                // Never in its reader's own column, which drew a wire looping up and back into it -- beside the inputs, if
                // that is the column before.
                if (reader != int.MaxValue && reader - 1 != column[i])
                    column[i] = Math.Max(0, reader - 1);
            }

            int columns = 0;
            for (int i = 0; i < n; i++)
                columns = Math.Max(columns, column[i] + 1);
            var inColumn = new List<int>[columns];
            for (int c = 0; c < columns; c++)
                inColumn[c] = new List<int>();
            for (int i = 0; i < n; i++)
                inColumn[column[i]].Add(i);

            // Every link between neighbouring columns, both ways, for ordering.
            var neighbours = new List<int>[n];
            for (int i = 0; i < n; i++)
                neighbours[i] = new List<int>();
            foreach ((int from, int to, int _, string _, string _) in links)
            {
                if (from < 0 || to < 0 || from == to)
                    continue;
                neighbours[from].Add(to);
                neighbours[to].Add(from);
            }

            // Within each column, ordered by the mean place of what each links to: down, then up, a few times.
            var place = new double[n];
            for (int c = 0; c < columns; c++)
                for (int k = 0; k < inColumn[c].Count; k++)
                    place[inColumn[c][k]] = k;
            var key = new double[n];
            for (int sweep = 0; sweep < 6; sweep++)
            {
                bool down = sweep % 2 == 0;
                for (int s = 0; s < columns; s++)
                {
                    int c = down ? s : columns - 1 - s;
                    int towards = down ? c - 1 : c + 1;
                    List<int> here = inColumn[c];
                    foreach (int v in here)
                    {
                        double sum = 0;
                        int count = 0;
                        foreach (int u in neighbours[v])
                            if (column[u] == towards)
                            {
                                sum += place[u];
                                count++;
                            }
                        key[v] = count > 0 ? sum / count : place[v];
                    }
                    here.Sort((a, b) =>
                    {
                        int byKey = key[a].CompareTo(key[b]);
                        return byKey != 0 ? byKey : place[a].CompareTo(place[b]);
                    });
                    for (int k = 0; k < here.Count; k++)
                        place[here[k]] = k;
                }
            }

            var outlines = new PartOutline[n];
            for (int i = 0; i < n; i++)
                outlines[i] = PartGeometry.Local(project, parts[i]);

            // A column far taller than the drawing would be wide stands as several side by side, in its order (Part 15h-6,
            // Ahmad's choice, 2026-11-01): a module of a hundred parts and no blocks -- a processor's controller -- drew as
            // one column no fit could read. Two parts of one column link only through a register or a loop's cut link, both
            // drawn round already; wrapped, such a link runs forward at most, so no link turns backwards.
            Wrap(ref columns, ref inColumn, column, outlines);

            // Each part as tall as it is, and each net that goes by a column a line of its own through it, all stood where the most
            // wires run straight.
            var stood = new Columns(columns, inColumn, column, outlines, links, first);
            double[] y = stood.Y;

            // Between the columns, a track up and down for each net that changes height there. Gap c is the one before column c.
            var gaps = new Tracks[columns + 1];
            for (int c = 0; c <= columns; c++)
                gaps[c] = new Tracks();
            foreach (Columns.Step step in stood.Steps)
            {
                (int gap, bool fromLeft, bool toLeft) = Side(step.From, step.To);
                gaps[gap].Comes(step.Net, y[step.From] + step.FromAt, fromLeft);
                gaps[gap].Comes(step.Net, y[step.To] + step.ToAt, toLeft);
            }

            foreach (LayoutLink link in stood.ByLane)
            {
                double lane = stood.Lanes[link.Net].Y;
                int leaves = column[link.From] + 1, comes = column[link.To];
                gaps[leaves].Comes(link.Net, y[link.From] + stood.Offset(link.From, link.FromPin, out bool _), true);
                gaps[comes].Comes(link.Net, y[link.To] + stood.Offset(link.To, link.ToPin, out bool _), false);
                // It goes on to the right or the left from where it is reached: to the side the other end is on.
                gaps[leaves].Comes(link.Net, lane, comes < leaves);
                gaps[comes].Comes(link.Net, lane, leaves < comes);
            }

            // The gap a step is in, and the side of it each end is on: a wire goes out of a part on the right and into one on the left.
            (int Gap, bool FromLeft, bool ToLeft) Side(int from, int to)
            {
                int start = stood.ColumnOf(from), end = stood.ColumnOf(to);
                int gap = from < n ? start + 1 : to < n ? end : Math.Max(start, end);
                return (gap, from < n || start < gap, to >= n && end < gap);
            }

            // Each column as wide as its widest part, with room between for the tracks.
            var x = new double[columns];
            double at = 0;
            for (int c = 0; c <= columns; c++)
            {
                Tracks gap = gaps[c];
                gap.Settle();
                gap.Pitch = gap.Count <= FewTracks ? 0.5 : 0.25;
                double wide = (gap.Count - 1) * gap.Pitch, room = Math.Max(ColumnGap, 2 * WireGeometry.Stub + wide);
                if (c == 0)
                    at = -room;
                gap.First = Snap(at + (room - wide) / 2);
                if (c == columns)
                    break;
                at += room;
                double left = 0, right = 0;
                foreach (int v in inColumn[c])
                {
                    left = Math.Min(left, outlines[v].Left);
                    right = Math.Max(right, outlines[v].Right);
                    foreach (PinSpot pin in outlines[v].Pins)   // a gate's stand out from its body
                    {
                        left = Math.Min(left, pin.At.X);
                        right = Math.Max(right, pin.At.X);
                    }
                }
                x[c] = Math.Ceiling((at - left) * 4 - 1e-6) / 4;
                at = Math.Ceiling((x[c] + right) * 4 - 1e-6) / 4;
            }

            var placements = new Placement[n];
            for (int i = 0; i < n; i++)
                placements[i] = new Placement(new Point(x[column[i]], y[i]));

            ways = new Point[links.Count][];
            var way = new List<Point>();
            for (int i = 0; i < links.Count; i++)
            {
                LayoutLink link = links[i];
                if (!Columns.Links(link) || link.FromPin == null || link.ToPin == null
                    || !outlines[link.From].TryPin(link.FromPin, out PinSpot from) || !outlines[link.To].TryPin(link.ToPin, out PinSpot to)
                    || from.Facing != Facing.Right || to.Facing == Facing.Right)
                    continue;
                way.Clear();
                way.Add(Add(placements[link.From].Position, from.At));
                List<int> through = stood.Through(link);
                if (through == null)
                {
                    double lane = stood.Lanes[link.Net].Y;
                    int leaves = column[link.From] + 1, comes = column[link.To];
                    gaps[leaves].Bends(link.Net, y[link.From] + from.At.Y, true, lane, comes < leaves, way);
                    gaps[comes].Bends(link.Net, lane, leaves < comes, y[link.To] + stood.Offset(link.To, link.ToPin, out bool _), false, way);
                }
                for (int k = 1; through != null && k < through.Count; k++)
                {
                    int u = through[k - 1], v = through[k];
                    (int gap, bool fromLeft, bool toLeft) = Side(u, v);
                    gaps[gap].Bends(link.Net, y[u] + (u < n ? from.At.Y : 0), fromLeft, y[v] + (v < n ? stood.Offset(v, link.ToPin, out bool _) : 0), toLeft, way);
                }
                if (to.Facing != Facing.Left)
                    way.Add(new Point(x[column[link.To]] + to.At.X, y[link.To] + stood.Offset(link.To, link.ToPin, out bool _)));
                way.Add(Add(placements[link.To].Position, to.At));
                ways[i] = WireGeometry.Tidy(way).ToArray();
            }
            return placements;

            static Point Add(Point a, Point b) => new Point(a.X + b.X, a.Y + b.Y);
        }

        /// <summary>The most tracks a gap has half a cell apart, as the pins of a part are; more are a quarter apart.</summary>
        private const int FewTracks = 8;

        /// <summary>
        /// The height, in cells, no column is wrapped below. A drawing about fifty cells tall reads at a fit already, and
        /// wrapping it gained a few per cent of size and lost its shape: an ALU's operators stood in one column, as the
        /// textbook draws them, came out in two (measured on the corpus, 2026-11-01).
        /// </summary>
        public const double LeastWrapHeight = 40;

        /// <summary>
        /// How much taller than the drawing's height a column must be before it is wrapped, so a drawing whose columns are
        /// all near it is laid out as it always was.
        /// </summary>
        public const double WrapMargin = 1.25;

        /// <summary>
        /// Every column more than <see cref="WrapMargin"/> times the drawing's height, where that height makes the drawing about
        /// twice as wide as tall -- the window's shape -- and is never under <see cref="LeastWrapHeight"/>, cut into pieces of
        /// about that height, standing side by side in the column's order. With none so tall, nothing moves.
        /// </summary>
        private static void Wrap(ref int columns, ref List<int>[] inColumn, int[] column, PartOutline[] outlines)
        {
            double area = 0, tallest = 0;
            var heights = new double[columns];
            for (int c = 0; c < columns; c++)
            {
                double width = 0;
                foreach (int v in inColumn[c])
                {
                    heights[c] += outlines[v].Top - outlines[v].Bottom + RowGap;
                    width = Math.Max(width, outlines[v].Right - outlines[v].Left);
                }
                area += heights[c] * (width + ColumnGap);
                tallest = Math.Max(tallest, heights[c]);
            }
            double height = Math.Max(LeastWrapHeight, Math.Sqrt(area / 2));
            if (tallest <= height * WrapMargin)
                return;

            var wrapped = new List<List<int>>();
            for (int c = 0; c < columns; c++)
            {
                if (heights[c] <= height * WrapMargin)
                {
                    wrapped.Add(inColumn[c]);
                    continue;
                }
                double each = heights[c] / Math.Ceiling(heights[c] / height);
                var piece = new List<int>();
                double stood = 0;
                foreach (int v in inColumn[c])
                {
                    double tall = outlines[v].Top - outlines[v].Bottom + RowGap;
                    if (piece.Count > 0 && stood + tall > each + 1e-9)
                    {
                        wrapped.Add(piece);
                        piece = new List<int>();
                        stood = 0;
                    }
                    piece.Add(v);
                    stood += tall;
                }
                wrapped.Add(piece);
            }

            columns = wrapped.Count;
            inColumn = wrapped.ToArray();
            for (int c = 0; c < columns; c++)
                foreach (int v in inColumn[c])
                    column[v] = c;
        }

        /// <summary>
        /// Which loop each part is in, by number: two parts have one number when each feeds the other, by way of any others, through
        /// registers too. What a loop feeds has a lower number than it. (Tarjan's strongly connected components, on a stack of its own.)
        /// </summary>
        private static int[] Loops(int n, IReadOnlyList<LayoutLink> links, ISet<int> first)
        {
            var outOf = new List<int>[n];
            foreach ((int from, int to, int _, string _, string _) in links)
                if (from >= 0 && to >= 0 && from != to && !first.Contains(to))
                    (outOf[from] ??= new List<int>()).Add(to);
            var loop = new int[n];
            var seen = new int[n];   // when each was come to, from 1
            var low = new int[n];
            var open = new Stack<int>();
            var way = new Stack<(int Node, int Next)>();
            int time = 0, loops = 0;
            for (int i = 0; i < n; i++)
                loop[i] = -1;
            for (int start = 0; start < n; start++)
            {
                if (seen[start] == 0)
                    Come(start);
                while (way.Count > 0)
                {
                    (int node, int next) = way.Pop();
                    if (outOf[node] != null && next < outOf[node].Count)
                    {
                        way.Push((node, next + 1));
                        int to = outOf[node][next];
                        if (seen[to] == 0)
                            Come(to);
                        else if (loop[to] < 0)
                            low[node] = Math.Min(low[node], seen[to]);
                        continue;
                    }
                    if (way.Count > 0)
                        low[way.Peek().Node] = Math.Min(low[way.Peek().Node], low[node]);
                    if (low[node] != seen[node])
                        continue;
                    int member;
                    do
                        loop[member = open.Pop()] = loops;
                    while (member != node);
                    loops++;
                }
            }
            return loop;

            void Come(int v)
            {
                seen[v] = low[v] = ++time;
                open.Push(v);
                way.Push((v, 0));
            }
        }

        /// <summary>Every loop broken where it closes: a link back to a part already on the way is taken out.</summary>
        private static void BreakLoops(int n, List<int>[] into, List<int>[] outOf)
        {
            var state = new byte[n];   // 0 not seen, 1 on the way, 2 done
            var stack = new Stack<(int Node, int Next)>();
            for (int start = 0; start < n; start++)
            {
                if (state[start] != 0)
                    continue;
                stack.Push((start, 0));
                state[start] = 1;
                while (stack.Count > 0)
                {
                    (int node, int next) = stack.Pop();
                    if (next < outOf[node].Count)
                    {
                        stack.Push((node, next + 1));
                        int to = outOf[node][next];
                        if (state[to] == 1)
                        {
                            outOf[node].RemoveAt(next);
                            into[to].Remove(node);
                            stack.Pop();
                            stack.Push((node, next));
                        }
                        else if (state[to] == 0)
                        {
                            state[to] = 1;
                            stack.Push((to, 0));
                        }
                    }
                    else
                    {
                        state[node] = 2;
                    }
                }
            }
        }

        private static List<int> TopologicalOrder(int n, List<int>[] into, List<int>[] outOf)
        {
            var waiting = new int[n];
            var ready = new Queue<int>();
            for (int i = 0; i < n; i++)
            {
                waiting[i] = into[i].Count;
                if (waiting[i] == 0)
                    ready.Enqueue(i);
            }
            var order = new List<int>(n);
            while (ready.Count > 0)
            {
                int v = ready.Dequeue();
                order.Add(v);
                foreach (int w in outOf[v])
                    if (--waiting[w] == 0)
                        ready.Enqueue(w);
            }
            return order;
        }

        private static double Snap(double value) => Math.Round(value * 4) / 4;
    }
}
