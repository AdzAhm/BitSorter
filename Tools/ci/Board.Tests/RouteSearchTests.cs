using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace BitSorter.Board.Tests
{
    /// <summary>
    /// A wire's way round what is in its way, searched for without trying every column and height of a wide drawing
    /// (2026-12-24), is the way trying them all found: a circuit is drawn as it always was. Ends on the grid, off it, level with
    /// each other and a hair from it; every facing and a tap's none; among parts, and among wires laid as routes are.
    /// </summary>
    public class RouteSearchTests
    {
        private static readonly Facing?[] Facings = { null, Facing.Left, Facing.Right, Facing.Up, Facing.Down };
        private static readonly double[] Hairs = { 0, 0, 0, 0, 0, 0, 1e-10, -1e-10, 1e-7, -1e-7, 0.1, 1.0 / 3 };

        [Test]
        public void ARoute_IsTheOneTryingEverythingFinds([Range(0, 7)] int group)
        {
            int round = 0, stuck = 0, plain = 0;
            for (int seed = group * 1000; seed < group * 1000 + 250; seed++)
            {
                var random = new Random(seed);
                double board = 6 + random.Next(5) * 8;
                double At() => Math.Round((random.NextDouble() - 0.5) * board * 4) / 4 + Hairs[random.Next(Hairs.Length)];
                var around = new WireObstacles();
                var pins = new List<(Point At, Facing? Facing)>();
                for (int i = random.Next(14); i > 0; i--)
                {
                    PartOutline part = PartGeometry.Placed(null, new GatePart { Kind = Sim.GateKind.And, Inputs = 1 + random.Next(4) },
                        new Placement(new Point(At(), At()), random.Next(4), random.Next(2) == 0));
                    around.AddPart(part);
                    pins.AddRange(part.Pins.Select(p => (p.At, (Facing?)p.Facing)));
                }

                for (int wire = 0; wire < 40; wire++)
                {
                    (Point At, Facing? Facing) End() => pins.Count > 0 && random.Next(3) > 0 ? pins[random.Next(pins.Count)]
                        : (new Point(At(), At()), Facings[random.Next(Facings.Length)]);
                    (Point a, Facing? fa) = End();
                    (Point b, Facing? fb) = End();
                    if (random.Next(5) == 0)
                        b = new Point(b.X, a.Y + Hairs[random.Next(Hairs.Length)]);
                    if (a.Equals(b))
                        continue;
                    int net = random.Next(12);
                    var own = new HashSet<int> { net };
                    List<Point> expected = RoutesTryingEverything.Avoiding(a, fa, b, fb, around, own);
                    List<Point> route = WireGeometry.Avoiding(a, fa, b, fb, around, own);
                    CollectionAssert.AreEqual(expected, route, $"seed {seed}, wire {wire}: {a} {fa} to {b} {fb}");

                    List<Point> automatic = WireGeometry.Orthogonal(a, fa, b, fb);
                    if (!around.RunsAlongAnother(automatic, own))
                        plain++;
                    else if (expected.SequenceEqual(automatic))
                        stuck++;
                    else
                        round++;
                    around.AddWire(route, net);
                }
            }
            Assert.Greater(round, 300, "sanity: plenty go round something");
            Assert.Greater(stuck, 300, "and plenty have no way clear");
            Assert.Greater(plain, 300, "and plenty need none");
        }
    }
}
