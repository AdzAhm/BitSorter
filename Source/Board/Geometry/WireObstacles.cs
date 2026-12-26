using System;
using System.Collections.Generic;

namespace BitSorter.Board
{
    /// <summary>
    /// What an automatic route keeps clear of (Part 10e): every other net's wires -- a route may not run along one, end
    /// against one on its line, cross one at its corner, nor turn on top of one -- and every part's body and pins. Each
    /// of those reads as two nets joined, or a wire through a part, where none is. Found in the Part 10 browser smoke
    /// test: a tap from a to an AND was routed a cell along b's wire, and a and b read as one net.
    /// </summary>
    /// <remarks>
    /// Pieces are kept by the line they run along -- a piece across by its height, one up or down by its column -- so a
    /// route asks only the pieces on its own lines (<see cref="Row{T}"/>), and a board of hundreds of wires asks a handful each time.
    ///
    /// **Corners and pins are kept so too, and bodies by the strips of the board they stand in**, in order along each
    /// (<see cref="Strip"/>), so a piece asks only what lies on its own line and between its ends. Each is a hit only where it
    /// touches the piece's own extent, so the answer is the one asking all of them gives; asking all of them for every piece of
    /// every route tried made routing a 1,000-part drawing take a second, on every edit (Part 15g). They were kept by squares two
    /// cells a side then, and a piece as long as a drawing of 4,000 gates is tall walked some two thousand of them, nearly all
    /// empty: two thirds of the minute one took to open (2026-12-25).
    /// </remarks>
    public sealed class WireObstacles
    {
        /// <summary>How near two pieces on one line may come end to end and still read as two: a quarter of a cell.</summary>
        public const double Apart = 0.25;

        private const double Near = 1e-6;

        /// <summary>
        /// How many corners the wires still to be routed may ask between them for a way round of many turns
        /// (<see cref="WireSearch.Round"/>): counted, never timed, so a drawing is drawn the same on every computer.
        /// </summary>
        internal int Budget = 6000;

        private readonly Dictionary<long, Row<(double Lo, double Hi, int Net)>> _across = new Dictionary<long, Row<(double, double, int)>>();
        private readonly Dictionary<long, Row<(double Lo, double Hi, int Net)>> _upright = new Dictionary<long, Row<(double, double, int)>>();
        private readonly Dictionary<long, Row<(Point At, int Net)>> _cornersAcross = new Dictionary<long, Row<(Point, int)>>(), _cornersUpright = new Dictionary<long, Row<(Point, int)>>();
        private readonly Dictionary<long, Row<Point>> _pinsAcross = new Dictionary<long, Row<Point>>(), _pinsUpright = new Dictionary<long, Row<Point>>();
        private readonly Dictionary<long, Row<(double Lo, double Hi, Point Pin)>> _leadsAcross = new Dictionary<long, Row<(double, double, Point)>>(), _leadsUpright = new Dictionary<long, Row<(double, double, Point)>>();
        private readonly Dictionary<long, Row<(double Lo, double Hi, Point Pin)>> _frontsAcross = new Dictionary<long, Row<(double, double, Point)>>(), _frontsUpright = new Dictionary<long, Row<(double, double, Point)>>();
        private readonly Dictionary<long, Row<(double Lo, double Hi)>> _edgesAcross = new Dictionary<long, Row<(double, double)>>(), _edgesUpright = new Dictionary<long, Row<(double, double)>>();
        private readonly Dictionary<int, Strip> _bodiesAcross = new Dictionary<int, Strip>(), _bodiesUpright = new Dictionary<int, Strip>();

        /// <summary>How many cells across the strips are that bodies are kept by.</summary>
        private const double Across = 2;

        /// <summary>What of the board is kept: all of it, or, for a few wires to route, what is near enough to be in their way.</summary>
        private double _left = double.MinValue, _right = double.MaxValue, _bottom = double.MinValue, _top = double.MaxValue;

        /// <summary>Keeps only what is in the box from <paramref name="low"/> to <paramref name="high"/>, of all added after.</summary>
        internal void KeepWithin(Point low, Point high) => (_left, _bottom, _right, _top) = (low.X, low.Y, high.X, high.Y);

