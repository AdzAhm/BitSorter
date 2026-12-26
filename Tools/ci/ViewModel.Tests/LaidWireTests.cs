using System.Collections.Generic;
using System.IO;
using System.Linq;
using BitSorter.Board;
using BitSorter.Board.Tests;
using BitSorter.Sim;
using NUnit.Framework;

namespace BitSorter.ViewModel.Tests
{
    /// <summary>
    /// The ways a layout gives its wires (2026-12-26; <see cref="Route.Laid"/>). Every drawing BitSorter lays out has no wire
    /// through a part, along another net's or turning on one; a way holds while its two pins stand where it ends, and a part put
    /// by hand has its wires find their own; and the save keeps them, a save from before having none.
    /// </summary>
    public class LaidWireTests
    {
        public static IEnumerable<string> Designs() => WorkbenchSamples.All.Select(s => s.Name).Concat(ExerciseFiles.Ids());

        [TestCaseSource(nameof(Designs))]
        public void ADrawingLaidOut_HasNoWireOnAnother_NorThroughAPart(string design)
        {
            var sample = WorkbenchSamples.All.FirstOrDefault(s => s.Name == design);
            Project project = sample.Name != null ? sample.Build() : Imported(File.ReadAllText(Path.Combine(ExerciseFiles.Solutions, design + ".sv")));
            CompiledProject compiled = BoardCompiler.Compile(project);
            Design made = compiled.Elaborate().Design;
            var faults = new List<string>();
            var seen = new HashSet<string>();
            int drawn = 0;
            Down(compiled.DesignPath);
            foreach (Module module in project.Modules.Where(m => !m.IsWritten && m.Parts.Count > 0))
                Look(project, module with { Layout = Tidying.Of(project, module) }, module.Name + ", tidied");
            Assert.Greater(drawn, 0, "sanity: something is drawn");
            CollectionAssert.IsEmpty(faults);

            void Down(string path)
            {
                RtlNetlist netlist = RtlExtractor.Of(made, path);
                Module module = netlist == null ? null : project.Find(netlist.Module);
                if (module == null)
                    return;
                if (seen.Add(module.Name) && module.IsWritten)
                    foreach (bool gates in new[] { false, true })
                        if (RtlDrawing.PartsOf(project, netlist, gates) <= 800)   // as many as a browser draws
                        {
                            RtlDrawing drawing = RtlDrawing.Of(project, netlist, module.Name, gates, gates ? null : module);
                            Look(drawing.Project, drawing.Module, module.Name + (gates ? ", gates" : ""));
                        }
                foreach (RtlCell cell in netlist.Cells)
                    if (cell.Kind == RtlKind.Instance)
                        Down(path + "." + cell.Name);
            }

            void Look(Project of, Module module, string what)
            {
                drawn++;
                faults.AddRange(DrawingFaults.Of(of, module).Select(f => what + ": " + f));
            }
        }

        /// <summary>
        /// Nothing stands far off from the rest: a drawing is not much taller than its fullest column. The pipelined processor's
        /// forwarding was twice as tall, a constant and three muxes off at the top by themselves (2026-12-26).
        /// </summary>
        [Test]
        public void ADrawing_IsNotMuchTallerThanItsFullestColumn()
        {
            Project project = WorkbenchSamples.All.First(s => s.Name == "Pipelined RISC-V").Build();
            CompiledProject compiled = BoardCompiler.Compile(project);
            Design made = compiled.Elaborate().Design;
            RtlNetlist netlist = RtlExtractor.Of(made, PathOf(compiled.DesignPath));
            RtlDrawing drawing = RtlDrawing.Of(project, netlist, netlist.Module, false, project.Find(netlist.Module));
            var outlines = drawing.Module.Parts.Select(p => PartGeometry.Placed(drawing.Project, p, drawing.Module.Layout.PlacementOf(p.Id))).ToList();
            double tall = outlines.Max(o => o.Top) - outlines.Min(o => o.Bottom);
            double fullest = outlines.GroupBy(o => System.Math.Round((o.Left + o.Right) / 2)).Max(c => c.Sum(o => o.Top - o.Bottom + LayeredLayout.RowGap));
            Assert.LessOrEqual(tall, 1.5 * fullest, $"{tall} tall, its fullest column {fullest}");

            string PathOf(string path)
            {
                RtlNetlist at = RtlExtractor.Of(made, path);
                if (at == null || at.Module == "pcpu_forward")
                    return at == null ? null : path;
                return at.Cells.Where(c => c.Kind == RtlKind.Instance).Select(c => PathOf(path + "." + c.Name)).FirstOrDefault(p => p != null);
            }
        }

