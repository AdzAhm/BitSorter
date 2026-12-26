using System;
using System.Collections.Generic;
using System.Linq;
using BitSorter.Sim;
using NUnit.Framework;

namespace BitSorter.Board.Tests
{
    /// <summary>
    /// A wire's way round what is in its way (rebuilt 2026-12-26): the plain route where that is clear, else one that is, and the
    /// plain one again only where none is found. Ends on the grid, off it, level with each other and a hair from it; every facing
    /// and a tap's none; among parts, and among wires laid as routes are. And in the drawing of code no wire touches another
    /// net's or crosses a part at all, which the ways its layout makes promise (<see cref="LayeredLayout"/>).
    /// </summary>
    public class RouteSearchTests
    {
        private static readonly Facing?[] Facings = { null, Facing.Left, Facing.Right, Facing.Up, Facing.Down };
        private static readonly double[] Hairs = { 0, 0, 0, 0, 0, 0, 1e-10, -1e-10, 1e-7, -1e-7, 0.1, 1.0 / 3 };

        [Test]
        public void ARoute_IsClearOfEverything_OrThePlainOne([Range(0, 7)] int group)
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
                    List<Point> route = WireGeometry.Avoiding(a, fa, b, fb, around, own);
                    List<Point> automatic = WireGeometry.Orthogonal(a, fa, b, fb);
                    string which = $"seed {seed}, wire {wire}: {a} {fa} to {b} {fb}, " + string.Join(" ", route);
                    Assert.IsTrue(Near(route[0], a) && Near(route[route.Count - 1], b), which);
                    if (around.Clear(automatic, own))
                        plain++;
                    if (route.SequenceEqual(automatic))
                    {
                        if (!around.Clear(automatic, own))
                            stuck++;
                    }
                    else
                    {
                        round++;
                        Assert.IsTrue(around.Clear(route, own), which);
                        for (int i = 1; i < route.Count; i++)
                            Assert.IsTrue(Math.Abs(route[i].X - route[i - 1].X) < 1e-6 || Math.Abs(route[i].Y - route[i - 1].Y) < 1e-6, which);
                    }
                    around.AddWire(route, net);
                }
            }
            Assert.Greater(round, 300, "sanity: plenty go round something");
            Assert.Greater(stuck, 30, "and some have no way clear");
            Assert.Greater(plain, 300, "and plenty need none");
        }

        /// <summary>Whole drawings of code: every wire clear of every part and of every other net's wire, whichever is drawn first.</summary>
        [TestCase("ports", 24)]
        [TestCase("buses", 24)]
        [TestCase("multiplier", 6)]
        public void ADrawing_HasNoWireOnAnother_NorThroughAPart(string shape, int bits)
        {
            Project project = ProjectImporter.Import(new[] { new SourceFile("top.sv", shape == "multiplier" ? Multiplier(bits) : Adder(bits, shape == "buses")) }).Project;
            Design design = BoardCompiler.Compile(project).Elaborate().Design;
            Module module = project.TopModule.IsWritten
                ? RtlDrawing.Of(project, RtlExtractor.Of(design, project.Top), "drawing").Module
                : project.TopModule;
            Assert.Greater(module.Wires.Count, 100, "sanity: a drawing of some size");
            CollectionAssert.IsEmpty(DrawingFaults.Of(project, module));
        }

        private static bool Near(Point a, Point b) => Math.Abs(a.X - b.X) < 1e-6 && Math.Abs(a.Y - b.Y) < 1e-6;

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
