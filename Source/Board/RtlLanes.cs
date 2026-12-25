using System;
using System.Collections.Generic;

namespace BitSorter.Board
{
    public sealed partial class RtlDrawing
    {
        private sealed partial class Builder
        {
            /// <summary>
            /// <paramref name="module"/>, every part of it placed by hand, with a way round given to each wire whose own route
            /// (<see cref="WireGeometry.Avoiding"/>, which turns once) would run through a part, or along another net's: out of its pin, along a height
            /// that is clear, and back to the pin it feeds. A processor's stages in a row feed results back past one another,
            /// and those wires read as going into every stage they crossed. A drawing with no such wire is as it was.
            /// </summary>
            /// <remarks>
            /// The shortest first, so the longest run outermost; a net's later branches lie along its first where they can. A
            /// wire with no way clear keeps the route it had.
            /// </remarks>
            private Module WithLanes(Module module)
            {
                Dictionary<int, IReadOnlyList<Point>> routes = WireGeometry.Wires(_project, module);
                Dictionary<int, int> nets = WireGeometry.WireNets(module);
                var outlines = new Dictionary<int, PartOutline>();
                var bodies = new WireObstacles();
                double bottom = double.MaxValue, top = double.MinValue;
                foreach (Part part in module.Parts)
                {
                    PartOutline outline = PartGeometry.Placed(_project, part, module.Layout.PlacementOf(part.Id));
                    outlines[part.Id] = outline;
                    bodies.AddPart(outline);
                    bottom = Math.Min(bottom, outline.Bottom);
                    top = Math.Max(top, outline.Top);
                }

                var through = new List<Wire>();
                foreach (Wire wire in module.Wires)
                    if (!wire.From.IsTap && !wire.To.IsTap && !bodies.Clear(routes[wire.Id], null))
                        through.Add(wire);
                if (through.Count == 0)
                    return module;

                double Apart(Wire wire) => Math.Abs(routes[wire.Id][0].X - routes[wire.Id][routes[wire.Id].Count - 1].X);
                through.Sort((p, q) => Apart(p) != Apart(q) ? Apart(p).CompareTo(Apart(q)) : p.Id.CompareTo(q.Id));

                // Every wire's way is kept, not only the new ones': one left to find its own again could find another, onto these.
                var ways = new Dictionary<int, IReadOnlyList<Point>>(routes);
                var laneOf = new Dictionary<int, double>();
                WireObstacles around = Others(through);
                foreach (Wire wire in through)
                {
                    GoRound(wire, around);
                    around.AddWire(ways[wire.Id], nets[wire.Id]);
                }

                // Then any still on another, given a way clear of all the rest as they now are.
                var one = new Wire[1];
                foreach (Wire wire in module.Wires)
                {
                    if (wire.From.IsTap || wire.To.IsTap)
                        continue;
                    one[0] = wire;
                    around = Others(one);
                    if (!around.Clear(ways[wire.Id], new[] { nets[wire.Id] }))
                        GoRound(wire, around);
                }

                WireObstacles Others(ICollection<Wire> but)
                {
                    var others = new WireObstacles();
                    foreach (PartOutline outline in outlines.Values)
                        others.AddPart(outline);
                    foreach (Wire wire in module.Wires)
                        if (!but.Contains(wire))
                            others.AddWire(ways[wire.Id], nets[wire.Id]);
                    return others;
                }

                void GoRound(Wire wire, WireObstacles clearOf)
                {
                    if (!outlines[wire.From.Pin.Part].TryPin(wire.From.Pin.Pin, out PinSpot from) || from.Facing != Facing.Right
                        || !outlines[wire.To.Pin.Part].TryPin(wire.To.Pin.Pin, out PinSpot to) || to.Facing != Facing.Left && to.Facing != Facing.Down)
                        return;
                    int net = nets[wire.Id];
                    double? beside = laneOf.TryGetValue(net, out double lane) ? lane : (double?)null;
                    if (Lane(clearOf, from.At, to, net, bottom - LaneRoom, top + LaneRoom, beside, outlines.Values) is Point[] way)
                    {
                        ways[wire.Id] = way;
                        laneOf[net] = way[2].Y;
                    }
                }

                var kept = new Dictionary<int, Route>(module.Layout.Routes);
                foreach (Wire wire in module.Wires)
                {
                    IReadOnlyList<Point> way = ways[wire.Id];
                    if (wire.From.IsTap || wire.To.IsTap || way.Count < 3)
                        continue;
                    var bends = new Point[way.Count - 2];
                    for (int i = 0; i < bends.Length; i++)
                        bends[i] = way[i + 1];
                    kept[wire.Id] = new Route { Bends = bends };
                }
                return module with { Layout = module.Layout with { Routes = kept } };
            }