        private bool Kept(Point p) => p.X >= _left && p.X <= _right && p.Y >= _bottom && p.Y <= _top;

        /// <summary>A wire of net <paramref name="net"/>, drawn through <paramref name="points"/>.</summary>
        public void AddWire(IReadOnlyList<Point> points, int net)
        {
            if (points == null)
                return;
            for (int i = 1; i < points.Count; i++)
            {
                Point a = points[i - 1], b = points[i];
                if (Math.Max(a.X, b.X) < _left || Math.Min(a.X, b.X) > _right || Math.Max(a.Y, b.Y) < _bottom || Math.Min(a.Y, b.Y) > _top)
                    continue;
                if (Math.Abs(a.Y - b.Y) < Near && Math.Abs(a.X - b.X) >= Near)
                    Lay(_across, a.Y, Math.Max(_left, Math.Min(a.X, b.X)), Math.Min(_right, Math.Max(a.X, b.X)), net);
                else if (Math.Abs(a.X - b.X) < Near && Math.Abs(a.Y - b.Y) >= Near)
                    Lay(_upright, a.X, Math.Max(_bottom, Math.Min(a.Y, b.Y)), Math.Min(_top, Math.Max(a.Y, b.Y)), net);
            }

            for (int i = 1; i < points.Count - 1; i++)
            {
                if (!Kept(points[i]))
                    continue;
                Of(_cornersAcross, Key(points[i].Y)).Add(points[i].X, points[i].X, (points[i], net));
                Of(_cornersUpright, Key(points[i].X)).Add(points[i].Y, points[i].Y, (points[i], net));
            }
        }

        /// <summary>A part, by its outline: its body, which no route crosses, and its pins, which no route runs over but its own.</summary>
        public void AddPart(PartOutline outline)
        {
            if (outline == null || outline.Right < _left || outline.Left > _right || outline.Top < _bottom || outline.Bottom > _top)
                return;
            for (int y = StripOf(outline.Bottom - Near); y <= StripOf(outline.Top + Near); y++)
                Of(_bodiesAcross, y).Add(outline.Left, outline.Right, outline);
            for (int x = StripOf(outline.Left - Near); x <= StripOf(outline.Right + Near); x++)
                Of(_bodiesUpright, x).Add(outline.Bottom, outline.Top, outline);
            foreach (PinSpot pin in outline.Pins)
            {
                Of(_pinsAcross, Key(pin.At.Y)).Add(pin.At.X, pin.At.X, pin.At);
                Of(_pinsUpright, Key(pin.At.X)).Add(pin.At.Y, pin.At.Y, pin.At);
                Point step = PartGeometry.Step(pin.Facing);
                if (step.X != 0)
                {
                    Lead(_leadsAcross, pin.At.Y, pin.At.X, pin.At.X + step.X * WireGeometry.Stub, pin.At);
                    Lead(_frontsAcross, pin.At.Y, pin.At.X, pin.At.X + step.X * Front, pin.At);
                }
                else
                {
                    Lead(_leadsUpright, pin.At.X, pin.At.Y, pin.At.Y + step.Y * WireGeometry.Stub, pin.At);
                    Lead(_frontsUpright, pin.At.X, pin.At.Y, pin.At.Y + step.Y * Front, pin.At);
                }
            }
            foreach (double y in new[] { outline.Bottom, outline.Top })
                Of(_edgesAcross, Key(y)).Add(outline.Left, outline.Right, (outline.Left, outline.Right));
            foreach (double x in new[] { outline.Left, outline.Right })
                Of(_edgesUpright, Key(x)).Add(outline.Bottom, outline.Top, (outline.Bottom, outline.Top));
        }

        private static void Lead(Dictionary<long, Row<(double Lo, double Hi, Point Pin)>> lines, double at, double from, double to, Point pin) =>
            Of(lines, Key(at)).Add(Math.Min(from, to), Math.Max(from, to), (Math.Min(from, to), Math.Max(from, to), pin));

        /// <summary>How far in front of a pin a wire of another's is better not laid along: the room the pin's own wire has to turn in.</summary>
        private const double Front = 2;

