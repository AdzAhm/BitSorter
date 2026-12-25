using System;
using System.Collections.Generic;
using System.Linq;
using BitSorter.Sim;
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

        /// <summary>
        /// Whole drawings, wire by wire: each routed as asking every part and wire before it, for every column and height, routes
        /// it. The obstacles are asked by their lines since 2026-12-25, and a drawing opened before then must open the same.
        /// </summary>
        [TestCase("ports", 24)]
        [TestCase("buses", 24)]
        [TestCase("multiplier", 6)]
        public void ADrawing_IsRoutedAsTryingEverythingRoutesIt(string shape, int bits)
        {
            Project project = ProjectImporter.Import(new[] { new SourceFile("top.sv", shape == "multiplier" ? Multiplier(bits) : Adder(bits, shape == "buses")) }).Project;
            Design design = BoardCompiler.Compile(project).Elaborate().Design;
            Module module = project.TopModule.IsWritten
                ? RtlDrawing.Of(project, RtlExtractor.Of(design, project.Top), "drawing").Module
                : project.TopModule;

            Dictionary<int, IReadOnlyList<Point>> routes = WireGeometry.Wires(project, module);
            Dictionary<int, int> nets = WireGeometry.WireNets(module);
            var outlines = module.Parts.ToDictionary(p => p.Id, p => PartGeometry.Placed(project, p, module.Layout.PlacementOf(p.Id)));
            var around = new ObstaclesAskingEverything();
            foreach (PartOutline outline in outlines.Values)
                around.AddPart(outline);

            int round = 0;
            foreach (Wire wire in module.Wires)
            {
                Assert.IsFalse(wire.From.IsTap || wire.To.IsTap, "sanity: every wire runs from a pin to a pin");
                Assert.IsTrue(outlines[wire.From.Pin.Part].TryPin(wire.From.Pin.Pin, out PinSpot from) & outlines[wire.To.Pin.Part].TryPin(wire.To.Pin.Pin, out PinSpot to));
                var own = new HashSet<int> { nets[wire.Id] };
                List<Point> expected = RoutesTryingEverything.Avoiding(from.At, from.Facing, to.At, to.Facing, around.RunsAlongAnother, around.Clear, own);
                CollectionAssert.AreEqual(expected, routes[wire.Id], $"wire {wire.Id}");
                if (!expected.SequenceEqual(WireGeometry.Orthogonal(from.At, from.Facing, to.At, to.Facing)))
                    round++;
                around.AddWire(expected, nets[wire.Id]);
            }
            TestContext.WriteLine($"{module.Parts.Count} parts, {module.Wires.Count} wires, {round} round something");
            Assert.Greater(round, 20, "sanity: plenty go round something");
        }

        private static string Adder(int bits, bool buses)
        {
            string At(string name, int i) => buses ? $"{name}[{i}]" : name + i;
            string Each(string direction, string name) => buses ? $"{direction} logic [{bits - 1}:0] {name}"
                : string.Join(", ", Enumerable.Range(0, bits).Select(i => $"{direction} logic {name}{i}"));
            string carries = buses ? $"logic [{bits}:0] c;" : string.Join(" ", Enumerable.Range(0, bits + 1).Select(i => $"wire c{i};"));
            return $"module top({Each("input", "a")}, {Each("input", "b")}, input logic cin, {Each("output", "s")}, output logic cout);\n" +
                $"{carries}\nbuf z0({At("c", 0)}, cin);\nbuf z1(cout, {At("c", bits)});\n" +
                string.Concat(Enumerable.Range(0, bits).Select(i => $"wire p{i}, g{i}, h{i}; xor x{i}(p{i}, {At("a", i)}, {At("b", i)}); xor y{i}({At("s", i)}, p{i}, {At("c", i)}); " +
                    $"and m{i}(g{i}, {At("a", i)}, {At("b", i)}); and k{i}(h{i}, p{i}, {At("c", i)}); or o{i}({At("c", i + 1)}, g{i}, h{i});\n")) + "endmodule\n";
        }

        /// <summary>Rows of adders over one another, their wires crossing between the rows.</summary>
        private static string Multiplier(int bits)
        {
            var s = new System.Text.StringBuilder($"module top(input logic [{bits - 1}:0] a, b, output logic [{2 * bits - 1}:0] p);\n");
            for (int i = 0; i < bits; i++)
            {
                s.Append($"wire [{bits - 1}:0] r{i}; wire [{bits}:0] s{i}, k{i};\n");
                for (int j = 0; j < bits; j++)
                    s.Append($"and g{i}_{j}(r{i}[{j}], a[{j}], b[{i}]);\n");
                if (i == 0)
                {
                    s.Append("assign s0 = {1'b0, r0};\n");
                    continue;
                }
                s.Append($"buf z{i}(k{i}[0], 1'b0);\n");
                for (int j = 0; j < bits; j++)
                    s.Append($"wire t{i}_{j}, u{i}_{j}, v{i}_{j}; xor x{i}_{j}(t{i}_{j}, r{i}[{j}], s{i - 1}[{j + 1}]); xor y{i}_{j}(s{i}[{j}], t{i}_{j}, k{i}[{j}]); " +
                        $"and m{i}_{j}(u{i}_{j}, r{i}[{j}], s{i - 1}[{j + 1}]); and q{i}_{j}(v{i}_{j}, t{i}_{j}, k{i}[{j}]); or o{i}_{j}(k{i}[{j + 1}], u{i}_{j}, v{i}_{j});\n");
                s.Append($"assign s{i}[{bits}] = k{i}[{bits}]; assign p[{i - 1}] = s{i - 1}[0];\n");
            }
            return s.Append($"assign p[{2 * bits - 1}:{bits - 1}] = s{bits - 1};\nendmodule\n").ToString();
        }
    }
}
