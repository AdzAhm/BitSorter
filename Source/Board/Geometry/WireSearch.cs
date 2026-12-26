using System;
using System.Collections.Generic;

namespace BitSorter.Board
{
    /// <summary>
    /// The way a wire goes when the automatic one is not clear (<see cref="WireGeometry.Avoiding"/>): a leg out of each pin and one
    /// piece between the two legs, across at a height or up and down at a column. Straight legs give the ordinary route of one
    /// turn across; legs that first turn out of their pin give a way round, along a row between the parts.
    /// </summary>
    /// <remarks>
    /// Where the piece between may stand is tried from the best on, and the first place that is clear is the answer, so a wire
    /// costs what is in its way and not how wide the drawing is: trying every quarter cell across the drawing for every wire, as
    /// this did until 2026-12-26, was the square of the drawing. <see cref="Most"/> bounds a wire with nothing clear.
    /// </remarks>
    internal sealed class WireSearch
    {
        /// <summary>How finely a wire is placed: a quarter of a cell.</summary>
        private const double Grid = 0.25;

        /// <summary>How far from its pin a leg may first turn, in quarter cells.</summary>
        private const int LegsOut = 48;

        /// <summary>How many places each way are tried for the piece between: from the middle, in from each end, and out past each.</summary>
        private const int Most = 64;

        /// <summary>What running along a wire of the wire's own net is worth, in cells: one trunk reads better than two side by side.</summary>
        private const double Shared = 3;

        private readonly WireObstacles _around;
        private readonly ICollection<int> _own;
        private readonly Point _a, _b;
        private readonly Facing? _fa, _fb;
        private readonly List<(double Cost, double At)> _places = new List<(double, double)>();
        private readonly List<Point> _raw = new List<Point>(6);

        private WireSearch(Point a, Facing? fa, Point b, Facing? fb, WireObstacles around, ICollection<int> own)
        {
            _a = a;
            _b = b;
            _fa = fa;
            _fb = fb;
            _around = around;
            _own = own;
        }

        /// <summary>The way from <paramref name="a"/> to <paramref name="b"/> clear of everything; null when none is found.</summary>
        /// <param name="alongEdges">Whether a way along a part's edge will do where there is no other.</param>
        public static List<Point> Find(Point a, Facing? fa, Point b, Facing? fb, WireObstacles around, ICollection<int> own, bool alongEdges)
        {
            var search = new WireSearch(a, fa, b, fb, around, own);
            var upright = new Ends(search, false);
            var across = new Ends(search, true);
            // The fewest corners first; then clear of the parts' own edges, which a wire along them reads as.
            bool uprightFirst = upright.Corners <= across.Corners;
            Ends first = uprightFirst ? upright : across, second = uprightFirst ? across : upright;
            for (int pass = 0; pass < (alongEdges ? 2 : 1); pass++)
                if ((search.Through(first, pass == 0) ?? search.Through(second, pass == 0)) is List<Point> way)
                    return way;
            return null;
        }

        /// <summary>
        /// A leg: the straight run that meets the piece between. It stands at <see cref="At"/>, along the piece's own way, and
        /// may meet it anywhere from <see cref="Low"/> to <see cref="High"/>.
        /// </summary>
        private readonly struct Leg
        {
            public Leg(double at, double low, double high)
            {
                At = at;
                Low = low;
                High = high;
            }

            public readonly double At, Low, High;
        }

        /// <summary>The two pins' legs to a piece running across, or up and down.</summary>
        private sealed class Ends
        {
            private readonly WireSearch _search;
            public readonly bool Across;
            public readonly int Corners;
            private List<Leg> _from, _to;

            public Ends(WireSearch search, bool across)
            {
                _search = search;
                Across = across;
                Corners = (Straight(search._fa) ? 1 : 2) + (Straight(search._fb) ? 1 : 2);
            }

            public List<Leg> From => _from ??= _search.Legs(_search._a, _search._fa, Across);
            public List<Leg> To => _to ??= _search.Legs(_search._b, _search._fb, Across);

            /// <summary>Whether a pin facing so runs straight to the piece: a tap leaves up or down.</summary>
            public bool Straight(Facing? facing) => Upright(facing) == Across;
        }

        private static bool Upright(Facing? facing) => facing == null || facing == Facing.Up || facing == Facing.Down;