        /// <summary>
        /// Whether the piece from <paramref name="a"/> to <paramref name="b"/> is one to do without where there is another: along
        /// a part's edge, which reads as the part's own line, or along the line in front of a pin that is not
        /// <paramref name="start"/> or <paramref name="end"/>, which leaves that pin's wire nowhere to go.
        /// </summary>
        public bool Crowds(Point a, Point b, Point start, Point end)
        {
            bool across = Math.Abs(a.Y - b.Y) < Near;
            double lo = across ? Math.Min(a.X, b.X) : Math.Min(a.Y, b.Y), hi = across ? Math.Max(a.X, b.X) : Math.Max(a.Y, b.Y);
            if ((across ? _frontsAcross : _frontsUpright).TryGetValue(Key(across ? a.Y : a.X), out var fronts))
                for (int i = fronts.From(lo), last = fronts.To(hi); i <= last; i++)
                    if (fronts.At(i) is List<(double Lo, double Hi, Point Pin)> there)
                        foreach ((double Lo, double Hi, Point Pin) front in there)
                            if (lo < front.Hi - Near && hi > front.Lo + Near && !Same(front.Pin, start) && !Same(front.Pin, end))
                                return true;
            if (!(across ? _edgesAcross : _edgesUpright).TryGetValue(Key(across ? a.Y : a.X), out var edges))
                return false;
            for (int i = edges.From(lo), last = edges.To(hi); i <= last; i++)
                if (edges.At(i) is List<(double Lo, double Hi)> there)
                    foreach ((double Lo, double Hi) edge in there)
                        if (lo < edge.Hi - Near && hi > edge.Lo + Near)
                            return true;
            return false;
        }

        /// <summary>Whether a piece of <paramref name="route"/> runs along, or ends against on its line, a wire of a net not in <paramref name="own"/>.</summary>
        public bool RunsAlongAnother(IReadOnlyList<Point> route, ICollection<int> own)
        {
            for (int i = 1; i < route.Count; i++)
            {
                Point a = route[i - 1], b = route[i];
                bool across = Math.Abs(a.Y - b.Y) < Near;
                if (across && Math.Abs(a.X - b.X) < Near)
                    continue;
                if (across ? RunsAlongAnother(true, a.Y, Math.Min(a.X, b.X), Math.Max(a.X, b.X), own)
                        : RunsAlongAnother(false, a.X, Math.Min(a.Y, b.Y), Math.Max(a.Y, b.Y), own))
                    return true;
            }

            return false;
        }

        /// <summary>The same of one piece: at a height where it runs <paramref name="across"/>, else a column, from <paramref name="lo"/> to <paramref name="hi"/>.</summary>
        public bool RunsAlongAnother(bool across, double at, double lo, double hi, ICollection<int> own)
        {
            if (!(across ? _across : _upright).TryGetValue(Key(at), out var pieces))
                return false;
            for (int i = pieces.From(lo - Apart), last = pieces.To(hi + Apart); i <= last; i++)
                if (pieces.At(i) is List<(double Lo, double Hi, int Net)> there)
                    foreach ((double Lo, double Hi, int Net) piece in there)
                        if (lo < piece.Hi + Apart - Near && hi > piece.Lo - Apart + Near && !Owns(own, piece.Net))
                            return true;
            return false;
        }

        /// <summary>
        /// Whether <paramref name="route"/> keeps clear of everything: along no other net's wire, through no other net's
        /// corner, turning on no other net's wire, over no pin but its own two ends, and through no part's body.
        /// </summary>
        public bool Clear(IReadOnlyList<Point> route, ICollection<int> own)
        {
            if (route.Count < 2 || RunsAlongAnother(route, own))
                return false;

            Point start = route[0], end = route[route.Count - 1];
            for (int i = 1; i < route.Count; i++)
                if (!Clear(route[i - 1], route[i], own, start, end))
                    return false;

            for (int i = 1; i < route.Count - 1; i++)
                if (!MayTurn(route[i], own, start, end))
                    return false;
            return true;
        }