            /// <summary>How far above and below the parts a lane may run, and how far from a pin it may turn, in cells.</summary>
            private const double LaneRoom = 4;

            /// <summary>
            /// The shortest clear way from <paramref name="a"/>, a pin facing right, to <paramref name="to"/>, one facing left or down, by
            /// a column, a height and a column; <paramref name="beside"/> the height its net already runs at, liked best; one along
            /// the edge of one of <paramref name="parts"/>, which reads as the part's own line, liked least. Null for none.
            /// </summary>
            private static Point[] Lane(WireObstacles around, Point a, PinSpot to, int net, double bottom, double top, double? beside, ICollection<PartOutline> parts)
            {
                Point b = to.At;
                bool under = to.Facing == Facing.Down;
                var own = new[] { net };
                var outs = new List<(double X, double Low, double High)>();
                var ins = new List<(double X, double Low, double High)>();
                double right = around.Reach(a, true, true, a.X + LaneRoom, own, a, b);
                for (double x = a.X + WireGeometry.Stub; x <= right + 1e-6; x += 0.25)
                    outs.Add(Column(new Point(x, a.Y)));
                if (under)
                    ins.Add((b.X, around.Reach(b, false, false, bottom, own, a, b), b.Y - WireGeometry.Stub));
                else
                {
                    double left = around.Reach(b, true, false, b.X - LaneRoom, own, a, b);
                    for (double x = b.X - WireGeometry.Stub; x >= left - 1e-6; x -= 0.25)
                        ins.Add(Column(new Point(x, b.Y)));
                }

                (double, double, double) Column(Point from) =>
                    (from.X, around.Reach(from, false, false, bottom, own, a, b), around.Reach(from, false, true, top, own, a, b));

                bool AlongAnEdge(double y, double x, double x2)
                {
                    foreach (PartOutline part in parts)
                        if ((Math.Abs(part.Top - y) < 1e-6 || Math.Abs(part.Bottom - y) < 1e-6) && part.Left < Math.Max(x, x2) && part.Right > Math.Min(x, x2))
                            return true;
                    return false;
                }

                var tries = new List<(double Cost, double Out, double At, double In)>();
                foreach ((double x, double low, double high) in outs)
                    foreach ((double x2, double low2, double high2) in ins)
                        for (double y = Math.Ceiling(Math.Max(low, low2) * 4 - 1e-6) / 4; y <= Math.Min(high, high2) + 1e-6; y += 0.25)
                            if (Math.Abs(y - a.Y) > 1e-6 && Math.Abs(y - b.Y) > 1e-6)
                                tries.Add(((x - a.X) + Math.Abs(y - a.Y) + Math.Abs(x2 - x) + Math.Abs(y - b.Y) + (b.X - x2) - (y == beside ? 2 * LaneRoom : 0) + (AlongAnEdge(y, x, x2) ? LaneRoom : 0), x, y, x2));
                tries.Sort();
                foreach ((double _, double x, double y, double x2) in tries)
                {
                    Point[] way = under ? new[] { a, new Point(x, a.Y), new Point(x, y), new Point(x2, y), b }
                        : new[] { a, new Point(x, a.Y), new Point(x, y), new Point(x2, y), new Point(x2, b.Y), b };
                    if (around.Clear(way, own))
                        return way;
                }
                return null;
            }
        }
    }
}