        /// <summary>Everywhere a leg from <paramref name="pin"/> may stand, nearest first.</summary>
        private List<Leg> Legs(Point pin, Facing? facing, bool across)
        {
            var legs = new List<Leg>();
            Point step = facing == null ? default : PartGeometry.Step(facing.Value);
            const double far = 1e6;
            if (Upright(facing) == across)
            {
                // Straight out of the pin.
                double way = across ? step.Y : step.X, here = across ? pin.Y : pin.X;
                double high = way >= 0 ? _around.Reach(pin, !across, true, here + far, _own, _a, _b) : here - Grid;
                double low = way <= 0 ? _around.Reach(pin, !across, false, here - far, _own, _a, _b) : here + Grid;
                legs.Add(new Leg(across ? pin.X : pin.Y, low, high));
                return legs;
            }

            // Out, and then turned.
            for (int side = 1; side >= -1; side -= 2)
            {
                double way = across ? step.X : step.Y;
                if (facing != null && way != side)
                    continue;
                double here = across ? pin.X : pin.Y;
                double reach = Math.Abs(_around.Reach(pin, across, side > 0, here + side * LegsOut * Grid, _own, _a, _b) - here);
                for (double out_ = facing == null ? Grid : WireGeometry.Stub; out_ <= reach + 1e-6; out_ += Grid)
                {
                    Point turn = across ? new Point(here + side * out_, pin.Y) : new Point(pin.X, here + side * out_);
                    if (!_around.MayTurn(turn, _own, _a, _b))
                        continue;
                    double level = across ? turn.Y : turn.X;
                    legs.Add(new Leg(across ? turn.X : turn.Y,
                        _around.Reach(turn, !across, false, level - far, _own, _a, _b),
                        _around.Reach(turn, !across, true, level + far, _own, _a, _b)));
                }
            }
            return legs;
        }

        private List<Point> Through(Ends ends, bool offTheEdges)
        {
            List<Leg> from = ends.From, to = ends.To;
            if (from.Count == 0 || to.Count == 0)
                return null;
            bool across = ends.Across;
            double p = across ? _a.Y : _a.X, q = across ? _b.Y : _b.X;
            Places(p, q, from, to, across);

            foreach ((double _, double at) in _places)
            {
                int tried = 0;
                foreach (Leg leg in from)
                {
                    if (at < leg.Low - 1e-6 || at > leg.High + 1e-6)
                        continue;
                    Point c = across ? new Point(leg.At, at) : new Point(at, leg.At);
                    if (!_around.MayTurn(c, _own, _a, _b))
                        continue;
                    foreach (Leg other in to)
                    {
                        if (at < other.Low - 1e-6 || at > other.High + 1e-6)
                            continue;
                        Point d = across ? new Point(other.At, at) : new Point(at, other.At);
                        if (tried++ >= 6)
                            break;
                        if (!_around.MayTurn(d, _own, _a, _b) || (offTheEdges && _around.Crowds(c, d, _a, _b)))
                            continue;
                        if (Way(across, c, d) is List<Point> way)
                            return way;
                    }
                    if (tried >= 6)
                        break;
                }
            }
            return null;
        }

        /// <summary>The whole way with its piece between from <paramref name="c"/> to <paramref name="d"/>, if it is clear and leaves both pins as they face.</summary>
        private List<Point> Way(bool across, Point c, Point d)
        {
            _raw.Clear();
            _raw.Add(_a);
            if (Upright(_fa) != across)
                _raw.Add(across ? new Point(c.X, _a.Y) : new Point(_a.X, c.Y));
            _raw.Add(c);
            _raw.Add(d);
            if (Upright(_fb) != across)
                _raw.Add(across ? new Point(d.X, _b.Y) : new Point(_b.X, d.Y));
            _raw.Add(_b);
            List<Point> way = WireGeometry.Tidy(_raw);
            return WireGeometry.LeavesBoth(way, _fa, _fb) && _around.Clear(way, _own) ? way : null;
        }