        /// <summary>Whether the piece from <paramref name="a"/> to <paramref name="b"/> goes through no corner of another net's, no pin but the route's own two, and no body.</summary>
        private bool Clear(Point a, Point b, ICollection<int> own, Point start, Point end)
        {
            double left = Math.Min(a.X, b.X) - Near, right = Math.Max(a.X, b.X) + Near;
            double bottom = Math.Min(a.Y, b.Y) - Near, top = Math.Max(a.Y, b.Y) + Near;
            // The lines a hair either side of the piece's own: two at most, and nothing on another can touch it.
            bool across = top - bottom <= right - left;
            double beside = across ? bottom : left, beyond = across ? top : right, lo = across ? left : bottom, hi = across ? right : top;
            var cornersOn = across ? _cornersAcross : _cornersUpright;
            var pinsOn = across ? _pinsAcross : _pinsUpright;
            var leadsOn = across ? _leadsAcross : _leadsUpright;
            for (long line = Key(beside); line <= Key(beyond); line++)
            {
                if (cornersOn.TryGetValue(line, out var corners))
                    for (int i = corners.From(lo), last = corners.To(hi); i <= last; i++)
                        if (corners.At(i) is List<(Point At, int Net)> there)
                            foreach ((Point At, int Net) corner in there)
                                if (OnPiece(corner.At, a, b) && !Owns(own, corner.Net))
                                    return false;
                if (pinsOn.TryGetValue(line, out var pins))
                    for (int i = pins.From(lo), last = pins.To(hi); i <= last; i++)
                        if (pins.At(i) is List<Point> there)
                            foreach (Point pin in there)
                                if (OnPiece(pin, a, b) && !Same(pin, start) && !Same(pin, end))
                                    return false;
                if (leadsOn.TryGetValue(line, out var fronts))
                    for (int i = fronts.From(lo), last = fronts.To(hi); i <= last; i++)
                        if (fronts.At(i) is List<(double Lo, double Hi, Point Pin)> there)
                            foreach ((double Lo, double Hi, Point Pin) lead in there)
                                if (lo + Near < lead.Hi && hi - Near > lead.Lo && !Same(lead.Pin, start) && !Same(lead.Pin, end))
                                    return false;
            }

            Dictionary<int, Strip> bodiesIn = across ? _bodiesAcross : _bodiesUpright;
            for (int strip = StripOf(beside); strip <= StripOf(beyond); strip++)
                if (bodiesIn.TryGetValue(strip, out Strip bodies) && bodies.Through(a, b, lo, hi))
                    return false;
            return true;
        }

