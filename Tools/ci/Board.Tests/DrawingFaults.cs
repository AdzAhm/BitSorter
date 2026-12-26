using System;
using System.Collections.Generic;
using System.Linq;

namespace BitSorter.Board.Tests
{
    /// <summary>
    /// What in a drawing would be misread: a wire through a part or over a pin of another net, along another net's wire, or
    /// turning on one. Asked of every pair, with none of the router's own indexes, so it cannot be wrong the way they are.
    /// </summary>
    internal static class DrawingFaults
    {
        private const double Near = 1e-6;

        public static List<string> Of(Project project, Module module)
        {
            Dictionary<int, IReadOnlyList<Point>> routes = WireGeometry.Wires(project, module);
            Dictionary<int, int> nets = WireGeometry.WireNets(module);
            var netAt = new Dictionary<(int, string), int>();
            foreach (Wire wire in module.Wires)
                foreach (Endpoint end in new[] { wire.From, wire.To })
                    if (!end.IsTap)
                        netAt[(end.Pin.Part, end.Pin.Pin)] = nets[wire.Id];
            var bodies = module.Parts.Select(p => (p.Id, Outline: PartGeometry.Placed(project, p, module.Layout.PlacementOf(p.Id)))).ToList();
            var pins = bodies.SelectMany(b => b.Outline.Pins.Select(p => (p.At, Net: netAt.TryGetValue((b.Id, p.Pin), out int net) ? net : -1))).ToList();
            var pieces = new List<(Point A, Point B, int Net)>();
            foreach (Wire wire in module.Wires)
                for (int i = 1; i < routes[wire.Id].Count; i++)
                    pieces.Add((routes[wire.Id][i - 1], routes[wire.Id][i], nets[wire.Id]));

            var faults = new List<string>();
            foreach (Wire wire in module.Wires)
            {
                IReadOnlyList<Point> route = routes[wire.Id];
                int net = nets[wire.Id];
                string told = $"wire {wire.Id}, {string.Join(" ", route)}: ";
                for (int i = 1; i < route.Count; i++)
                {
                    Point a = route[i - 1], b = route[i];
                    if (bodies.Any(o => Over(a, b, new Point(o.Outline.Left, o.Outline.Bottom), new Point(o.Outline.Right, o.Outline.Top), -Near)))
                        faults.Add(told + "through a part");
                    if (pins.Any(p => p.Net != net && Over(a, b, p.At, p.At, Near)))
                        faults.Add(told + "over another net's pin");
                    if (pieces.Any(p => p.Net != net && Across(p.A, p.B) == Across(a, b) && Over(a, b, p.A, p.B, Near)))
                        faults.Add(told + "along another net's wire");
                    if (i < route.Count - 1 && pieces.Any(p => p.Net != net && Over(b, b, p.A, p.B, Near)))
                        faults.Add(told + "turns on another net's wire");
                }
            }
            return faults;
        }

        private static bool Across(Point a, Point b) => Math.Abs(a.Y - b.Y) < Near;

        /// <summary>Whether two boxes, each from corner to corner, meet, the second grown by <paramref name="by"/>.</summary>
        private static bool Over(Point a, Point b, Point c, Point d, double by) =>
            Math.Min(a.X, b.X) < Math.Max(c.X, d.X) + by && Math.Max(a.X, b.X) > Math.Min(c.X, d.X) - by &&
            Math.Min(a.Y, b.Y) < Math.Max(c.Y, d.Y) + by && Math.Max(a.Y, b.Y) > Math.Min(c.Y, d.Y) - by;
    }
}