        /// <summary>
        /// Where the piece between may stand, the best first: half-way between the pins and out from there, then past them, each
        /// place past them costing its way there and back. A place too near a pin to leave it by a stub is liked less.
        /// </summary>
        private void Places(double p, double q, List<Leg> from, List<Leg> to, bool across)
        {
            _places.Clear();
            double low = Lowest(from), high = Highest(from);
            low = Math.Max(low, Lowest(to));
            high = Math.Min(high, Highest(to));
            double least = Math.Min(p, q), most = Math.Max(p, q), middle = Snap((p + q) / 2);
            double c = from[0].At, d = to[0].At;
            for (int i = 0; i <= Most; i++)
            {
                Add(middle + i * Grid);
                if (i > 0)
                    Add(middle - i * Grid);
                double beyond = Math.Ceiling(most * 4) / 4 + i * Grid, before = Math.Floor(least * 4) / 4 - i * Grid;
                Add(beyond);
                Add(before);
                if (beyond - 2 * i * Grid > middle + Most * Grid)
                    Add(beyond - 2 * i * Grid);
                if (before + 2 * i * Grid < middle - Most * Grid)
                    Add(before + 2 * i * Grid);
            }
            _places.Sort();

            void Add(double at)
            {
                if (at < low - 1e-6 || at > high + 1e-6)
                    return;
                double cost = 2 * Math.Max(0, Math.Max(at - most, least - at)) + Math.Abs(at - middle) * 1e-3;
                if (Math.Abs(at - p) < WireGeometry.Stub - 1e-6 || Math.Abs(at - q) < WireGeometry.Stub - 1e-6)
                    cost += 1;
                if (_around.RunsAlongOwn(across, at, Math.Min(c, d), Math.Max(c, d), _own))
                    cost -= Shared;
                _places.Add((cost, at));
            }

            static double Lowest(List<Leg> legs)
            {
                double low = double.MaxValue;
                foreach (Leg leg in legs)
                    low = Math.Min(low, leg.Low);
                return low;
            }

            static double Highest(List<Leg> legs)
            {
                double high = double.MinValue;
                foreach (Leg leg in legs)
                    high = Math.Max(high, leg.High);
                return high;
            }
        }

        /// <summary>What a corner costs the way round, in cells, and what a run along a part's edge does.</summary>
        private const double Corner = 2, Edge = 4;

        /// <summary>
        /// A way round with as many turns as it takes: runs from corner to corner, the most promising first, until one comes to the
        /// other pin or <paramref name="budget"/> corners have been asked. Only for a wire <see cref="Find"/> has no way for.
        /// </summary>
        public static List<Point> Round(Point a, Facing? fa, Point b, Facing? fb, WireObstacles around, ICollection<int> own, ref int budget)
        {
            // From the reader's end: it is oftener the one hemmed in, and a pin with no way out is found so at once.
            List<Point> way = new WireSearch(b, fb, a, fa, around, own).Round(ref budget);
            way?.Reverse();
            return way;
        }

        /// <summary>A corner on the way: where, whether the run out of it goes across, what the way to it cost, and the corner before.</summary>
        private readonly struct Turn
        {
            public Turn(Point at, bool across, double cost, int before, bool edged = false)
            {
                Edged = edged;
                At = at;
                Across = across;
                Cost = cost;
                Before = before;
            }

            public readonly Point At;
            public readonly bool Across;
            public readonly double Cost;
            public readonly int Before;

            /// <summary>Whether the run to it is known to be along a part's edge, and has been paid for.</summary>
            public readonly bool Edged;
        }