        /// <summary>
        /// How far a piece that starts at <paramref name="from"/> may run before <see cref="Clear"/> refuses every route it is a
        /// piece of: along its height to the right or the left, or up or down its column, as <paramref name="across"/> and
        /// <paramref name="up"/> say. A height or column no further than <paramref name="limit"/>; one short of
        /// <paramref name="from"/> when something stands on it already. <paramref name="start"/> and <paramref name="end"/> are
        /// the route's own two pins.
        /// </summary>
        /// <remarks>
        /// Every test <see cref="Clear"/> makes of a piece -- along a wire, through a corner or a pin, through a body -- that
        /// refuses it refuses a longer one from the same point the same way. So one walk along the line, up to the first thing
        /// on it, answers for every column a route might turn at, where each was tried in turn: a wire across a drawing a
        /// thousand cells wide tried eight thousand, nearly all of them past the first part in its way. The tests are
        /// <see cref="Clear"/>'s own, tolerances and all, and must stay so.
        /// </remarks>
        public double Reach(Point from, bool across, bool up, double limit, ICollection<int> own, Point start, Point end)
        {
            double at = across ? from.Y : from.X, here = across ? from.X : from.Y;
            double way = up ? 1 : -1;
            // Everything is measured the way the piece runs, so that the nearest is the least: "here" and "stop" are signed so.
            double stop = way * limit;
            here *= way;

            if ((across ? _across : _upright).TryGetValue(Key(at), out var pieces))
                for (int i = up ? pieces.From(here - Apart) : pieces.To(-here + Apart);
                    up ? i <= pieces.To(stop + Apart) : i >= pieces.From(-stop - Apart); i += (int)way)
                    if (pieces.At(i) is List<(double Lo, double Hi, int Net)> there)
                        foreach ((double Lo, double Hi, int Net) piece in there)
                        {
                            double near = up ? piece.Lo : -piece.Hi, far = up ? piece.Hi : -piece.Lo;
                            if (near - Apart + Near < stop && here < far + Apart - Near && !Owns(own, piece.Net))
                                stop = near - Apart + Near;
                        }

            var cornersOn = across ? _cornersAcross : _cornersUpright;
            var pinsOn = across ? _pinsAcross : _pinsUpright;
            var leadsOn = across ? _leadsAcross : _leadsUpright;
            for (long line = Key(at - Near); line <= Key(at + Near); line++)
            {
                if (cornersOn.TryGetValue(line, out var corners))
                    for (int i = up ? corners.From(here - Near) : corners.To(-here + Near);
                        up ? i <= corners.To(stop + Near) : i >= corners.From(-stop - Near); i += (int)way)
                        if (corners.At(i) is List<(Point At, int Net)> there)
                            foreach ((Point At, int Net) corner in there)
                                if (InTheWay(corner.At) && !Owns(own, corner.Net))
                                    stop = way * (across ? corner.At.X : corner.At.Y) - Near;
                if (pinsOn.TryGetValue(line, out var pins))
                    for (int i = up ? pins.From(here - Near) : pins.To(-here + Near);
                        up ? i <= pins.To(stop + Near) : i >= pins.From(-stop - Near); i += (int)way)
                        if (pins.At(i) is List<Point> there)
                            foreach (Point pin in there)
                                if (InTheWay(pin) && !Same(pin, start) && !Same(pin, end))
                                    stop = way * (across ? pin.X : pin.Y) - Near;
                if (leadsOn.TryGetValue(line, out var leads))
                    for (int i = up ? leads.From(here) : leads.To(-here); up ? i <= leads.To(stop) : i >= leads.From(-stop); i += (int)way)
                        if (leads.At(i) is List<(double Lo, double Hi, Point Pin)> there)
                            foreach ((double Lo, double Hi, Point Pin) lead in there)
                            {
                                double near = up ? lead.Lo : -lead.Hi, far = up ? lead.Hi : -lead.Lo;
                                if (near < stop && here < far && !Same(lead.Pin, start) && !Same(lead.Pin, end))
                                    stop = near;
                            }
            }

            var bodiesIn = across ? _bodiesAcross : _bodiesUpright;
            for (int strip = StripOf(at - Near); strip <= StripOf(at + Near); strip++)
                if (bodiesIn.TryGetValue(strip, out Strip bodies))
                    stop = bodies.Reach(across, at, up, here, stop);
            return way * stop;

            bool InTheWay(Point p)
            {
                double beside = across ? p.Y : p.X, along = way * (across ? p.X : p.Y);
                return beside > at - Near && beside < at + Near && along > here - Near && along - Near < stop;
            }
        }

        /// <summary>
        /// Whether a route between the pins at <paramref name="start"/> and <paramref name="end"/> may turn at <paramref name="p"/>:
        /// on no other net's wire, and not in front of another pin, where the wire that pin is given would have to run into it.
        /// </summary>
        public bool MayTurn(Point p, ICollection<int> own, Point start, Point end) => !OnAnotherWire(p, own) && !InFrontOfAPin(p, start, end);

        private bool InFrontOfAPin(Point p, Point start, Point end) =>
            (_leadsAcross.TryGetValue(Key(p.Y), out var across) && InFront(across, p.X, start, end)) || (_leadsUpright.TryGetValue(Key(p.X), out var upright) && InFront(upright, p.Y, start, end));

        /// <summary>Whether a piece runs along a wire of one of the nets in <paramref name="own"/>.</summary>
        public bool RunsAlongOwn(bool across, double at, double lo, double hi, ICollection<int> own)
        {
            if (own == null || !(across ? _across : _upright).TryGetValue(Key(at), out var pieces))
                return false;
            for (int i = pieces.From(lo), last = pieces.To(hi); i <= last; i++)
                if (pieces.At(i) is List<(double Lo, double Hi, int Net)> there)
                    foreach ((double Lo, double Hi, int Net) piece in there)
                        if (lo < piece.Hi && hi > piece.Lo && own.Contains(piece.Net))
                            return true;
            return false;
        }