        [Test]
        public void AWay_HoldsWhileItsPinsStand_AndAPartPutByHandFindsItsOwn()
        {
            Project project = Imported(HalfAdders);
            Module module = project.TopModule;
            Dictionary<int, IReadOnlyList<Point>> laid = WireGeometry.Wires(project, module);
            foreach (Wire wire in module.Wires)
                CollectionAssert.AreEqual(module.Layout.Routes[wire.Id].Laid, laid[wire.Id], "as the layout gave it");

            var editor = new BoardEditor(project);
            Part gate = module.Parts.First(p => p is GatePart);
            Assert.IsTrue(editor.Move(module.Name, gate.Id, module.Layout.PlacementOf(gate.Id).Moved(1, 7)).Done);
            Module moved = editor.Project.TopModule;
            Dictionary<int, IReadOnlyList<Point>> routes = WireGeometry.Wires(editor.Project, moved);
            PartOutline outline = PartGeometry.Placed(editor.Project, gate, moved.Layout.PlacementOf(gate.Id));
            int kept = 0;
            foreach (Wire wire in module.Wires)
                if (wire.Touches(gate.Id))
                {
                    PinRef pin = wire.From.Pin.Part == gate.Id ? wire.From.Pin : wire.To.Pin;
                    Assert.IsTrue(outline.TryPin(pin.Pin, out PinSpot spot));
                    Assert.IsTrue(routes[wire.Id][0].Equals(spot.At) || routes[wire.Id][routes[wire.Id].Count - 1].Equals(spot.At), "its wires go with it");
                }
                else if (routes[wire.Id].SequenceEqual(laid[wire.Id]))
                    kept++;
            Assert.Greater(kept, 3, "the rest stay where they lay");

            Assert.IsTrue(editor.Undo());
            Assert.AreEqual(laid.Count, WireGeometry.Wires(editor.Project, editor.Project.TopModule).Count(w => w.Value.SequenceEqual(laid[w.Key])), "and put back, so are they");
        }

        [Test]
        public void EverythingMovedTogether_TakesItsWaysWithIt()
        {
            Project project = Imported(HalfAdders);
            Module module = project.TopModule;
            Dictionary<int, IReadOnlyList<Point>> laid = WireGeometry.Wires(project, module);
            var editor = new BoardEditor(project);
            Assert.IsTrue(editor.MoveParts(module.Name, module.Parts.ToDictionary(p => p.Id, p => module.Layout.PlacementOf(p.Id).Moved(3, -2.25))).Done);
            foreach (KeyValuePair<int, IReadOnlyList<Point>> way in WireGeometry.Wires(editor.Project, editor.Project.TopModule))
                CollectionAssert.AreEqual(laid[way.Key].Select(p => new Point(p.X + 3, p.Y - 2.25)), way.Value);
        }

        [Test]
        public void TheSave_KeepsTheWays_AndOneFromBeforeHasNone()
        {
            Project project = Imported(HalfAdders);
            Module module = project.TopModule;
            ProjectRecord record = ProjectRecord.From(project);
            Module back = record.ToProject(new List<string>()).TopModule;
            Assert.AreEqual(module.Wires.Count, back.Layout.Routes.Count(r => r.Value.Laid != null), "sanity: every wire has a way");
            foreach (Wire wire in module.Wires)
                CollectionAssert.AreEqual(module.Layout.Routes[wire.Id].Laid, back.Layout.Routes[wire.Id].Laid);

            foreach (ModuleRecord saved in record.modules)
                saved.laid = null;
            Project old = record.ToProject(new List<string>());
            foreach (Part part in module.Parts)
                Assert.AreEqual(module.Layout.PlacementOf(part.Id), old.TopModule.Layout.PlacementOf(part.Id), "its parts where the student left them");
            Assert.AreEqual(module.Wires.Count, WireGeometry.Wires(old, old.TopModule).Count, "and every wire finds its own way");
        }

        [TestCase("1 0 0 4")]
        [TestCase("x 0 0 4 4")]
        [TestCase("1 a b 4 4;;; ;")]
        [TestCase("1 99999999999999999999999 0 4 4")]
        public void WaysThatDoNotRead_AreLeftOut(string laid)
        {
            ProjectRecord record = ProjectRecord.From(Imported(HalfAdders));
            foreach (ModuleRecord saved in record.modules)
                saved.laid = laid;
            Project back = record.ToProject(new List<string>());
            Assert.IsFalse(back.TopModule.Layout.Routes.Values.Any(r => r.Laid != null));
            Assert.AreEqual(back.TopModule.Wires.Count, WireGeometry.Wires(back, back.TopModule).Count);
        }

        [Test]
        public void AWireBentByHand_GoesItsLaidWayAgain_OnceItsBendsAreDropped()
        {
            Project project = Imported(HalfAdders);
            Module module = project.TopModule;
            Wire wire = module.Wires[0];
            IReadOnlyList<Point> laid = module.Layout.Routes[wire.Id].Laid;
            var editor = new BoardEditor(project);
            Point bend = new Point(laid[0].X + 1, laid[0].Y + 30), next = new Point(bend.X + 1, bend.Y);
            Assert.IsTrue(editor.Reroute(module.Name, wire.Id, new Route { Bends = new[] { bend, next } }).Done);
            CollectionAssert.Contains(WireGeometry.Wires(editor.Project, editor.Project.TopModule)[wire.Id], bend);
            Project saved = ProjectRecord.From(editor.Project).ToProject(new List<string>());
            CollectionAssert.Contains(WireGeometry.Wires(saved, saved.TopModule)[wire.Id], bend, "the save keeps the bend");
            Assert.IsTrue(editor.Reroute(module.Name, wire.Id, new Route()).Done);
            CollectionAssert.AreEqual(laid, WireGeometry.Wires(editor.Project, editor.Project.TopModule)[wire.Id]);
        }

        private const string HalfAdders = "module top(input logic a, b, c, output logic s, co);\n    wire p, g, h;\n" +
            "    xor x1(p, a, b); and a1(g, a, b); xor x2(s, p, c); and a2(h, p, c); or o1(co, g, h);\nendmodule\n";

        private static Project Imported(string code)
        {
            ProjectImport import = ProjectImporter.Import(new[] { new SourceFile("top.sv", code) });
            Assert.IsTrue(import.Succeeded, string.Join("\n", import.Notes));
            return import.Project;
        }
    }
}
