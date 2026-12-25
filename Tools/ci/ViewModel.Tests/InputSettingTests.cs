using System;
using System.Linq;
using BitSorter.Board;
using BitSorter.SystemVerilog;
using BitSorter.SystemVerilog.Syntax;
using NUnit.Framework;

namespace BitSorter.ViewModel.Tests
{
    /// <summary>An input's value set beside the input (<see cref="InputSetting"/>): over the stretch shown, never for a clock or in an exercise.</summary>
    public class InputSettingTests
    {
        private static LogicVec Bits(string bits) => LogicVec.FromBinary(bits);

        private static WorkbenchSession Session(params string[] entries)
        {
            var editor = new BoardEditor(Project.New("bench"));
            for (int i = 0; i < entries.Length; i++)
                Assert.IsTrue(PartsCatalog.Place(editor, "bench", PartsCatalog.Find(editor.Project, "bench", entries[i]), new Placement(1, -3 * i)).Done);
            double now = 0;
            var session = new WorkbenchSession(editor.Project, () => now += 0.01);
            session.Finish();
            return session;
        }

        private static InputSetting Of(WorkbenchSession session, int part, double time) =>
            InputSetting.Of(session.Project, session.Module, session.Project.TopModule.Parts[part].Id, time);

        [Test]
        public void ANewInput_IsSetForTheWholeRun_WhereverThePlayheadIs()
        {
            WorkbenchSession session = Session("input");
            InputSetting before = Of(session, 0, 13.7);
            Assert.IsTrue(before.Is(false), "a new input starts at 0");
            Assert.AreEqual("for the whole run", before.When("ps"));

            Assert.IsTrue(session.SetInput(before, Bits("1")).Done);
            session.Finish();
            Assert.IsTrue(Of(session, 0, 0).Is(true));
            Assert.IsTrue(Of(session, 0, 13.7).Is(true));

            Project set = session.Project;
            Assert.IsTrue(session.SetInput(Of(session, 0, 0), Bits("1")).Done);
            Assert.AreSame(set, session.Project, "the value it has is no edit, and no undo step");
            Assert.IsTrue(session.Undo());
            Assert.IsTrue(Of(session, 0, 0).Is(false), "one step back");
        }

        [Test]
        public void AnInputThatChanges_IsSetOverTheStretchShown_AndTheRestIsLeft()
        {
            WorkbenchSession session = Session("input");
            string port = Of(session, 0, 0).Port;
            Assert.IsTrue(session.SetInput(port, 10, 20, Bits("1")).Done);

            InputSetting middle = Of(session, 0, 19.9);
            Assert.AreEqual("from 10 ps to 20 ps", middle.When("ps"));
            Assert.IsTrue(middle.Holds(10) && middle.Holds(19.9) && !middle.Holds(20) && !middle.Holds(9.9));
            Assert.AreEqual("from 20 ps on", Of(session, 0, 20).When("ps"));

            Assert.IsTrue(session.SetInput(Of(session, 0, 25), Bits("1")).Done);
            Assert.IsTrue(Of(session, 0, 5).Is(false), "before it, as it was");
            Assert.IsTrue(Of(session, 0, 500).Is(true));
        }

        [Test]
        public void AClock_AnOutput_AnExercise_AndAnInputInsideABlock_HaveNone()
        {
            WorkbenchSession session = Session("clock", "output", "input");
            Assert.IsNull(Of(session, 0, 0), "a clock's values are its period's");
            Assert.IsNull(Of(session, 1, 0));
            Assert.IsNotNull(Of(session, 2, 0));
            Assert.IsNull(InputSetting.Of(session.Project, "another", session.Project.TopModule.Parts[2].Id, 0));
            Assert.IsNull(InputSetting.Of(session.Project, session.Module, -1, 0));
        }

        [Test]
        public void ABusIsReadAsTyped_AndAValueTooWideIsRefusedInWords()
        {
            WorkbenchSession session = Session("input");
            var port = (PortPart)session.Project.TopModule.Parts[0];
            Assert.IsTrue(session.Editor.Change(session.Module, port with { Width = 4 }).Done);
            InputSetting bus = Of(session, 0, 0);
            Assert.AreEqual(4, bus.Width);
            Assert.AreEqual("1010", bus.Read("10", out _)?.Format(Radix.Binary));
            Assert.AreEqual("1111", bus.Read("4'hF", out _)?.Format(Radix.Binary));
            Assert.IsNull(bus.Read("8'hFF", out string refusal));
            Assert.IsNotEmpty(refusal);
        }

        [Test]
        public void AllCombinations_WithNoneChosen_LeavesTheClockAndItsReset()
        {
            WorkbenchSession session = Session("clock", "reset", "input", "input");
            string[] names = session.Project.TopModule.Parts.Select(p => p.Name).ToArray();
            InputTable table = InputTable.Of(session.Project);
            Assert.IsTrue(table.TryAllCombinations(out Stimulus every, out string refusal), refusal);
            int Steps(string port) => every.Tracks.Single(t => t.Port == port).Steps.Count;
            Assert.AreEqual(2, Steps(names[1]), "the reset's pulse, as it was");
            Assert.AreEqual((2, 4), (Steps(names[2]), Steps(names[3])));

            Assert.IsFalse(InputTable.Of(Session("clock").Project).TryAllCombinations(out _, out string only));
            StringAssert.Contains("clock", only);
        }
    }
}