        private List<Point> Round(ref int budget)
        {
            const int each = 100;      // corners one wire may ask
            const int window = 48;     // quarter cells along a run, each side of where it starts and of the pin it is going to
            var turns = new List<Turn>();
            var open = new Heap();
            var seen = new HashSet<(long, long, bool)>();
            Point step = _fa == null ? default : PartGeometry.Step(_fa.Value);
            Run(_a, !Upright(_fa), 0, -1, step.X + step.Y);
            for (int asked = 0; asked < each && budget > 0 && open.Count > 0;)
            {
                int i = open.Take();
                Turn turn = turns[i];
                if (!turn.Edged && _around.Crowds(turn.Before < 0 ? _a : turns[turn.Before].At, turn.At, _a, _b))
                {
                    turns.Add(new Turn(turn.At, turn.Across, turn.Cost + Edge, turn.Before, true));
                    Open(turns.Count - 1);
                    continue;
                }
                if (turn.At.Equals(_b))
                {
                    _raw.Clear();
                    for (int k = i; k >= 0; k = turns[k].Before)
                        _raw.Add(turns[k].At);
                    _raw.Add(_a);
                    _raw.Reverse();
                    List<Point> way = WireGeometry.Tidy(_raw);
                    if (WireGeometry.LeavesBoth(way, _fa, _fb) && _around.Clear(way, _own))
                        return way;
                    continue;
                }
                if (!seen.Add(((long)Math.Round(turn.At.X * 1000), (long)Math.Round(turn.At.Y * 1000), turn.Across)) || !_around.MayTurn(turn.At, _own, _a, _b))
                    continue;
                asked++;
                budget--;
                Run(turn.At, turn.Across, turn.Cost, i, 0);
            }
            return null;

            // Every corner a run from here may end at, and the other pin where the run comes to it.
            void Run(Point from, bool across, double cost, int before, double way)
            {
                double here = across ? from.X : from.Y, there = across ? _b.X : _b.Y, level = across ? from.Y : from.X;
                double span = window * Grid;
                double low = way > 0 ? here : _around.Reach(from, across, false, Math.Min(here, there) - span, _own, _a, _b);
                double high = way < 0 ? here : _around.Reach(from, across, true, Math.Max(here, there) + span, _own, _a, _b);
                bool sameLine = Math.Abs(level - (across ? _b.Y : _b.X)) < 1e-6;
                if (sameLine && there >= low - 1e-6 && there <= high + 1e-6)
                    Push(_b, cost + Math.Abs(there - here));
                double least = before < 0 ? WireGeometry.Stub : Grid;
                for (int i = 0; i <= window; i++)
                {
                    if (i * Grid >= least - 1e-6)
                    {
                        At(here + i * Grid);
                        At(here - i * Grid);
                    }
                    if (Math.Abs(there - here) > span)
                    {
                        At(there + i * Grid);
                        if (i > 0)
                            At(there - i * Grid);
                    }
                }
                if (Math.Abs(there - here) <= span)
                    At(there);

                void At(double at)
                {
                    if (at >= low - 1e-6 && at <= high + 1e-6 && Math.Abs(at - here) >= Grid - 1e-6)
                        Push(across ? new Point(at, level) : new Point(level, at), cost + Math.Abs(at - here) + Corner);
                }

                void Push(Point at, double spent)
                {
                    if (seen.Contains(((long)Math.Round(at.X * 1000), (long)Math.Round(at.Y * 1000), !across)))
                        return;
                    turns.Add(new Turn(at, !across, spent, before));
                    Open(turns.Count - 1);
                }
            }

            void Open(int i)
            {
                Turn turn = turns[i];
                double left = turn.At.Equals(_b) ? 0 : Math.Abs(turn.At.X - _b.X) + Math.Abs(turn.At.Y - _b.Y) + Corner * Corners(turn.At, turn.Across);
                open.Add(turn.Cost + left, left, i);
            }
        }

        /// <summary>The fewest corners still to come for a run out of <paramref name="at"/>, going across or not, to come into the other pin the way it faces.</summary>
        private int Corners(Point at, bool across)
        {
            bool upright = Upright(_fb);
            Point step = _fb == null ? default : PartGeometry.Step(_fb.Value);
            // Whether it is on the side the pin is come to from, and on the pin's own line already.
            double beyond = upright ? (at.Y - _b.Y) * step.Y : (at.X - _b.X) * step.X;
            bool inFront = _fb == null || beyond > 1e-6;
            if (across == upright)
                return inFront ? 1 : 3;
            bool onLine = Math.Abs(upright ? at.X - _b.X : at.Y - _b.Y) < 1e-6;
            return onLine ? inFront ? 0 : 4 : 2;
        }

        /// <summary>The corners still to ask, the least first; of equals the nearer the other pin, then the earlier made.</summary>
        private sealed class Heap
        {
            private readonly List<(double Cost, double Left, int Turn)> _heap = new List<(double, double, int)>();

            public int Count => _heap.Count;

            public void Add(double cost, double left, int turn)
            {
                _heap.Add((cost, left, turn));
                int at = _heap.Count - 1;
                while (at > 0 && Less(at, (at - 1) / 2))
                {
                    Swap(at, (at - 1) / 2);
                    at = (at - 1) / 2;
                }
            }

            public int Take()
            {
                int turn = _heap[0].Turn;
                _heap[0] = _heap[_heap.Count - 1];
                _heap.RemoveAt(_heap.Count - 1);
                for (int at = 0; ;)
                {
                    int least = at, under = 2 * at + 1;
                    if (under < _heap.Count && Less(under, least))
                        least = under;
                    if (under + 1 < _heap.Count && Less(under + 1, least))
                        least = under + 1;
                    if (least == at)
                        return turn;
                    Swap(at, least);
                    at = least;
                }
            }

            private void Swap(int i, int j) => (_heap[i], _heap[j]) = (_heap[j], _heap[i]);

            private bool Less(int i, int j)
            {
                (double Cost, double Left, int Turn) p = _heap[i], q = _heap[j];
                return p.Cost != q.Cost ? p.Cost < q.Cost : p.Left != q.Left ? p.Left < q.Left : p.Turn < q.Turn;
            }
        }

        private static double Snap(double value) => Math.Round(value * 4) / 4;
    }
}