        /// <summary>Whether <paramref name="p"/> lies on a wire of a net not in <paramref name="own"/>.</summary>
        private bool OnAnotherWire(Point p, ICollection<int> own)
        {
            if (_across.TryGetValue(Key(p.Y), out var across) && OnOne(across, p.X, own))
                return true;
            if (_upright.TryGetValue(Key(p.X), out var upright) && OnOne(upright, p.Y, own))
                return true;
            return false;
        }

        private static bool InFront(Row<(double Lo, double Hi, Point Pin)> leads, double along, Point start, Point end)
        {
            for (int i = leads.From(along - Near), last = leads.To(along + Near); i <= last; i++)
                if (leads.At(i) is List<(double Lo, double Hi, Point Pin)> there)
                    foreach ((double Lo, double Hi, Point Pin) lead in there)
                        if (along > lead.Lo - Near && along < lead.Hi + Near && !Same(lead.Pin, start) && !Same(lead.Pin, end))
                            return true;
            return false;
        }

        private static bool OnOne(Row<(double Lo, double Hi, int Net)> pieces, double along, ICollection<int> own)
        {
            for (int i = pieces.From(along - Near), last = pieces.To(along + Near); i <= last; i++)
                if (pieces.At(i) is List<(double Lo, double Hi, int Net)> there)
                    foreach ((double Lo, double Hi, int Net) piece in there)
                        if (along > piece.Lo - Near && along < piece.Hi + Near && !Owns(own, piece.Net))
                            return true;
            return false;
        }

        private static bool Owns(ICollection<int> own, int net) => own != null && own.Contains(net);

        /// <summary>Whether <paramref name="p"/> lies on the piece from <paramref name="a"/> to <paramref name="b"/>, its ends included.</summary>
        private static bool OnPiece(Point p, Point a, Point b) =>
            p.X > Math.Min(a.X, b.X) - Near && p.X < Math.Max(a.X, b.X) + Near &&
            p.Y > Math.Min(a.Y, b.Y) - Near && p.Y < Math.Max(a.Y, b.Y) + Near;

        /// <summary>Whether the piece from <paramref name="a"/> to <paramref name="b"/> runs inside a part's body, not only along its edge.</summary>
        private static bool Through(PartOutline body, Point a, Point b)
        {
            double left = Math.Min(a.X, b.X), right = Math.Max(a.X, b.X), bottom = Math.Min(a.Y, b.Y), top = Math.Max(a.Y, b.Y);
            return left < body.Right - Near && right > body.Left + Near && bottom < body.Top - Near && top > body.Bottom + Near;
        }

        private static bool Same(Point a, Point b) => Math.Abs(a.X - b.X) < Near && Math.Abs(a.Y - b.Y) < Near;

        private static void Lay(Dictionary<long, Row<(double Lo, double Hi, int Net)>> lines, double at, double lo, double hi, int net) =>
            Of(lines, Key(at)).Add(lo, hi, (lo, hi, net));

        /// <summary>A line's key: its height or column to a thousandth of a cell, finer than any grid a wire runs on.</summary>
        private static long Key(double at) => (long)Math.Round(at * 1000);

        private static int StripOf(double at) => (int)Math.Floor(at / Across);

        private static Row<T> Of<T>(Dictionary<long, Row<T>> rows, long line)
        {
            if (!rows.TryGetValue(line, out Row<T> there))
                rows[line] = there = new Row<T>();
            return there;
        }

        private static Strip Of(Dictionary<int, Strip> strips, int strip)
        {
            if (!strips.TryGetValue(strip, out Strip there))
                strips[strip] = there = new Strip();
            return there;
        }

        /// <summary>
        /// What lies on one height or column, kept by the stretch of it, <see cref="Stretch"/> cells long: a thing in every
        /// stretch it reaches into, so a piece asks only the stretches it runs through. In a drawing of a wide bus thousands of
        /// wires turn at one column.
        /// </summary>
        private sealed class Row<T>
        {
            private const double Stretch = 32;

            private readonly Dictionary<int, List<T>> _stretches = new Dictionary<int, List<T>>();
            private int _first = int.MaxValue, _last = int.MinValue;

