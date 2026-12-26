using System;
using System.Collections.Generic;
using BitSorter.Board;
using BitSorter.Sim;
using NUnit.Framework;

namespace BitSorter.ViewModel.Tests
{
    /// <summary>
    /// The run an import makes to find where its testbench stops is the one its project opens on (<see cref="MadeRun"/>): it
    /// was made twice, 1.1 s of a 1.4 s freeze at 100,000 cycles in a browser. Held to a run made the ordinary way.
    /// </summary>
    public class MadeRunTests
    {
        private const string Counter =
            "module counter(input logic clk, input logic rst, output logic [7:0] q);\n" +
            "    always_ff @(posedge clk) if (rst) q <= 0; else q <= #1 q + 1;\nendmodule\n";

        private static string Bench(string ending) =>
            "module counter_tb;\n    logic clk = 0, rst = 1; logic [7:0] q;\n    counter dut(.clk(clk), .rst(rst), .q(q));\n" +
            "    always #5 clk = ~clk;\n    initial begin\n        #12 rst = 0; $display(\"go %0d\", q);\n" + ending + "    end\nendmodule\n";

        private const string Stops = "        repeat (300) @(posedge clk); $display(\"at %0d\", q); $stop; #40 $display(\"on %0d\", q); $finish;\n";
        private const string Finishes = "        repeat (300) @(posedge clk); $display(\"at %0d\", q); $finish;\n";

        private static ProjectImport Import(string bench) =>
            ProjectImporter.Import(new[] { new SourceFile("counter.sv", Counter), new SourceFile("counter_tb.sv", bench) });

        private static RunSession Opened(Project project, MadeRun made, double budget = 1e9)
        {
            double now = 0;   // every look at the clock is a millisecond on
            return RunSession.Open(project, () => now++, budgetMilliseconds: budget, made: made);
        }

        private static void HoldTheSame(RunSession made, RunSession again)
        {
            Assert.AreEqual(again.Model.End, made.Model.End);
            Assert.AreEqual(again.Model.Complete, made.Model.Complete);
            Assert.AreEqual(again.Model.Reached, made.Model.Reached);
            Assert.AreEqual(again.Model.SettledAt, made.Model.SettledAt);
            Assert.AreEqual(again.Ended, made.Ended);
            Assert.AreEqual(again.Suspended, made.Suspended);
            Assert.AreEqual(again.Model.Session.History.Recorded, made.Model.Session.History.Recorded);
            for (long t = 0; t <= again.Model.End; t += 3)
            {
                again.Model.Seek(t);
                made.Model.Seek(t);
                for (int n = 0; n < again.Model.Layout.Nets.Count; n++)
                    Assert.AreEqual(again.Model.NetValue(n), made.Model.NetValue(n), $"net {n} at {t}");
                Assert.AreEqual(again.Model.Markers.Count, made.Model.Markers.Count, $"changes on their way at {t}");
            }
        }

        [TestCase(Stops, RunStatus.Suspended)]
        [TestCase(Finishes, RunStatus.Finished)]
        [TestCase("", RunStatus.ReachedTime)]   // a clock that runs for ever, shown to where the import gave up
        public void AnImport_OpensOnTheRunItMade_TheSameAsOneMadeAgain(string ending, RunStatus ended)
        {
            ProjectImport import = Import(Bench(ending));
            Assert.IsTrue(import.Succeeded);
            Assert.IsNotNull(import.Run, "the run kept");
            Assert.AreEqual(ended, import.Run.Ended);
            if (ending.Length == 0)
                return;   // two million events: how it ended is enough

            RunSession made = Opened(import.Project, import.Run), again = Opened(import.Project, null);
            made.Finish();
            again.Finish();
            Assert.AreSame(import.Run.Session, made.Model.Session, "shown, not made again");
            HoldTheSame(made, again);
        }

        [Test]
        public void ARunMadeAlready_IsReadAStretchAFrame_AndRunsOnPastItsStop()
        {
            ProjectImport import = Import(Bench(Stops));
            RunSession made = Opened(import.Project, import.Run, budget: 3), again = Opened(import.Project, null);
            Assert.IsFalse(made.Model.Complete, "a long run is not read in the frame it opens in");
            Assert.Less(made.Model.Reached, made.Model.End);
            Assert.IsFalse(made.Suspended, "being made, to all who ask, until it is read");
            Assert.IsNull(made.Ended);
            Assert.IsFalse(made.RunOn(made.Model.End + 100), "and cannot be run on yet");

            long reached = made.Model.Reached;
            int frames = 0;
            while (!made.Done && frames++ < 10_000)
            {
                Assert.IsTrue(made.Frame());
                Assert.Greater(made.Model.Complete ? made.Model.End + 1 : made.Model.Reached, reached, "every frame reads on");
                reached = made.Model.Reached;
            }
            Assert.Greater(frames, 1);
            again.Finish();
            HoldTheSame(made, again);

            Assert.IsTrue(made.RunOn(made.Model.End + 100));
            Assert.IsTrue(again.RunOn(again.Model.End + 100));
            made.Finish();
            again.Finish();
            Assert.AreEqual(RunStatus.Finished, made.Ended);
            HoldTheSame(made, again);
        }

        [Test]
        public void ADrawingChangedWhileTheRunIsRead_ShowsAllOfIt()
        {
            ProjectImport import = Import(Bench(Stops));
            RunSession made = Opened(import.Project, import.Run, budget: 3), again = Opened(import.Project, null);
            again.Finish();
            made.Relayout(made.Model.Layout);
            Assert.IsTrue(made.Done);
            HoldTheSame(made, again);
        }

        [Test]
        public void ATestbenchThatRunsOut_IsMadeAgain_ShownToATenthPastItsLastChange()
        {
            ProjectImport import = ProjectImporter.Import(new[] { new SourceFile("inv.sv",
                "module inv(input logic a, output logic y);\n    assign #2 y = ~a;\nendmodule\n" +
                "module inv_tb;\n    logic a, y;\n    inv dut(.a(a), .y(y));\n    initial begin a = 0; #20 a = 1; end\nendmodule\n") });
            Assert.IsTrue(import.Succeeded);
            Assert.IsNull(import.Run, "it stands far past the end shown");
            Assert.AreEqual(24, import.Project.Stimulus.End);
        }

        [Test]
        public void ARunOfAnotherProject_IsNotShown()
        {
            ProjectImport import = Import(Bench(Stops));
            Module bench = import.Project.Find("counter_tb");
            Project edited = import.Project.WithModule(bench with { Source = bench.Source.Replace("#12", "#13") });
            Assert.AreNotSame(import.Run.Session, Opened(edited, import.Run).Model.Session, "other code");

            Project longer = import.Project with { Stimulus = import.Project.Stimulus with { End = import.Project.Stimulus.End + 1 } };
            Assert.AreNotSame(import.Run.Session, Opened(longer, import.Run).Model.Session, "another end");

            Project files = import.Project with { Files = new List<ProjectFile> { new ProjectFile { Name = "a.hex", Text = "00" } } };
            Assert.AreNotSame(import.Run.Session, Opened(files, import.Run).Model.Session, "other files");
        }
    }
}