            public void Add(double lo, double hi, T thing)
            {
                int first = Of(lo), last = Of(hi);
                for (int i = first; i <= last; i++)
                {
                    if (!_stretches.TryGetValue(i, out List<T> there))
                        _stretches[i] = there = new List<T>();
                    there.Add(thing);
                }
                _first = Math.Min(_first, first);
                _last = Math.Max(_last, last);
            }

            /// <summary>The first stretch with anything in it that <paramref name="along"/>, or anything after it, can be in.</summary>
            public int From(double along) => Math.Max(_first, Of(along));

            /// <summary>The last, that it or anything before it can be in.</summary>
            public int To(double along) => Math.Min(_last, Of(along));

            /// <summary>What is in a stretch; null for nothing.</summary>
            public List<T> At(int stretch) => _stretches.TryGetValue(stretch, out List<T> there) ? there : null;

            private static int Of(double along) => (int)Math.Floor(along / Stretch);
        }

        /// <summary>
        /// The bodies in one strip of the board <see cref="Across"/> cells across, in order of where each begins along it, and
        /// how far any up to each one reaches: put in order when first asked, since every part is added before a route is tried.
        /// </summary>
        private sealed class Strip
        {
            private readonly List<(double From, double To, PartOutline Body)> _bodies = new List<(double, double, PartOutline)>();
            private readonly List<double> _reach = new List<double>();

            public void Add(double from, double to, PartOutline body)
            {
                _bodies.Add((from, to, body));
                _reach.Clear();
            }

            /// <summary>Whether the piece from <paramref name="a"/> to <paramref name="b"/>, from <paramref name="lo"/> to <paramref name="hi"/> along the strip, goes through one.</summary>
            public bool Through(Point a, Point b, double lo, double hi)
            {
                Sort();
                // Back from the last that begins before the piece ends, until none before reaches it.
                for (int i = Before(hi) - 1; i >= 0 && _reach[i] > lo; i--)
                    if (WireObstacles.Through(_bodies[i].Body, a, b))
                        return true;
                return false;
            }

            /// <summary>
            /// <paramref name="stop"/>, or where the first body in the way of a piece at <paramref name="at"/> stops it sooner:
            /// <paramref name="here"/> and it signed the way the piece runs, as <see cref="WireObstacles.Reach"/> has them.
            /// </summary>
            public double Reach(bool across, double at, bool up, double here, double stop)
            {
                Sort();
                if (up)
                {
                    for (int i = PastReach(here); i < _bodies.Count && _bodies[i].From + Near < stop; i++)
                        if (InTheWay(_bodies[i].Body) && here < _bodies[i].To - Near)
                            stop = _bodies[i].From + Near;
                }
                else
                {
                    for (int i = Before(-here) - 1; i >= 0 && -_reach[i] + Near < stop; i--)
                        if (InTheWay(_bodies[i].Body) && here < -_bodies[i].From - Near && -_bodies[i].To + Near < stop)
                            stop = -_bodies[i].To + Near;
                }
                return stop;

                bool InTheWay(PartOutline body) =>
                    at < (across ? body.Top : body.Right) - Near && at > (across ? body.Bottom : body.Left) + Near;
            }

            private void Sort()
            {
                if (_reach.Count > 0)
                    return;
                _bodies.Sort((p, q) => p.From.CompareTo(q.From));
                double furthest = double.NegativeInfinity;
                foreach ((double From, double To, PartOutline Body) body in _bodies)
                    _reach.Add(furthest = Math.Max(furthest, body.To));
            }

            /// <summary>How many begin before <paramref name="along"/>.</summary>
            private int Before(double along)
            {
                int low = 0, high = _bodies.Count;
                while (low < high)
                {
                    int middle = (low + high) / 2;
                    if (_bodies[middle].From < along)
                        low = middle + 1;
                    else
                        high = middle;
                }
                return low;
            }

            /// <summary>The first that reaches past <paramref name="along"/>, or has one before it that does.</summary>
            private int PastReach(double along)
            {
                int low = 0, high = _reach.Count;
                while (low < high)
                {
                    int middle = (low + high) / 2;
                    if (_reach[middle] <= along)
                        low = middle + 1;
                    else
                        high = middle;
                }
                return low;
            }
        }
    }
}
