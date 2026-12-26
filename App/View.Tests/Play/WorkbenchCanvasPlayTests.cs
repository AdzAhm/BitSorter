using System.Collections;
using System.Linq;
using BitSorter.Board;
using BitSorter.SystemVerilog;
using BitSorter.View;
using BitSorter.ViewModel;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;
using UnityEngine.UI;
using BoardPoint = BitSorter.Board.Point;
using Object = UnityEngine.Object;

namespace BitSorter.PlayMode.Tests
{
    /// <summary>
    /// The workbench's canvas edited in the real game (Part 10a), one real gesture each through the fixture's own
    /// mouse and keyboard: a part taken from the strip and placed with a click, dragged on the grid, a box drawn
    /// round two parts, Delete, and Ctrl+Z; MY CIRCUIT kept across reopening; Space still playing and pausing, and
    /// with a drag panning; Escape putting a part in hand down before it leaves. And wires (Part 10b): a half adder
    /// built from nothing with the mouse, its inputs flipped on the waveform, a wire being drawn let go with
    /// Escape, and a selected wire reshaped by a drag on its piece (Part 10b-2); and the inspector (Part 10c), a
    /// gate's delay changed and a net named through it; and copy, paste, the right-click menu and the minimap (Part
    /// 10d). What each gesture decides is held under dotnet (<c>CanvasTests</c>, <c>WiringTests</c>); these hold
    /// that the mouse reaches it.
    /// </summary>
    [TestFixture]
    public class WorkbenchCanvasPlayTests : InputTestFixture
    {
        private Keyboard _keyboard;
        private Mouse _mouse;

        [OneTimeSetUp]
        public void OneTimeSetup()
        {
            SaveGuard.Redirect();
        }

        [OneTimeTearDown]
        public void OneTimeCleanup() => SaveGuard.Release();

        public override void Setup()
        {
            base.Setup();
            _keyboard = Keyboard.current;
            _mouse = Mouse.current;
        }

        public override void TearDown()
        {
            SaveGuard.Clear();
            base.TearDown();
        }

        [UnityTearDown]
        public IEnumerator ClearTheScene()
        {
            yield return TestScene.Clear();
        }

        private static T Find<T>() where T : Object => Object.FindFirstObjectByType<T>();

        private static IEnumerator Click(string name)
        {
            // The workbench's toolbar is the shell's (Part 11a): a button there is pressed as Enter on it would.
            UnityEngine.UIElements.Button shell = ShellPanel.Find<UnityEngine.UIElements.Button>(name);
            if (shell != null)
            {
                ShellPanel.Submit(shell);
            }
            else
            {
                GameObject found = GameObject.Find(name);
                Assert.IsNotNull(found, $"no '{name}' on screen");
                found.GetComponent<Button>().onClick.Invoke();
            }

            yield return null;
            yield return null;
        }

        /// <summary>The workbench open on MY CIRCUIT, blank, its run made.</summary>
        private static IEnumerator OpenMyCircuit()
        {
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            Assert.IsTrue(workbench.IsOpen);
            if (workbench.Sample != 0)
                workbench.ShowSample(0);
            yield return null;
            yield return null;
            Assert.AreEqual(0, workbench.Sample);
        }

        private IEnumerator Tap(KeyControl key)
        {
            Press(key);
            yield return null;
            Release(key);
            yield return null;
        }

        /// <summary>The pointer to <paramref name="at"/> on the board, a frame for the panel to see it.</summary>
        private IEnumerator PointAt(WorkbenchPanel workbench, BoardPoint at)
        {
            Move(_mouse.position, workbench.ScreenPointOf(at));
            yield return null;
        }

        /// <summary>A left press at <paramref name="from"/>, dragged to <paramref name="to"/> in a few steps, and let go.</summary>
        private IEnumerator Drag(WorkbenchPanel workbench, BoardPoint from, BoardPoint to, ButtonControl button = null)
        {
            button ??= _mouse.leftButton;
            Vector2 a = workbench.ScreenPointOf(from), b = workbench.ScreenPointOf(to);
            Move(_mouse.position, a);
            yield return null;
            Press(button);
            yield return null;
            for (int step = 1; step <= 4; step++)
            {
                Move(_mouse.position, Vector2.Lerp(a, b, step / 4f));
                yield return null;
            }

            Release(button);
            yield return null;
            yield return null;
        }

        /// <summary>A left click at <paramref name="at"/> on the board.</summary>
        private IEnumerator ClickAt(WorkbenchPanel workbench, BoardPoint at)
        {
            yield return PointAt(workbench, at);
            Press(_mouse.leftButton);
            yield return null;
            Release(_mouse.leftButton);
            yield return null;
            yield return null;
        }

        private static Module Top(WorkbenchPanel workbench) => workbench.Session.Project.TopModule;

        /// <summary>Frames until the session's replay has taken over, with a cap that fails loudly.</summary>
        private static IEnumerator UntilReplayed(WorkbenchPanel workbench)
        {
            for (int frame = 0; frame < 600 && workbench.Session.Replaying; frame++)
                yield return null;
            Assert.IsFalse(workbench.Session.Replaying, "the replay never took over");
            yield return null;
        }

        [UnityTest]
        public IEnumerator APartFromTheStrip_IsPlacedWithAClick_DraggedOnTheGrid_BoxedWithAnother_AndTakenAwayWithDelete()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            Assert.IsEmpty(Top(workbench).Parts);

            // An input, taken from the strip and placed with a click, on the grid.
            yield return Click(WorkbenchPanel.PartButtonName("input"));
            Assert.IsNotNull(workbench.Editor.InHand, "the strip's button should put an input in hand");
            yield return ClickAt(workbench, new BoardPoint(2.1, -2.05));
            Part input = Top(workbench).Parts.Single();
            Assert.IsInstanceOf<PortPart>(input);
            Assert.AreEqual(new Placement(2, -2), Top(workbench).Layout.PlacementOf(input.Id), "placed on the grid under the click");
            Assert.IsNull(workbench.Editor.InHand, "placed, and put down");
            yield return UntilReplayed(workbench);
            CollectionAssert.Contains(workbench.List.AllSignals.Select(s => s.Key).ToArray(), input.Name, "the input placed has its row in the waveform");

            // An AND, placed and then dragged a cell to the right.
            Assert.IsTrue(workbench.TakeFromStrip("and"));
            yield return ClickAt(workbench, new BoardPoint(6, -2));
            int and = Top(workbench).Parts.Single(p => p is GatePart).Id;
            yield return Drag(workbench, new BoardPoint(6, -2), new BoardPoint(7.1, -2.08));
            Assert.AreEqual(new Placement(7, -2), Top(workbench).Layout.PlacementOf(and), "dragged a cell on, landing on the grid");

            // A box round both, from empty space inside the circuit's window.
            yield return Drag(workbench, new BoardPoint(0.5, -0.5), new BoardPoint(9, -4));
            CollectionAssert.AreEquivalent(new[] { input.Id, and }, workbench.Editor.Selection.Parts, "the box took both");

            yield return Tap(_keyboard.deleteKey);
            Assert.IsEmpty(Top(workbench).Parts, "Delete took the selection away");

            Press(_keyboard.leftCtrlKey);
            yield return Tap(_keyboard.zKey);
            Release(_keyboard.leftCtrlKey);
            yield return null;
            Assert.AreEqual(2, Top(workbench).Parts.Count, "Ctrl+Z brought both back, in one step");
        }

        /// <summary>
        /// The circuit is kept the moment BitSorter loses the focus, not half a second after its last edit (the 16c pilot): an
        /// edit made and the window closed at once was lost, and a browser tab put behind another never wrote it at all.
        /// </summary>
        [UnityTest]
        public IEnumerator AnEdit_IsKeptAtOnce_WhenBitSorterLosesTheFocus()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            Assert.IsTrue(workbench.TakeFromStrip("xor"));
            yield return ClickAt(workbench, new BoardPoint(4, -2));
            Assert.AreEqual(1, Top(workbench).Parts.Count, "sanity: placed");

            workbench.SendMessage("OnApplicationFocus", false, SendMessageOptions.DontRequireReceiver);
            var store = new ProgressStore(ProgressStore.DefaultPath);
            store.Load();
            Assert.IsTrue(store.TryGetProject(WorkbenchSamples.MyCircuitKey, out Project kept, new System.Collections.Generic.List<string>()),
                "MY CIRCUIT in the save");
            Assert.AreEqual(1, kept.TopModule.Parts.Count, "with the edit just made");
        }

        /// <summary>
        /// Another window's save is never written over (browser-1; Ahmad's decision, 2026-11-03: warn and reload): a second
        /// BitSorter reads the save, solves an exercise and writes it, and this window's next keep writes nothing, says so on
        /// the chip in plain words and asks to reload -- and FILE, RELOAD THE SAVE opens what the other window saved.
        /// </summary>
        [UnityTest]
        public IEnumerator AnotherWindowsSave_IsNeverWrittenOver_TheChipSaysSo_AndReloadOpensIt()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            Assert.IsTrue(workbench.TakeFromStrip("xor"));
            yield return ClickAt(workbench, new BoardPoint(4, -2));
            workbench.SendMessage("OnApplicationFocus", false, SendMessageOptions.DontRequireReceiver);   // kept at once
            Assert.AreEqual(SaveHold.None, Find<ProgressTracker>().Store.Held, "sanity: this window's own save, written");

            // Another window: it reads the save as this one left it, solves an exercise, and writes it.
            var other = new ProgressStore(ProgressStore.DefaultPath);
            other.Load();
            Assert.IsTrue(other.MarkComplete("half-adder"));

            yield return null;
            yield return null;
            Assert.IsTrue(workbench.TakeFromStrip("and"));
            yield return ClickAt(workbench, new BoardPoint(10, -2));   // beside the XOR: below it is under the dock at this zoom
            Assert.AreEqual(2, Top(workbench).Parts.Count, "sanity: placed, an edit to keep");
            workbench.SendMessage("OnApplicationFocus", false, SendMessageOptions.DontRequireReceiver);
            yield return null;
            yield return null;

            Assert.AreEqual(SaveHold.WrittenElsewhere, Find<ProgressTracker>().Store.Held);
            Assert.AreEqual(WorkbenchPanel.SavedElsewhere, workbench.ChipText, "said on the chip");
            Assert.AreEqual(WorkbenchPanel.ReloadQuestion, workbench.Ask.Question, "and the question to reload asked");
            var saved = new ProgressStore(ProgressStore.DefaultPath);
            saved.Load();
            Assert.IsTrue(saved.IsComplete("half-adder"), "the other window's solve is in the save still");
            Assert.IsTrue(saved.TryGetProject(WorkbenchSamples.MyCircuitKey, out Project kept, new System.Collections.Generic.List<string>()));
            Assert.AreEqual(1, kept.TopModule.Parts.Count, "MY CIRCUIT as this window kept it before the other wrote, not since");

            workbench.Ask.Close();
            workbench.OpenFileMenu();
            yield return null;
            Assert.IsTrue(workbench.FileMenu.Offers(FileAction.ReloadSave), "FILE offers to reload while the save is held");
            yield return Click(FileMenu.ActionItem + FileAction.ReloadSave);

            WorkbenchPanel again = null;
            for (int frame = 0; frame < 300 && again == null; frame++)
            {
                yield return null;
                WorkbenchPanel found = Find<WorkbenchPanel>();
                if (found != null && found != workbench && found.IsOpen)
                    again = found;
            }
            Assert.IsNotNull(again, "BitSorter opened again");
            ProgressStore reread = Find<ProgressTracker>().Store;
            Assert.AreEqual(SaveHold.None, reread.Held, "on the save as it is now");
            Assert.IsTrue(reread.IsComplete("half-adder"), "the other window's solve read");
            Assert.AreEqual(0, again.Sample, "on what was open, MY CIRCUIT");
            Assert.AreEqual(1, Top(again).Parts.Count, "as the save keeps it");
        }

        /// <summary>
        /// A save that fails says so on the chip (the 16c pilot: every keep failed in silence, a whole session's work held only
        /// in the window): here a folder stands where the save writes first.
        /// </summary>
        [UnityTest]
        public IEnumerator ASaveThatFails_SaysSoOnTheChip()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            string blocker = ProgressStore.DefaultPath + ".tmp";
            System.IO.Directory.CreateDirectory(blocker);
            try
            {
                Assert.IsTrue(workbench.TakeFromStrip("xor"));
                yield return ClickAt(workbench, new BoardPoint(4, -2));
                workbench.ShowSample(3);   // leaving MY CIRCUIT keeps it at once
                yield return null;
                yield return null;
                StringAssert.StartsWith("BitSorter could not save", workbench.ChipText);
            }
            finally
            {
                System.IO.Directory.Delete(blocker, true);
            }
        }

        /// <summary>
        /// A keep that failed for a passing reason -- the disk full a moment, the file held by a scan -- is tried again as
        /// BitSorter loses the focus: it counted as kept, so the flush on focus loss and on quit found nothing to write, and
        /// every edit since the last keep that worked stayed only in the window (save-5).
        /// </summary>
        [UnityTest]
        public IEnumerator AKeepThatFailed_IsTriedAgain_AsBitSorterLosesTheFocus()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            string blocker = ProgressStore.DefaultPath + ".tmp";
            System.IO.Directory.CreateDirectory(blocker);
            try
            {
                Assert.IsTrue(workbench.TakeFromStrip("xor"));
                yield return ClickAt(workbench, new BoardPoint(4, -2));
                workbench.SendMessage("OnApplicationFocus", false, SendMessageOptions.DontRequireReceiver);   // kept at once, and failed
                yield return null;
                yield return null;
                StringAssert.StartsWith("BitSorter could not save", workbench.ChipText, "sanity: the keep failed");
            }
            finally
            {
                System.IO.Directory.Delete(blocker, true);
            }

            // What made it fail has passed; BitSorter loses the focus again, with no edit since.
            workbench.SendMessage("OnApplicationFocus", false, SendMessageOptions.DontRequireReceiver);
            var store = new ProgressStore(ProgressStore.DefaultPath);
            store.Load();
            Assert.IsTrue(store.TryGetProject(WorkbenchSamples.MyCircuitKey, out Project kept, new System.Collections.Generic.List<string>()),
                "MY CIRCUIT written once the save could be");
            Assert.AreEqual(1, kept.TopModule.Parts.Count, "with the edit that failed to be kept");
        }

        /// <summary>
        /// A keep that failed is tried again, never taken for written (Part 16d's sweep): the save's way clear again and no edit
        /// made since, BitSorter losing the focus -- or closing -- writes it, and the chip stops saying it could not. The failed
        /// keep was marked kept, so every keep after it found nothing to write, and the last edits went with the window.
        /// </summary>
        [UnityTest]
        public IEnumerator AKeepThatFailed_IsTriedAgain_OnceTheSaveCanBeWritten()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            string blocker = ProgressStore.DefaultPath + ".tmp";
            System.IO.Directory.CreateDirectory(blocker);
            try
            {
                Assert.IsTrue(workbench.TakeFromStrip("xor"));
                yield return ClickAt(workbench, new BoardPoint(4, -2));
                Assert.AreEqual(1, Top(workbench).Parts.Count, "sanity: placed");
                workbench.SendMessage("OnApplicationFocus", false, SendMessageOptions.DontRequireReceiver);   // kept at once, and failed
                workbench.Seek(workbench.Model.Time);   // the chip written again
                StringAssert.StartsWith("BitSorter could not save", workbench.ChipText, "sanity: the keep failed");
            }
            finally
            {
                System.IO.Directory.Delete(blocker, true);
            }

            workbench.SendMessage("OnApplicationFocus", false, SendMessageOptions.DontRequireReceiver);   // no edit since
            var store = new ProgressStore(ProgressStore.DefaultPath);
            store.Load();
            Assert.IsTrue(store.TryGetProject(WorkbenchSamples.MyCircuitKey, out Project kept, new System.Collections.Generic.List<string>()),
                "MY CIRCUIT written once the save can be");
            Assert.AreEqual(1, kept.TopModule.Parts.Count, "with the edit whose keep failed");

            workbench.Seek(workbench.Model.Time);
            StringAssert.DoesNotStartWith("BitSorter could not save", workbench.ChipText ?? "", "and the chip no longer says it could not");
            yield return null;
        }

        /// <summary>A document the rules refuse, as a save edited by hand may hold one: an AND gate of one input.</summary>
        private static Project Refused() => Project.New("broken") with
        {
            Modules = new[]
            {
                new Module
                {
                    Name = "broken", NextId = 2,
                    Parts = new Part[] { new GatePart { Id = 1, Name = "g1", Kind = BitSorter.Sim.GateKind.And, Inputs = 1 } },
                },
            },
        };

        /// <summary>
        /// A circuit that cannot open, opened from FILE: the one that was open keeps its own name, the one that cannot open is
        /// left in the save as it was, and the reference circuit is shown in its place, saying why. The new circuit's name was
        /// taken before its open threw, so the next keep wrote the old circuit over the one that could not open (save-4).
        /// </summary>
        [UnityTest]
        public IEnumerator ACircuitThatCannotOpen_OpenedFromFile_LeavesBothCircuitsAsTheyWere()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            Assert.IsTrue(workbench.TakeFromStrip("xor"));
            yield return ClickAt(workbench, new BoardPoint(4, -2));
            ProgressStore store = Find<ProgressTracker>().Store;
            string broken = Documents.KeyOf("broken");
            store.SetProject(broken, Refused());
            store.Save();

            workbench.OpenDocument(broken);
            yield return null;
            yield return null;
            Assert.AreEqual(1, workbench.Sample, "the reference circuit shown in its place");
            StringAssert.Contains("could not be opened", workbench.ChipText);

            workbench.ShowSample(0);   // where the SAMPLE chip goes back to
            yield return null;
            Assert.AreEqual(WorkbenchSamples.MyCircuitKey, workbench.DocumentKey);
            Assert.AreEqual(1, Top(workbench).Parts.Count, "MY CIRCUIT, as it was");
            Assert.IsTrue(workbench.TakeFromStrip("and"));
            yield return ClickAt(workbench, new BoardPoint(4, 2));
            workbench.SendMessage("OnApplicationFocus", false, SendMessageOptions.DontRequireReceiver);   // kept at once

            var saved = new ProgressStore(ProgressStore.DefaultPath);
            saved.Load();
            Assert.IsTrue(saved.TryGetProject(broken, out Project still, new System.Collections.Generic.List<string>()));
            Assert.AreEqual("broken", still.Top, "the circuit that could not open, as it was");
            Assert.IsTrue(saved.TryGetProject(WorkbenchSamples.MyCircuitKey, out Project mine, new System.Collections.Generic.List<string>()));
            Assert.AreEqual(2, mine.TopModule.Parts.Count, "and MY CIRCUIT's edits under its own name");
        }

        [UnityTest]
        public IEnumerator MyCircuit_IsKept_AndTheWorkbenchOpensOnItWhenItHasAnythingInIt()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();

            Assert.IsTrue(workbench.TakeFromStrip("xor"));
            yield return ClickAt(workbench, new BoardPoint(4, -2));
            Assert.AreEqual(1, Top(workbench).Parts.Count);

            // To the counter and back: MY CIRCUIT is what it was.
            workbench.ShowSample(3);
            yield return null;
            workbench.ShowSample(0);
            yield return null;
            Assert.AreEqual(1, Top(workbench).Parts.Count, "MY CIRCUIT was kept while another sample was shown");

            yield return Click(WorkbenchPanel.SettingsButton);
            Assert.IsTrue(Find<SettingsPanel>().IsShowing, "Settings, a page over the workbench (Part 15g)");
            yield return Click(SettingsPanel.BackButton);
            Assert.IsTrue(workbench.IsOpen, "back from it");
            Assert.AreEqual(0, workbench.Sample, "on MY CIRCUIT, as it was left");
            Assert.AreEqual(BitSorter.Sim.GateKind.Xor, ((GatePart)Top(workbench).Parts.Single()).Kind);
        }

        [UnityTest]
        public IEnumerator Space_PlaysAndPausesOnItsRelease_AndWithADragPansInstead()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;

            bool playing = workbench.Playing;
            yield return Tap(_keyboard.spaceKey);
            Assert.AreNotEqual(playing, workbench.Playing, "Space alone still plays or pauses");
            playing = workbench.Playing;

            // Space held, and a drag: the circuit moves with the pointer, and nothing plays or pauses.
            Vec2 point = workbench.Model.Layout.Size * 0.5f;
            Vector2 before = workbench.ScreenPointOf(point);
            Press(_keyboard.spaceKey);
            yield return null;
            Move(_mouse.position, before);
            yield return null;
            Press(_mouse.leftButton);
            yield return null;
            Move(_mouse.position, before + new Vector2(40f, -30f));
            yield return null;
            Release(_mouse.leftButton);
            yield return null;
            Release(_keyboard.spaceKey);
            yield return null;

            Vector2 after = workbench.ScreenPointOf(point);
            Assert.AreEqual(before.x + 40f, after.x, 2f, "Space and a drag pans the circuit");
            Assert.AreEqual(before.y - 30f, after.y, 2f);
            Assert.AreEqual(playing, workbench.Playing, "and its release, having panned, plays and pauses nothing");
            Assert.IsTrue(workbench.Editor.Selection.IsEmpty, "nor did the drag draw a box");
        }

        [UnityTest]
        public IEnumerator Escape_PutsThePartInHandDown_AndNeverLeavesTheWorkbench()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();

            Assert.IsTrue(workbench.TakeFromStrip("not"));
            yield return PointAt(workbench, new BoardPoint(3, -2));
            Assert.IsTrue(workbench.Overlay.Hand.HasValue, "the part in hand is drawn where a click would place it");

            yield return Tap(_keyboard.escapeKey);
            Assert.IsNull(workbench.Editor.InHand, "Escape put it down");
            Assert.IsTrue(workbench.IsOpen, "and left the workbench open");

            yield return Tap(_keyboard.escapeKey);
            Assert.IsTrue(workbench.IsOpen, "nor does a second: nothing is behind the workbench (Part 15a)");
        }

        /// <summary>
        /// Placing a port puts a row on the waveform, and the circuit stays where it was, so the next click lands where the
        /// pointer is. The stage was fitted to its height as it grew, so every port placed shrank the whole page by a
        /// row, the board under the pointer with it (the 10d browser smoke test); docked (Part 11b), the row goes into the
        /// waves and the circuit's window keeps its size.
        /// </summary>
        [UnityTest]
        public IEnumerator PlacingAPort_AddsARow_AndLeavesThePageWhereItWas()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.Pause();
            var under = new BoardPoint(6, -3);
            Vector2 before = workbench.ScreenPointOf(under);
            int rows = workbench.Model.RowCount;

            var ids = new System.Collections.Generic.List<int>();
            yield return Place(workbench, "input", new BoardPoint(1, -1), ids);
            yield return Place(workbench, "output", new BoardPoint(9, -1), ids);
            yield return UntilReplayed(workbench);

            Assert.AreEqual(rows + 2, workbench.Model.RowCount, "sanity: a row for each port");
            Vector2 after = workbench.ScreenPointOf(under);
            Assert.Less(Vector2.Distance(before, after), 0.5f, $"the board moved under the pointer, from {before} to {after}");
        }

        /// <summary>Where a part's pin is on the board, as the part stands now.</summary>
        private static BoardPoint PinOf(WorkbenchPanel workbench, int part, string pin)
        {
            Module top = Top(workbench);
            return PartGeometry.Placed(workbench.Session.Project, top.FindPart(part), top.Layout.PlacementOf(part)).Pins.Single(p => p.Pin == pin).At;
        }

        /// <summary>A point <paramref name="along"/> of the way along a wire, as it is drawn now.</summary>
        private static BoardPoint OnWireAt(WorkbenchPanel workbench, int wire, double along)
        {
            var points = WireGeometry.Wires(workbench.Session.Project, Top(workbench))[wire];
            return WireGeometry.PointAt(points, WireGeometry.Length(points) * along);
        }

        /// <summary>A part taken from the strip and placed with a click at <paramref name="at"/>; its id is the one the click selected.</summary>
        private IEnumerator Place(WorkbenchPanel workbench, string key, BoardPoint at, System.Collections.Generic.List<int> ids)
        {
            // Counted, not only selected: a click that places nothing leaves the last part placed selected, and a point off
            // the circuit's window once passed here placing nothing at all.
            int before = workbench.Session.Project.Find(workbench.Session.Module).Parts.Count;
            Assert.IsTrue(workbench.TakeFromStrip(key), key);
            yield return ClickAt(workbench, at);
            Assert.AreEqual(before + 1, workbench.Session.Project.Find(workbench.Session.Module).Parts.Count,
                $"the {key} was not placed at {at}: {workbench.Editor.Refusal}");
            Assert.AreEqual(1, workbench.Editor.Selection.Parts.Count, $"the {key} was not placed at {at}: {workbench.Editor.Refusal}");
            ids.Add(workbench.Editor.Selection.Parts.Single());
        }

        /// <summary>A row of the waveform by what it is labelled.</summary>
        private static int Row(WorkbenchPanel workbench, string label)
        {
            WaveList list = workbench.List;
            return Enumerable.Range(0, list.Lines.Count).Single(i => list.LabelOf(list.Lines[i]) == label);
        }

        /// <summary>What a row shows at <paramref name="time"/>, in binary.</summary>
        private static string ValueOf(WorkbenchPanel workbench, string label, double time)
        {
            SignalTrack track = workbench.Model.RowTrack(Row(workbench, label));
            int index = track.IndexAt(time);
            return index < 0 ? "none" : track[index].Value.Format(BitSorter.SystemVerilog.Radix.Binary);
        }

        /// <summary>Two clicks at a point of the screen, as close together as a double-click.</summary>
        private IEnumerator DoubleClick(Vector2 point)
        {
            Move(_mouse.position, point);
            yield return null;
            for (int click = 0; click < 2; click++)
            {
                Press(_mouse.leftButton);
                yield return null;
                Release(_mouse.leftButton);
                yield return null;
            }

            yield return null;
        }

        /// <summary>
        /// The plan's exit for Part 10b: a half adder built from nothing with the fixture's own mouse -- two inputs, an
        /// XOR and an AND, two outputs, wired by dragging pin to pin, the AND's inputs dragged onto the XOR's wires as
        /// taps -- then its inputs flipped from the session (the waves change no input since 5.1), and its sum and carry read there.
        /// </summary>
        [UnityTest]
        public IEnumerator AHalfAdder_BuiltFromNothingWithTheMouse_AddsOnTheWaveform()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.Pause();

            var ids = new System.Collections.Generic.List<int>();
            yield return Place(workbench, "input", new BoardPoint(1, -1), ids);
            yield return Place(workbench, "input", new BoardPoint(1, -4), ids);
            yield return Place(workbench, "xor", new BoardPoint(5, -1), ids);
            yield return Place(workbench, "and", new BoardPoint(5, -4), ids);
            yield return Place(workbench, "output", new BoardPoint(9, -1), ids);
            yield return Place(workbench, "output", new BoardPoint(9, -4), ids);
            int a = ids[0], b = ids[1], xor = ids[2], and = ids[3], sum = ids[4], carry = ids[5];

            // Pin to pin, a drag each.
            foreach ((int from, string fromPin, int to, string toPin) in new[] { (a, "out", xor, "a"), (b, "out", xor, "b"), (xor, "y", sum, "in"), (and, "y", carry, "in") })
            {
                int before = Top(workbench).Wires.Count;
                yield return Drag(workbench, PinOf(workbench, from, fromPin), PinOf(workbench, to, toPin));
                Assert.AreEqual(before + 1, Top(workbench).Wires.Count, $"no wire from {from}.{fromPin} to {to}.{toPin}: {workbench.Editor.Refusal}");
                Assert.IsFalse(workbench.Editor.Drafting, "made, and nothing left being drawn");
            }

            // The AND's inputs onto the XOR's: a tap each, where the drag let go.
            int aToXor = Top(workbench).Wires.Single(w => !w.From.IsTap && w.From.Pin.Part == a && !w.To.IsTap).Id;
            int bToXor = Top(workbench).Wires.Single(w => !w.From.IsTap && w.From.Pin.Part == b && !w.To.IsTap).Id;
            foreach ((string pin, int wire) in new[] { ("a", aToXor), ("b", bToXor) })
            {
                yield return Drag(workbench, PinOf(workbench, and, pin), OnWireAt(workbench, wire, 0.3));
                Assert.IsTrue(Top(workbench).Wires.Any(w => w.To.IsTap && w.To.TapOf == wire && w.From.Pin.Part == and && w.From.Pin.Pin == pin),
                    $"the AND's {pin} did not tap wire {wire}: {workbench.Editor.Refusal}");
            }

            Assert.AreEqual(6, Top(workbench).Wires.Count);
            Assert.IsEmpty(workbench.Session.Editor.Diagnostics.Where(d => d.IsError), "a half adder with no errors");

            // Flipped: a, then b, each over the whole run -- as INPUTS sets them since 5.1, when a double-click on an input's
            // wave stopped changing it.
            string nameA = Top(workbench).FindPart(a).Name, nameB = Top(workbench).FindPart(b).Name;
            string nameS = Top(workbench).FindPart(sum).Name, nameC = Top(workbench).FindPart(carry).Name;
            workbench.Session.Finish();
            yield return null;
            workbench.Seek(60.0);
            yield return null;
            Assert.AreEqual(("0", "0"), (ValueOf(workbench, nameS, 50), ValueOf(workbench, nameC, 50)), "0 + 0");

            Assert.IsTrue(workbench.Session.InvertInput(nameA, 30).Done, "a could not be flipped");
            workbench.Session.Finish();
            yield return null;
            Assert.AreEqual("1", ValueOf(workbench, nameA, 50), "a flipped");
            Assert.AreEqual(("1", "0"), (ValueOf(workbench, nameS, 50), ValueOf(workbench, nameC, 50)), "1 + 0");

            Assert.IsTrue(workbench.Session.InvertInput(nameB, 30).Done, "b could not be flipped");
            workbench.Session.Finish();
            yield return null;
            Assert.AreEqual(("0", "1"), (ValueOf(workbench, nameS, 50), ValueOf(workbench, nameC, 50)), "1 + 1: sum 0, carry 1");
        }

        /// <summary>A wire started with a click on a pin is drawn after the pointer, says why it may not end on another output, and Escape lets it go before the workbench.</summary>
        [UnityTest]
        public IEnumerator AWireStartedWithAClick_FollowsThePointer_AndEscapeLetsItGo_BeforeTheWorkbench()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            var ids = new System.Collections.Generic.List<int>();
            yield return Place(workbench, "not", new BoardPoint(4, -2), ids);
            yield return Place(workbench, "not", new BoardPoint(4, -5), ids);

            yield return ClickAt(workbench, PinOf(workbench, ids[0], "y"));
            Assert.IsTrue(workbench.Editor.Drafting, "a click on a pin starts a wire");
            yield return PointAt(workbench, new BoardPoint(7, -3));
            yield return null;
            Assert.IsNotNull(workbench.Overlay.Draft, "drawn after the pointer");
            Assert.IsNull(workbench.HoverSays, "over nothing, the chip is down");

            yield return PointAt(workbench, PinOf(workbench, ids[1], "y"));
            yield return null;
            Assert.IsTrue(workbench.Overlay.DraftRefused, "an output onto an output is drawn as an end it cannot take");
            StringAssert.Contains("both drive one wire", workbench.HoverSays, "and the chip says why, before the click");

            yield return Tap(_keyboard.escapeKey);
            Assert.IsFalse(workbench.Editor.Drafting, "Escape let the wire go");
            Assert.IsTrue(workbench.IsOpen, "and only that");
            Assert.IsEmpty(Top(workbench).Wires, "making nothing");
        }

        /// <summary>
        /// A lead on every pin (Part 15g): the pointer near enough to a pin to wire from it lights the pin's circle and the
        /// status line says to drag; while a wire is drawn, the pins it may end on show their circles -- the other NOT's input,
        /// and not the outputs, its own start among them.
        /// </summary>
        [UnityTest]
        public IEnumerator APin_LightsUnderThePointer_AndAWireBeingDrawn_ShowsWhereItMayEnd()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            var ids = new System.Collections.Generic.List<int>();
            yield return Place(workbench, "not", new BoardPoint(4, -2), ids);
            yield return Place(workbench, "not", new BoardPoint(4, -5), ids);
            yield return ClickAt(workbench, new BoardPoint(8, 0));   // nothing chosen, nothing in hand

            BoardPoint start = PinOf(workbench, ids[0], "y");
            yield return PointAt(workbench, start);
            yield return null;
            Assert.AreEqual(CanvasTargetKind.Pin, workbench.Editor.PinOver.Kind, "the pointer on a pin");
            Assert.AreEqual("y", workbench.Editor.PinOver.Pin);
            Assert.IsNotNull(workbench.Overlay.PinLit, "its circle lit");
            StringAssert.Contains("drag to wire", workbench.StatusText, "and the status line says what a press there does");

            yield return PointAt(workbench, new BoardPoint(8, 0));
            yield return null;
            Assert.IsNull(workbench.Overlay.PinLit, "off the pin, nothing lit");

            yield return ClickAt(workbench, start);
            Assert.IsTrue(workbench.Editor.Drafting, "sanity: a click on the pin starts a wire");
            yield return PointAt(workbench, new BoardPoint(7, -3));
            yield return null;
            Assert.IsNull(workbench.Overlay.PinLit, "nothing lit as a start while a wire is drawn");
            var ends = new System.Collections.Generic.List<BoardPoint>();
            foreach (Vec2 at in workbench.Overlay.PinEnds)
                ends.Add(workbench.Editor.ToBoard(at));
            bool Has(BoardPoint p) => ends.Exists(e => System.Math.Abs(e.X - p.X) + System.Math.Abs(e.Y - p.Y) < 1e-3);
            Assert.IsTrue(Has(PinOf(workbench, ids[1], "a")), "the other NOT's input shows where the wire may end");
            Assert.IsFalse(Has(start), "not the wire's own start");
            Assert.IsFalse(Has(PinOf(workbench, ids[1], "y")), "nor another output, which two drivers on one wire would refuse");

            yield return Tap(_keyboard.escapeKey);
        }

        /// <summary>
        /// The INPUTS table made again before every edit (the 15g-4 review): a cell committed and DEL pressed in one frame -- as
        /// a press on DEL that lets a typed cell go makes them -- both stand. DEL's edit was made on the table from before the
        /// cell's, and threw the cell's away.
        /// </summary>
        [UnityTest]
        public IEnumerator TwoEditsOfTheInputsTable_InOneFrame_BothStand()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(1);   // the reference
            yield return null;
            workbench.ShowInputs();
            yield return null;
            yield return null;
            int s = workbench.Inputs.Columns.ToList().FindIndex(c => c.Port == "s");
            long first = workbench.Inputs.Rows[0].Time, second = workbench.Inputs.Rows[1].Time;
            Assert.AreEqual("", workbench.Inputs.Rows[0].Cells[s], "sanity: s does not change at the first row");
            Assert.AreNotEqual("", workbench.Inputs.Rows[1].Cells[s], "sanity: and does at the second");

            workbench.SetInputCell(0, s, "1111");
            workbench.RemoveInputRow(1);   // in the same frame, before the table is drawn again
            Assert.AreEqual("1111", InputAt(workbench, "s", first), "the cell's edit stands");
            Assert.AreEqual("1111", InputAt(workbench, "s", second), "and the second row is gone: s holds the first row's value on");
            yield return null;
        }

        /// <summary>
        /// LOGIC (Part 15g): the full adder's truth table run and read, its carry written the textbook's way and SystemVerilog's;
        /// and the counter, which has registers, told why it has none.
        /// </summary>
        [UnityTest]
        public IEnumerator TheLogicTab_TablesTheFullAdder_AndSaysWhyACounterHasNone()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(2);   // the full adder
            yield return null;
            workbench.ShowLogic();
            yield return null;
            workbench.FinishLogic();
            yield return null;
            yield return null;

            Assert.IsNotNull(workbench.Logic, workbench.LogicSays);
            Assert.IsTrue(workbench.Logic.Done);
            Assert.AreEqual(8, workbench.Logic.Rows, "every combination of a, b and cin");
            UnityEngine.UIElements.Label carry = ShellPanel.Find<UnityEngine.UIElements.Label>(WorkbenchPanel.LogicExpressionName + "cout");
            Assert.IsNotNull(carry, "the carry's expression is drawn");
            StringAssert.Contains("cout = b cin + a cin + a b", carry.text);
            StringAssert.Contains("assign cout = (b & cin) | (a & cin) | (a & b);",
                ShellPanel.Find<UnityEngine.UIElements.Label>(WorkbenchPanel.LogicVerilogName + "cout").text);

            workbench.ShowSample(3);   // the counter
            yield return null;
            yield return null;
            Assert.IsNull(workbench.Logic);
            StringAssert.Contains("registers", workbench.LogicSays, "and a circuit with registers is told why there is no table");
            UnityEngine.UIElements.Label whyNot = ShellPanel.Find<UnityEngine.UIElements.Label>(WorkbenchPanel.LogicWhyNotName);
            Assert.IsNotNull(whyNot, "in the tab's body, where it is read (Part 15h)");
            StringAssert.Contains("registers", whyNot.text);
            Assert.AreEqual("", ShellPanel.Find<UnityEngine.UIElements.Label>(WorkbenchPanel.LogicSaysName).text, "and not in the header too");
        }

        /// <summary>
        /// LOGIC keeps its table through an edit that leaves the design as it was: an input's steps changed, here. The 15g-5 review
        /// found it ran every combination again, and minimized every output again, on any edit at all.
        /// </summary>
        [UnityTest]
        public IEnumerator TheLogicTab_KeepsItsTable_ThroughAnEditThatLeavesTheDesign()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(2);   // the full adder
            yield return null;
            workbench.ShowLogic();
            yield return null;
            workbench.FinishLogic();
            yield return null;
            LogicTable table = workbench.Logic;
            Assert.IsNotNull(table, workbench.LogicSays);

            Assert.IsTrue(workbench.Session.SetInput("a", 0, 5, LogicVec.FromBinary("1")).Done, "sanity: the edit made");
            yield return null;
            yield return null;
            Assert.AreSame(table, workbench.Logic, "the same table, not run again");
        }

        /// <summary>
        /// LOGIC's expressions scroll no further than they reach: the full adder's two fit, so the wheel leaves them where they
        /// are. The 15g-5 review found no end to the scroll, and a few notches left the pane blank.
        /// </summary>
        [UnityTest]
        public IEnumerator TheLogicTabsExpressions_ScrollNoFurtherThanTheyReach()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(2);   // the full adder
            yield return null;
            workbench.ShowLogic();
            yield return null;
            workbench.FinishLogic();
            yield return null;
            yield return null;

            UnityEngine.UIElements.Label carry = ShellPanel.Find<UnityEngine.UIElements.Label>(WorkbenchPanel.LogicExpressionName + "cout");
            Assert.IsNotNull(carry, "sanity: the carry's expression drawn");
            float top = carry.worldBound.yMin;
            Vector2 over = carry.worldBound.center;
            UnityEngine.UIElements.VisualElement list = carry.parent;
            for (int i = 0; i < 10; i++)
            {
                Wheel(list, over, 3f);
                yield return null;
            }
            yield return null;
            carry = ShellPanel.Find<UnityEngine.UIElements.Label>(WorkbenchPanel.LogicExpressionName + "cout");
            Assert.AreEqual(top, carry.worldBound.yMin, 0.5f, "everything fits, so nothing scrolls");
        }

        /// <summary>
        /// An expression the minimizer could not prove the smallest says so. A lookup of eight inputs with no pattern to it is cut
        /// short; the 15g-5 review found it called "a minimal sum of products" all the same.
        /// </summary>
        [UnityTest]
        public IEnumerator AnExpressionNotProvenTheSmallest_SaysSo()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.Import(new[] { new SourceFile("lookup.sv",
                "module lookup(input logic [7:0] a, output logic y);\n" +
                "    localparam logic [255:0] T = 256'hb26d3d1274b1832c26fbbc9781b79e128ed0c861fa30917cbd97b21055ad85d2;\n" +
                "    assign y = T[a];\n" +
                "endmodule\n") });
            yield return null;
            workbench.ShowLogic();
            yield return null;
            workbench.FinishLogic();
            yield return null;
            yield return null;

            Assert.IsNotNull(workbench.Logic, workbench.LogicSays);
            Assert.AreEqual(256, workbench.Logic.Rows);
            UnityEngine.UIElements.Label y = ShellPanel.Find<UnityEngine.UIElements.Label>(WorkbenchPanel.LogicExpressionName + "y");
            Assert.IsNotNull(y, "sanity: y's expression drawn");
            StringAssert.Contains("not proven", y.text.Replace("\n", " "), "its rows read as one line");
        }

        /// <summary>
        /// The drawing of code edited, through the workbench's own controls (Part 15h-4g, asked 2026-10-29): an import, locked,
        /// unlocked with the padlock; its mux selected and deleted with Delete; the question asked by the pointer and answered;
        /// the code written again without it, its comment kept; and Ctrl+Z bringing the code back to the character.
        /// </summary>
        [UnityTest]
        public IEnumerator AnEditOfTheDrawingOfCode_AsksFirst_IsWrittenIntoTheCode_AndCtrlZBringsItBack()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            const string pick =
                "// A chooser, written for this test.\n" +
                "module pick (input logic [1:0] a, b, input logic s, output logic [1:0] y);\n" +
                "    always_comb y = s ? b : a;   // a process, so the importer keeps it written code\n" +
                "endmodule\n";
            workbench.Import(new[] { new SourceFile("pick.sv", pick) });
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            Assert.IsTrue(workbench.Session.ShowsDrawingOfCode, "sanity: the drawing");
            Assert.IsTrue(workbench.Session.Locked, "sanity: an import opens locked");
            yield return Click(WorkbenchPanel.LockButtonName);
            Assert.IsFalse(workbench.Session.Locked);
            string before = workbench.Session.Project.Find("pick").Source;

            MuxPart mux = workbench.Session.DrawnModule.Parts.OfType<MuxPart>().Single();
            PartOutline box = PartGeometry.Placed(workbench.Session.DrawnProject, mux, workbench.Session.DrawnModule.Layout.PlacementOf(mux.Id));
            yield return ClickAt(workbench, new BoardPoint((box.Left + box.Right) / 2, (box.Bottom + box.Top) / 2));
            Assert.IsTrue(workbench.Editor.Selection.Parts.Contains(mux.Id), "the mux selected on the drawing");
            yield return Tap(_keyboard.deleteKey);
            yield return null;
            Assert.IsTrue(workbench.Ask.IsOpen, "the first edit asks");
            Assert.AreEqual(WorkbenchSession.RewriteQuestion, workbench.Ask.Question);
            Assert.AreEqual(before, workbench.Session.Project.Find("pick").Source, "nothing written before the answer");

            yield return Click(AskMenu.YesItem);
            workbench.Session.Finish();
            yield return null;
            string after = workbench.Session.Project.Find("pick").Source;
            StringAssert.StartsWith("// A chooser, written for this test.", after, "its comment kept");
            StringAssert.DoesNotContain("?", after, "the mux gone from the code");
            Assert.IsTrue(workbench.Session.ShowsDrawingOfCode, "drawn again from it");
            Assert.IsFalse(workbench.Session.DrawnModule.Parts.OfType<MuxPart>().Any());
            Assert.AreEqual(WorkbenchPanel.RewrittenNotice, workbench.ChipText);

            yield return Chord(_keyboard.zKey);
            workbench.Session.Finish();
            yield return null;
            Assert.AreEqual(before, workbench.Session.Project.Find("pick").Source, "Ctrl+Z: the code as it was");
            Assert.AreEqual(1, workbench.Session.DrawnModule.Parts.OfType<MuxPart>().Count(), "and its mux drawn again");
        }

        /// <summary>
        /// The question asked by an edit of a block's drawing of code goes down with the edit it waits on (the review of the 16d
        /// sweep's fixes): Alt+Up, which the workbench takes with the question up, steps out of the block and drops the edit, and
        /// the question stayed up -- its EDIT THE DRAWING then said the drawing's refusal, of an edit there no longer was.
        /// </summary>
        [UnityTest]
        public IEnumerator TheQuestion_GoesDownWithTheEdit_WhenAltUpStepsOutOfTheBlock()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            const string code =
                "// A chooser and a block round it, written for this test.\n" +
                "module pick (input logic [1:0] a, b, input logic s, output logic [1:0] y);\n" +
                "    always_comb y = s ? b : a;   // a process, so the importer keeps it written code\n" +
                "endmodule\n" +
                "\n" +
                "module wrap (input logic [1:0] a, b, input logic s, output logic [1:0] y);\n" +
                "    pick p1 (.a(a), .b(b), .s(s), .y(y));\n" +
                "endmodule\n";
            workbench.Import(new[] { new SourceFile("wrap.sv", code) });
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            if (workbench.Session.Locked)
                yield return Click(WorkbenchPanel.LockButtonName);
            Assert.IsFalse(workbench.Session.Locked, "sanity: unlocked");
            Assert.AreEqual("wrap", workbench.Session.Module, "sanity: the block's module on top");

            BlockPart p1 = workbench.Session.DrawnModule.Parts.OfType<BlockPart>().Single();
            Assert.IsTrue(workbench.StepInto(p1.Id));
            workbench.Session.Finish();
            yield return null;
            Assert.AreEqual("pick", workbench.Session.Module, "sanity: inside p1");
            Assert.IsTrue(workbench.Session.ShowsDrawingOfCode, "sanity: the drawing of its code");

            MuxPart mux = workbench.Session.DrawnModule.Parts.OfType<MuxPart>().Single();
            PartOutline box = PartGeometry.Placed(workbench.Session.DrawnProject, mux, workbench.Session.DrawnModule.Layout.PlacementOf(mux.Id));
            yield return ClickAt(workbench, new BoardPoint((box.Left + box.Right) / 2, (box.Bottom + box.Top) / 2));
            Assert.IsTrue(workbench.Editor.Selection.Parts.Contains(mux.Id), "sanity: the mux selected");
            yield return Tap(_keyboard.deleteKey);
            yield return null;
            Assert.IsTrue(workbench.Ask.IsOpen, "sanity: the first edit asks");
            Assert.AreEqual(WorkbenchSession.RewriteQuestion, workbench.Ask.Question);

            Press(_keyboard.leftAltKey);
            yield return null;
            yield return Tap(_keyboard.upArrowKey);
            Release(_keyboard.leftAltKey);
            yield return null;
            Assert.IsEmpty(workbench.SteppedPath, "sanity: Alt+Up stepped out, the question up");
            Assert.IsFalse(workbench.Session.AsksToRewrite, "sanity: the edit it waited on dropped");
            Assert.IsFalse(workbench.Ask.IsOpen, "and the question gone with it");
        }

        /// <summary>Whether every wire on <paramref name="part"/> meets the pin it is on, as the session routes the circuit.</summary>
        private static void WiresMeetThePinsOf(WorkbenchPanel workbench, Project project, Module module, int part, string when)
        {
            PartOutline placed = PartGeometry.Placed(project, module.FindPart(part), module.Layout.PlacementOf(part));
            System.Collections.Generic.IReadOnlyDictionary<int, System.Collections.Generic.IReadOnlyList<BoardPoint>> routes =
                workbench.Session.RoutesOf(project, module);
            int met = 0;
            foreach (Wire wire in module.Wires)
                foreach ((Endpoint end, bool first) in new[] { (wire.From, true), (wire.To, false) })
                    if (!end.IsTap && end.Pin.Part == part)
                    {
                        BoardPoint pin = placed.Pins.Single(p => p.Pin == end.Pin.Pin).At;
                        System.Collections.Generic.IReadOnlyList<BoardPoint> route = routes[wire.Id];
                        BoardPoint at = first ? route[0] : route[route.Count - 1];
                        Assert.AreEqual(pin.X, at.X, 1e-9, $"{when}: {end.Pin.Pin}'s wire meets its pin");
                        Assert.AreEqual(pin.Y, at.Y, 1e-9, $"{when}: {end.Pin.Pin}'s wire meets its pin");
                        met++;
                    }
            Assert.Greater(met, 0, $"sanity, {when}: it has wires");
        }

        private static BoardPoint HandleOf(WorkbenchPanel workbench, Part part, int handle) =>
            BlockResize.At(PartGeometry.Placed(workbench.Session.DrawnProject, part, workbench.Session.DrawnModule.Layout.PlacementOf(part.Id)),
                handle, CanvasEditor.SelectedRoom);

        /// <summary>
        /// A block resized by its handles through the workbench's own pointer (Part 16, asked 2026-11-02): the full adder's h1
        /// clicked, its right handle dragged two cells out and its bottom one a cell down -- a step each, its wires meeting its
        /// pins after each, the status line saying what a handle does -- and Ctrl+Z twice putting it back; then the pipelined
        /// processor's data memory, in the drawing of its code, made three cells taller the same way and kept with its module.
        /// </summary>
        [UnityTest]
        public IEnumerator ABlock_IsResizedByItsHandles_ItsWiresFollow_AndCtrlZPutsItBack()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(2);   // the full adder
            yield return null;
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;

            int h1 = Top(workbench).FindPart("h1").Id;
            Placement start = Top(workbench).Layout.PlacementOf(h1);
            yield return ClickAt(workbench, start.Position);
            CollectionAssert.AreEqual(new[] { h1 }, workbench.Editor.Selection.Parts.ToArray(), "h1 selected");
            Assert.AreEqual(h1, workbench.Editor.HandledPart, "its handles up");

            BoardPoint right = HandleOf(workbench, Top(workbench).FindPart(h1), 3);
            yield return PointAt(workbench, right);
            yield return null;
            Assert.AreEqual(KeyMap.StatusFor(PointerArea.Handle), workbench.StatusText, "the status line says what a handle does");
            yield return Drag(workbench, right, new BoardPoint(right.X + 2, right.Y));
            workbench.Session.Finish();
            yield return null;
            Placement wider = Top(workbench).Layout.PlacementOf(h1);
            Assert.AreEqual(5.0, wider.Width, 1e-9, "two cells wider");
            Assert.AreEqual(start.Position.X + 1, wider.Position.X, 1e-9, "its left side where it was");
            WiresMeetThePinsOf(workbench, workbench.Session.Project, Top(workbench), h1, "wider");

            BoardPoint bottom = HandleOf(workbench, Top(workbench).FindPart(h1), 5);
            yield return Drag(workbench, bottom, new BoardPoint(bottom.X, bottom.Y - 1));
            workbench.Session.Finish();
            yield return null;
            Placement taller = Top(workbench).Layout.PlacementOf(h1);
            Assert.AreEqual(PartGeometry.NaturalSize(workbench.Session.Project, Top(workbench).FindPart(h1)).Height + 1, taller.Height, 1e-9, "a cell taller");
            Assert.AreEqual(5.0, taller.Width, 1e-9);
            WiresMeetThePinsOf(workbench, workbench.Session.Project, Top(workbench), h1, "taller");

            yield return Chord(_keyboard.zKey);
            yield return Chord(_keyboard.zKey);
            workbench.Session.Finish();
            yield return null;
            Assert.AreEqual(start, Top(workbench).Layout.PlacementOf(h1), "Ctrl+Z twice: as it was");

            // The pipelined processor's data memory, in the drawing of its code: kept with its module, by its key.
            int index = -1;
            for (int i = 0; i < WorkbenchSamples.Chip.Count; i++)
                if (WorkbenchSamples.Chip[i].Name == "Pipelined RISC-V")
                    index = i;
            workbench.ShowSample(index);
            yield return null;
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            Assert.IsTrue(workbench.Session.ShowsDrawingOfCode, "sanity: the drawing of its code");
            Part dmem = workbench.Session.DrawnModule.FindPart("dmem");
            Assert.IsNotNull(dmem, "sanity: the data memory is drawn");
            workbench.FitView();
            yield return null;
            double natural = PartGeometry.NaturalSize(workbench.Session.DrawnProject, dmem).Height;
            Placement dmemWas = workbench.Session.DrawnModule.Layout.PlacementOf(dmem.Id);
            yield return ClickAt(workbench, dmemWas.Position);
            Assert.AreEqual(dmem.Id, workbench.Editor.HandledPart, "the data memory selected, its handles up");
            BoardPoint foot = HandleOf(workbench, dmem, 5);
            yield return Drag(workbench, foot, new BoardPoint(foot.X, foot.Y - 3));
            workbench.Session.Finish();
            yield return null;

            Module pcpu = workbench.Session.Project.Find(workbench.Session.Module);
            Assert.IsTrue(pcpu.Arrangement.TryGetValue("inst:dmem", out Placement kept), "kept with its module, by its key");
            Assert.AreEqual(natural + 3, kept.Height, 1e-9, "three cells taller");
            dmem = workbench.Session.DrawnModule.FindPart("dmem");
            Assert.AreEqual(natural + 3, workbench.Session.DrawnModule.Layout.PlacementOf(dmem.Id).Height, 1e-9, "drawn so");
        }

        /// <summary>
        /// The drawing of code arranged by hand through the workbench's own controls (Part 15h-4f): an import unlocked, its mux
        /// dragged three cells right and kept there, the code untouched; TIDY up and pressed, laying it out by itself again;
        /// and Ctrl+Z putting the mux back where it was dragged.
        /// </summary>
        [UnityTest]
        public IEnumerator APartOfTheDrawingOfCode_DraggedByHand_StaysThere_AndTidyLaysItOutAgain()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            const string pick =
                "module pick (input logic [1:0] a, b, input logic s, output logic [1:0] y);\n" +
                "    always_comb y = s ? b : a;   // a process, so the importer keeps it written code\n" +
                "endmodule\n";
            workbench.Import(new[] { new SourceFile("pick.sv", pick) });
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            yield return Click(WorkbenchPanel.LockButtonName);
            Assert.IsFalse(workbench.Session.Locked);
            Assert.IsFalse(workbench.TidySwitch.gameObject.activeSelf, "no TIDY with nothing put by hand");

            MuxPart mux = workbench.Session.DrawnModule.Parts.OfType<MuxPart>().Single();
            Placement was = workbench.Session.DrawnModule.Layout.PlacementOf(mux.Id);
            PartOutline box = PartGeometry.Placed(workbench.Session.DrawnProject, mux, was);
            var middle = new BoardPoint((box.Left + box.Right) / 2, (box.Bottom + box.Top) / 2);
            yield return Drag(workbench, middle, new BoardPoint(middle.X + 3, middle.Y));
            workbench.Session.Finish();
            yield return null;
            Assert.AreEqual(1, workbench.Session.Project.Find("pick").Arrangement.Count, "kept with the module");
            Assert.AreEqual(pick, workbench.Session.Project.Find("pick").Source, "the code untouched");
            mux = workbench.Session.DrawnModule.Parts.OfType<MuxPart>().Single();
            Placement moved = workbench.Session.DrawnModule.Layout.PlacementOf(mux.Id);
            Assert.AreEqual(was.Position.X + 3, moved.Position.X, 1e-9, "drawn again where it was put");
            yield return null;
            Assert.IsTrue(workbench.TidySwitch.gameObject.activeSelf, "TIDY up");

            yield return Click(WorkbenchPanel.TidySwitchName);
            workbench.Session.Finish();
            yield return null;
            Assert.AreEqual(0, workbench.Session.Project.Find("pick").Arrangement.Count, "TIDY: laid out by itself again");
            mux = workbench.Session.DrawnModule.Parts.OfType<MuxPart>().Single();
            Assert.AreEqual(was, workbench.Session.DrawnModule.Layout.PlacementOf(mux.Id));

            yield return Chord(_keyboard.zKey);
            workbench.Session.Finish();
            yield return null;
            mux = workbench.Session.DrawnModule.Parts.OfType<MuxPart>().Single();
            Assert.AreEqual(moved, workbench.Session.DrawnModule.Layout.PlacementOf(mux.Id), "Ctrl+Z: where it was dragged");
        }

        /// <summary>
        /// Written code shown as the drawing of what it builds (Part 15h-4), through the workbench's own controls: DRAWING over a
        /// written full adder's code, GATES beside it saying BOXES while its gates are drawn, a drag on the drawing refused as it
        /// begins with the chip saying why, and a double-click on one of the half adders its code makes stepping inside it.
        /// </summary>
        [UnityTest]
        public IEnumerator TheDrawingOfCode_IsTurnedTo_OpenedIntoGates_AndAnInstanceInItSteppedIntoWithADoubleClick()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.Import(new[]
            {
                new SourceFile("ha.sv",
                    "module ha (input logic a, b, output logic s, c);\n" +
                    "    assign s = a ^ b;\n" +
                    "    assign c = a & b;\n" +
                    "endmodule\n"),
                new SourceFile("fa.sv",
                    "module fa (input logic a, b, cin, output logic s, cout);\n" +
                    "    logic s1, c1, c2;\n" +
                    "    ha h1 (.a(a), .b(b), .s(s1), .c(c1));\n" +
                    "    ha h2 (.a(s1), .b(cin), .s(s), .c(c2));\n" +
                    "    always_comb cout = c1 | c2;\n" +   // a process, so the importer keeps it written code
                    "endmodule\n"),
            });
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            Assert.AreEqual("fa", workbench.Session.Module, "sanity: the full adder the top");
            Assert.IsTrue(workbench.Session.ShowsDrawingOfCode, "a written top opens as its drawing (Part 15h-4d)");
            Assert.IsTrue(workbench.GatesSwitch.gameObject.activeSelf, "GATES beside it");

            yield return Click(WorkbenchPanel.DrawingSwitchName);
            workbench.Session.Finish();
            yield return null;
            Assert.IsTrue(workbench.Session.ShowsCode, "CODE: its code");
            Assert.IsTrue(workbench.DrawingSwitch.gameObject.activeSelf, "DRAWING over the code");
            Assert.IsFalse(workbench.GatesSwitch.gameObject.activeSelf, "GATES only over a drawing");

            yield return Click(WorkbenchPanel.DrawingSwitchName);
            workbench.Session.Finish();
            yield return null;
            Assert.IsTrue(workbench.Session.ShowsDrawingOfCode, "and DRAWING back");
            Module drawing = workbench.Session.DrawnModule;
            Assert.AreEqual(2, drawing.Parts.OfType<BlockPart>().Count(), "h1 and h2");

            yield return Click(WorkbenchPanel.GatesSwitchName);
            workbench.Session.Finish();
            yield return null;
            Assert.IsTrue(workbench.Session.ShowsGatesOfCode);
            Assert.AreEqual(1, workbench.Session.GatesOpened, "c1 | c2, an OR gate");
            Assert.AreEqual(WorkbenchPanel.BoxesCaption, workbench.GatesSwitch.GetComponentInChildren<TMP_Text>().text);
            yield return Click(WorkbenchPanel.GatesSwitchName);
            workbench.Session.Finish();
            yield return null;
            Assert.IsFalse(workbench.Session.ShowsGatesOfCode);
            Assert.AreEqual(WorkbenchPanel.GatesCaption, workbench.GatesSwitch.GetComponentInChildren<TMP_Text>().text);

            drawing = workbench.Session.DrawnModule;
            BlockPart h1 = drawing.Parts.OfType<BlockPart>().Single(b => b.Name == "h1");
            Placement was = drawing.Layout.PlacementOf(h1.Id);
            PartOutline box = PartGeometry.Placed(workbench.Session.DrawnProject, h1, was);
            var middle = new BoardPoint((box.Left + box.Right) / 2, (box.Bottom + box.Top) / 2);
            yield return Drag(workbench, middle, new BoardPoint(middle.X + 3, middle.Y));
            Assert.AreEqual(was.Position, workbench.Session.DrawnModule.Layout.PlacementOf(h1.Id).Position, "nothing moved");
            Assert.AreEqual(WorkbenchSession.LockedRefusal, workbench.ChipText, "and the chip says why: an import opens locked");
            yield return ClickAt(workbench, middle);
            Assert.IsTrue(workbench.Editor.Selection.Parts.Contains(h1.Id), "a click selects h1 on the drawing");
            Assert.AreNotEqual("One thing at a time is inspected: click one alone to see it here.", workbench.InspectorSays,
                "and the inspector shows it, one thing selected (Part 15h-4g)");

            // Longer than a double-click lasts, so the click above is not half of the one below.
            for (int frame = 0; frame < 60; frame++)
                yield return null;
            yield return DoubleClick(workbench.ScreenPointOf(middle));
            workbench.Session.Finish();
            yield return null;
            CollectionAssert.AreEqual(new[] { "h1" }, workbench.Session.Path.ToArray(), "inside h1");
            Assert.AreEqual("ha", workbench.Session.Module);
        }

        /// <summary>The wheel turned over <paramref name="element"/> at <paramref name="at"/>, as UI Toolkit hands it on.</summary>
        private static void Wheel(UnityEngine.UIElements.VisualElement element, Vector2 at, float delta)
        {
            using (var wheel = new UnityEngine.UIElements.WheelEvent { delta = new Vector2(0f, delta), position = at })
            {
                wheel.target = element;
                element.SendEvent(wheel);
            }
        }

        /// <summary>
        /// STATES (Part 15g): the counter's eight states found by running it, each one on to the next, drawn and tabled; and the
        /// full adder, which has no registers, told why it has none.
        /// </summary>
        [UnityTest]
        public IEnumerator TheStatesTab_DrawsTheCountersEightStates_AndSaysWhyAnAdderHasNone()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(3);   // the counter
            yield return null;
            workbench.ShowStates();
            yield return null;
            workbench.FinishStates();
            yield return null;
            yield return null;

            Assert.IsNotNull(workbench.StateMachine, workbench.StatesSays);
            Assert.AreEqual(8, workbench.StateMachine.States.Count, workbench.StatesSays);
            StringAssert.Contains("Moore", workbench.StatesSays);
            UnityEngine.UIElements.Label first = ShellPanel.Find<UnityEngine.UIElements.Label>(WorkbenchPanel.StatesNextName + "0 0");
            Assert.IsNotNull(first, "the start's row is tabled");
            Assert.AreEqual("001", first.text, "000 counts on to 001");
            StateDiagramView drawn = ShellPanel.Find<StateDiagramView>(WorkbenchPanel.StatesDiagramName);
            Assert.IsNotNull(drawn, "and drawn");
            Assert.AreEqual(8, drawn.Centres.Count);
            for (int i = 0; i < 8; i++)
                Assert.Greater(Vector2.Distance(drawn.Centres[i], drawn.Centres[(i + 1) % 8]), 2f * drawn.Radius, "no state over its neighbour");

            // An input's steps edited leave the design as it was, and the machine with it: nothing is run again.
            StateMachine found = workbench.StateMachine;
            Assert.IsTrue(workbench.Session.SetInput("rst", 0, 5, LogicVec.FromBinary("1")).Done, "sanity: the edit made");
            yield return null;
            yield return null;
            Assert.AreSame(found, workbench.StateMachine, "the same machine, not found again");

            // Two states side by side, apart.
            workbench.Import(new[] { new SourceFile("late.sv",
                "module late(input logic clk, input logic rst, input logic in, output logic q);\n" +
                "    always_ff @(posedge clk) if (rst) q <= 1'b0; else q <= in;\n" +
                "endmodule\n") });
            yield return null;
            workbench.FinishStates();
            yield return null;
            yield return null;
            Assert.AreEqual(2, workbench.StateMachine?.States.Count ?? 0, workbench.StatesSays);
            drawn = ShellPanel.Find<StateDiagramView>(WorkbenchPanel.StatesDiagramName);
            Assert.Less(drawn.Centres[0].x, drawn.Centres[1].x, "the start on the left");
            Assert.Greater(Vector2.Distance(drawn.Centres[0], drawn.Centres[1]), 2f * drawn.Radius);

            workbench.ShowSample(2);   // the full adder
            yield return null;
            yield return null;
            Assert.IsNull(workbench.StateMachine);
            StringAssert.Contains("registers", workbench.StatesSays, "a circuit without registers is told why there is no diagram");
            UnityEngine.UIElements.Label whyNot = ShellPanel.Find<UnityEngine.UIElements.Label>(WorkbenchPanel.StatesWhyNotName);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.Flex, whyNot.resolvedStyle.display, "in the tab's body, where it is read (Part 15h)");
            StringAssert.Contains("registers", whyNot.text);
            StringAssert.Contains("LOGIC tables it", whyNot.text, "the full adder's three inputs LOGIC can table");
            Assert.AreEqual("", ShellPanel.Find<UnityEngine.UIElements.Label>(WorkbenchPanel.StatesSaysName).text, "and not in the header too");
        }

        /// <summary>An input's value at a moment, in binary, as the stimulus gives it.</summary>
        private static string InputAt(WorkbenchPanel workbench, string port, long time) =>
            StimulusEdits.ValueAt(workbench.Session.Project.Stimulus, port, time)?.Format(Radix.Binary);

        /// <summary>
        /// CHECK pressed with an exercise's brief up checks at once, as the brief goes: the first press only closed it, and a new
        /// student pressed CHECK and saw nothing checked. GOAL's own press puts the brief up and takes it down.
        /// </summary>
        [UnityTest]
        public IEnumerator CheckPressedUnderTheBrief_Checks()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.OpenExercise("half-adder");
            for (int frame = 0; frame < 10 && !workbench.ExerciseCard.IsOpen; frame++)
                yield return null;
            yield return null;
            Assert.IsTrue(workbench.ExerciseCard.IsOpen, "sanity: its brief is up");

            Vector2 At(string name) => ShellPanel.ScreenPointOf(ShellPanel.Find<UnityEngine.UIElements.VisualElement>(name));
            yield return ClickAtScreen(At(ExerciseCard.GoalName));
            Assert.IsTrue(workbench.ExerciseCard.IsOpen, "a press on the brief is the brief's");
            yield return ClickAtScreen(At(WorkbenchPanel.GoalButton));
            Assert.IsFalse(workbench.ExerciseCard.IsOpen, "GOAL takes it down");
            yield return ClickAtScreen(At(WorkbenchPanel.GoalButton));
            Assert.IsTrue(workbench.ExerciseCard.IsOpen, "and puts it up");

            Assert.IsNull(workbench.LastGrade, "sanity: nothing checked yet");
            yield return ClickAtScreen(At(WorkbenchPanel.CheckButton));
            Assert.IsNotNull(workbench.LastGrade, "one press checks");
            Assert.IsFalse(workbench.ExerciseCard.IsOpen, "and the brief is gone");
        }

        /// <summary>The start page's NEW CIRCUIT asks the name under itself, with a CREATE to press: it was asked under FILE, across the window, for Enter alone.</summary>
        [UnityTest]
        public IEnumerator NewCircuit_OnTheStartPage_AsksItsNameThere_AndCreateMakesIt()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowHome();
            yield return null;
            yield return null;
            var button = ShellPanel.Find<UnityEngine.UIElements.VisualElement>(WorkbenchPanel.StartNewItem);
            yield return ClickAtScreen(ShellPanel.ScreenPointOf(button));
            yield return null;
            Rect pressed = ShellPanel.ScreenRectOf(button), field = ShellPanel.ScreenRectOf(workbench.CircuitNameField.Field);
            Assert.IsTrue(workbench.CircuitNameField.IsOpen);
            Assert.Less(Mathf.Abs(field.xMin - pressed.xMin), pressed.width, "beside the button pressed");
            Assert.Less(field.yMax, pressed.yMin, "and under it");

            yield return ClickAtScreen(ShellPanel.ScreenPointOf(ShellPanel.Find<UnityEngine.UIElements.VisualElement>(
                WaveRenameField.CircuitNameName + WaveRenameField.DoesSuffix)));
            yield return null;
            Assert.IsFalse(workbench.StartPageShowing);
            Assert.AreEqual(Documents.KeyOf("circuit1"), workbench.DocumentKey, "the name offered, taken");
        }

        /// <summary>
        /// An input selected on the circuit is set beside it, 0 or 1, and the circuit answers at the moment shown; a bus is typed;
        /// a gate, and an exercise's input, have no such control.
        /// </summary>
        [UnityTest]
        public IEnumerator AnInputSelected_IsSetBesideTheCircuit()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(1);   // the reference: a, b, s[3:0], d and en
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            workbench.Seek(0.0);
            yield return null;
            Module top = workbench.Session.Project.TopModule;
            CanvasTarget Input(string name) => new CanvasTarget(CanvasTargetKind.Part, part: top.Parts.First(p => p.Name == name).Id);

            workbench.Editor.Selection.Pick(Input("a"), extend: false, toggle: false);
            yield return null;
            yield return null;
            Assert.IsNotNull(workbench.InputSetting, "a can be set");
            string to = workbench.InputSetting.Is(true) ? "0" : "1";
            ShellPanel.Submit(ShellPanel.Find<UnityEngine.UIElements.Button>(to == "1" ? WorkbenchPanel.InputOneName : WorkbenchPanel.InputZeroName));
            yield return null;
            yield return null;
            Assert.AreEqual(to, InputAt(workbench, "a", 0));
            Assert.IsTrue(workbench.InputSetting.Is(to == "1"), "and the control says so");

            workbench.Editor.Selection.Pick(Input("s"), extend: false, toggle: false);
            yield return null;
            yield return null;
            UnityEngine.UIElements.TextField typed = ShellPanel.Find<UnityEngine.UIElements.TextField>(WorkbenchPanel.InputValueName);
            Assert.IsNotNull(typed, "a bus is typed");
            workbench.SetSelectedInput("9");
            yield return null;
            Assert.AreEqual("1001", InputAt(workbench, "s", 0));
            workbench.SetSelectedInput("8'd77");
            Assert.AreEqual("1001", InputAt(workbench, "s", 0), "a value too wide changes nothing");
            Assert.IsNotEmpty(workbench.ChipText, "and is said");

            workbench.OpenExercise("half-adder");
            yield return null;
            workbench.ExerciseCard.Close();
            top = workbench.Session.Project.TopModule;
            workbench.Editor.Selection.Pick(Input("a"), extend: false, toggle: false);
            yield return null;
            yield return null;
            Assert.IsNull(workbench.InputSetting, "an exercise's test gives its inputs their values");
        }

        /// <summary>
        /// The INPUTS tab (Part 15g): a bus value typed into its cell in hex, ALL COMBINATIONS of two inputs chosen by their
        /// columns' names, Ctrl+Z taking that back in one step -- and in an exercise, the table refusing an edit in the
        /// document's words, as SET does.
        /// </summary>
        [UnityTest]
        public IEnumerator TheInputsTab_TakesABusValueTyped_AndAllCombinations_AndUndo_AndRefusesInAnExercise()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(1);   // the reference, the chip's first sample: a, b, s[3:0], d and en
            yield return null;
            workbench.ShowInputs();
            yield return null;
            yield return null;
            Assert.IsNotNull(workbench.Inputs, "sanity: the table, made as its tab came up");
            Assert.IsTrue(workbench.Inputs.Columns.Any(c => c.Port == "s" && c.Width == 4), "sanity: the reference's bus is a column");

            // s written in hex, and C typed into its first row's cell.
            ShellPanel.Submit(ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.InputRadixName + "s"));
            yield return null;   // drawn again
            yield return null;   // and laid out, so the cell has a place to click
            yield return null;
            long first = workbench.Inputs.Rows[0].Time;
            UnityEngine.UIElements.TextField cell = ShellPanel.Find<UnityEngine.UIElements.TextField>(WorkbenchPanel.InputCellName + "s 0");
            Assert.IsNotNull(cell, "s's cell in the first row");
            yield return ClickAtScreen(ShellPanel.ScreenPointOf(cell));
            cell.value = "C";
            yield return null;
            Press(_keyboard.enterKey);
            ShellPanel.SendKey(cell, KeyCode.Return);
            yield return null;
            Release(_keyboard.enterKey);
            yield return null;
            yield return null;
            Assert.AreEqual("1100", InputAt(workbench, "s", first), "C, in a hex column, is 1100");

            // a and b chosen by their names, and every combination of them.
            BitSorter.Board.Stimulus typed = workbench.Session.Project.Stimulus;
            ShellPanel.Submit(ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.InputColumnName + "a"));
            yield return null;
            ShellPanel.Submit(ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.InputColumnName + "b"));
            yield return null;
            ShellPanel.Submit(ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.AllCombinationsName));
            yield return null;
            long step = workbench.Inputs.Step;
            Assert.AreEqual(("0", "0"), (InputAt(workbench, "a", 0), InputAt(workbench, "b", 0)));
            Assert.AreEqual(("0", "1"), (InputAt(workbench, "a", step), InputAt(workbench, "b", step)));
            Assert.AreEqual(("1", "0"), (InputAt(workbench, "a", 2 * step), InputAt(workbench, "b", 2 * step)));
            Assert.AreEqual(("1", "1"), (InputAt(workbench, "a", 3 * step), InputAt(workbench, "b", 3 * step)), "a the most significant");

            Press(_keyboard.leftCtrlKey);
            yield return Tap(_keyboard.zKey);
            Release(_keyboard.leftCtrlKey);
            yield return null;
            Assert.AreSame(typed, workbench.Session.Project.Stimulus, "Ctrl+Z took ALL COMBINATIONS back, in one step");

            // In an exercise: its own test's table, and an edit refused in the document's words.
            workbench.OpenExercise("half-adder");
            yield return null;
            workbench.ExerciseCard.Close();
            yield return null;
            workbench.ShowInputs();
            yield return null;
            yield return null;
            Assert.IsTrue(workbench.Inputs.ReadOnly);
            Assert.IsTrue(workbench.Inputs.Columns.Any(c => !c.IsInput), "the outputs its test checks, with the values it wants");
            BitSorter.Board.Stimulus test = workbench.Session.Project.Stimulus;
            workbench.SetInputCell(0, 0, workbench.Inputs.Rows[0].Cells[0] == "1" ? "0" : "1");
            yield return null;
            Assert.AreSame(test, workbench.Session.Project.Stimulus, "nothing changed");
            Assert.AreEqual(BitSorter.Board.BoardEditor.ExerciseDrivesTheInputs, workbench.ChipText, "and the chip says why");
        }

        /// <summary>
        /// A cell typed in and left by a click into another keeps the keyboard in the cell clicked into (the 16d sweep). The cell
        /// left committed as it was let go, the table was drawn again on the release, and the cell clicked into went with the
        /// old drawing: the next keys reached the workbench, where A opens + SIGNAL and F fits the circuit.
        /// </summary>
        [UnityTest]
        public IEnumerator AnInputCellLeftByAClickIntoAnother_GivesThatOneTheKeyboard()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(1);   // the reference: a, b, s[3:0], d and en
            yield return null;
            workbench.ShowInputs();
            yield return null;
            ShellPanel.Submit(ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.InputRadixName + "s"));   // s in hex
            yield return null;
            yield return null;
            yield return null;
            long first = workbench.Inputs.Rows[0].Time;
            string was = InputAt(workbench, "s", first);
            string typed = was == "0011" ? "5" : "3";

            UnityEngine.UIElements.TextField s = ShellPanel.Find<UnityEngine.UIElements.TextField>(WorkbenchPanel.InputCellName + "s 0");
            yield return ClickAtScreen(ShellPanel.ScreenPointOf(s));
            s.value = typed;
            yield return null;
            UnityEngine.UIElements.TextField a = ShellPanel.Find<UnityEngine.UIElements.TextField>(WorkbenchPanel.InputCellName + "a 0");
            Assert.IsNotNull(a, "sanity: a's cell in the first row");
            yield return ClickAtScreen(ShellPanel.ScreenPointOf(a));
            yield return null;

            Assert.AreEqual(typed == "5" ? "0101" : "0011", InputAt(workbench, "s", first), "the cell left committed what was typed in it");
            UnityEngine.UIElements.TextField now = ShellPanel.Find<UnityEngine.UIElements.TextField>(WorkbenchPanel.InputCellName + "a 0");
            Assert.AreNotSame(s, ShellPanel.Find<UnityEngine.UIElements.TextField>(WorkbenchPanel.InputCellName + "s 0"), "sanity: the table was drawn again");
            var focused = now.panel?.focusController?.focusedElement as UnityEngine.UIElements.VisualElement;
            Assert.IsTrue(focused != null && (focused == now || now.Contains(focused)), $"the cell clicked into has the keyboard, not {focused?.name ?? "nothing"}");
            Assert.IsTrue(UiText.Typing, "and the workbench's keys are the cell's while it does");

            // Enter in it lets it go as ever: the keyboard is not kept in a cell finished with.
            Press(_keyboard.enterKey);
            ShellPanel.SendKey(now, KeyCode.Return);
            yield return null;
            Release(_keyboard.enterKey);
            yield return null;
            yield return null;
            yield return null;
            Assert.IsFalse(UiText.Typing, "Enter let the cell go");
        }

        /// <summary>
        /// A cell typed in keeps what is typed in it, and the keyboard, while the table is drawn again under it -- the dock
        /// resized here, as a wheel over the table does it too -- and makes no edit until it is let go. The redraw made a new
        /// field for it from the document and gave that the keyboard: what was typed and not yet committed was put back with
        /// the cell still looking typed in, or committed half typed as the old field went (the review of the 16d sweep's
        /// fixes).
        /// </summary>
        [UnityTest]
        public IEnumerator AnInputCellTypedIn_KeepsWhatIsTyped_ThroughARedraw()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(1);   // the reference: a, b, s[3:0], d and en
            yield return null;
            workbench.ShowInputs();
            yield return null;
            ShellPanel.Submit(ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.InputRadixName + "s"));   // s in hex
            yield return null;
            yield return null;
            yield return null;
            long first = workbench.Inputs.Rows[0].Time;
            string was = InputAt(workbench, "s", first);
            string typed = was == "0011" ? "5" : "3";

            UnityEngine.UIElements.TextField s = ShellPanel.Find<UnityEngine.UIElements.TextField>(WorkbenchPanel.InputCellName + "s 0");
            yield return ClickAtScreen(ShellPanel.ScreenPointOf(s));
            s.value = typed;
            yield return null;
            object project = workbench.Session.Project;
            UnityEngine.UIElements.TextField a = ShellPanel.Find<UnityEngine.UIElements.TextField>(WorkbenchPanel.InputCellName + "a 0");

            workbench.SetDockHeight(workbench.Regions.Dock.height + 40f);
            yield return null;
            yield return null;
            yield return null;

            Assert.AreNotSame(a, ShellPanel.Find<UnityEngine.UIElements.TextField>(WorkbenchPanel.InputCellName + "a 0"), "sanity: the table was drawn again");
            UnityEngine.UIElements.TextField now = ShellPanel.Find<UnityEngine.UIElements.TextField>(WorkbenchPanel.InputCellName + "s 0");
            var focused = now.panel?.focusController?.focusedElement as UnityEngine.UIElements.VisualElement;
            Assert.IsTrue(focused != null && (focused == now || now.Contains(focused)), $"the cell typed in has the keyboard, not {focused?.name ?? "nothing"}");
            Assert.AreEqual(typed, now.value, "and what is typed in it");
            Assert.AreSame(project, workbench.Session.Project, "no edit made by the redraw");
            Assert.AreEqual(was, InputAt(workbench, "s", first));

            // Enter commits it, as ever, and lets it go.
            Press(_keyboard.enterKey);
            ShellPanel.SendKey(now, KeyCode.Return);
            yield return null;
            Release(_keyboard.enterKey);
            yield return null;
            yield return null;
            yield return null;
            Assert.AreEqual(typed == "5" ? "0101" : "0011", InputAt(workbench, "s", first), "Enter committed what was typed");
            Assert.IsFalse(UiText.Typing, "and let the cell go");
        }

        /// <summary>
        /// A selection made on the circuit from the keyboard is the one Delete takes away: Ctrl+A selected everything with the
        /// circuit never clicked, and Delete went to the waveform's rows instead, as Ctrl+X, Q and V did not (the 16d sweep).
        /// </summary>
        [UnityTest]
        public IEnumerator EverythingSelectedWithCtrlA_IsWhatDeleteTakesAway_TheCircuitNeverClicked()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(1);   // the reference
            yield return null;
            yield return null;
            int parts = workbench.Session.Project.TopModule.Parts.Count;
            Assert.Greater(parts, 0, "sanity: the reference has parts");

            Press(_keyboard.leftCtrlKey);
            yield return Tap(_keyboard.aKey);
            Release(_keyboard.leftCtrlKey);
            yield return null;
            Assert.AreEqual(parts, workbench.Editor.Selection.Parts.Count, "sanity: Ctrl+A selected every part");

            yield return Tap(_keyboard.deleteKey);
            yield return null;
            Assert.AreEqual(0, workbench.Session.Project.TopModule.Parts.Count, "Delete took away what Ctrl+A selected");
        }

        /// <summary>
        /// A wire clicked is selected, its corners drawn as handles, and a drag on one of its pieces moves the piece
        /// across itself -- one step, layout only, nothing replayed (Part 10b-2).
        /// </summary>
        [UnityTest]
        public IEnumerator ASelectedWire_DraggedByAPiece_IsReshaped_AndNothingReplays()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.Pause();

            var ids = new System.Collections.Generic.List<int>();
            yield return Place(workbench, "input", new BoardPoint(1, -1), ids);
            yield return Place(workbench, "xor", new BoardPoint(6, -3), ids);
            yield return Drag(workbench, PinOf(workbench, ids[0], "out"), PinOf(workbench, ids[1], "a"));
            int wire = Top(workbench).Wires.Single().Id;
            workbench.Session.Finish();
            yield return null;

            var route = WireGeometry.Wires(workbench.Session.Project, Top(workbench))[wire];
            Assert.AreEqual(4, route.Count, $"sanity: across, down half-way, across: {string.Join(" ", route)}");

            yield return ClickAt(workbench, new BoardPoint(3, -5));
            Assert.IsFalse(workbench.Editor.Selection.HasWire(wire), "sanity: a click on nothing lets the new wire go");
            yield return ClickAt(workbench, OnWireAt(workbench, wire, 0.15));
            Assert.IsTrue(workbench.Editor.Selection.HasWire(wire), "a click on the wire selects it");
            Assert.AreEqual(2, workbench.Overlay.Handles.Count, "its two corners are handles");

            // Its fall, half-way across, dragged a cell right.
            BoardPoint grab = new BoardPoint(route[1].X, (route[1].Y + route[2].Y) / 2);
            yield return Drag(workbench, grab, new BoardPoint(grab.X + 1.05, grab.Y));
            Assert.IsTrue(Top(workbench).Layout.Routes.ContainsKey(wire), "reshaped: the wire keeps bends of its own");
            Assert.AreEqual(route[1].X + 1, Top(workbench).Layout.Routes[wire].Bends[0].X, 1e-9, "its fall a cell right, on the grid");
            Assert.IsFalse(workbench.Session.Replaying, "and nothing replays: a wire's shape changes nothing the circuit does");
        }

        /// <summary>The workbench open on the reference circuit, paused, its run made.</summary>
        private static IEnumerator OpenTheReference()
        {
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(1);
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            yield return null;
        }

        /// <summary>The middle of a part's outline, as it is drawn now.</summary>
        private static BoardPoint MiddleOf(WorkbenchPanel workbench, int part)
        {
            Module top = Top(workbench);
            PartOutline outline = PartGeometry.Placed(workbench.Session.Project, top.FindPart(part), top.Layout.PlacementOf(part));
            return new BoardPoint((outline.Left + outline.Right) / 2, (outline.Bottom + outline.Top) / 2);
        }

        /// <summary>
        /// A click, the computer standing still for a second, and then a double-click: the click before it is no part of it. The view's
        /// time takes a third of a second for such a frame, so the three were counted as a double-click and a click, and the second
        /// press of the double-click took the keyboard from the field the first had opened (found on Windows in 6.1.0).
        /// </summary>
        [UnityTest]
        public IEnumerator AClickBeforeTheComputerStoodStill_IsNoPartOfTheDoubleClickAfterIt()
        {
            yield return TestScene.Load();
            yield return OpenTheReference();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            GatePart and = Top(workbench).Parts.OfType<GatePart>().Single(g => g.Kind == BitSorter.Sim.GateKind.And && g.Fall == 3);
            Vector2 at = workbench.ScreenPointOf(MiddleOf(workbench, and.Id));
            Move(_mouse.position, at);
            yield return null;

            void Click(int count)
            {
                UnityEngine.EventSystems.InputState.Pressed(at.x, Screen.height - at.y, 0, count, 0);   // counted as the browser counts them
                UnityEngine.EventSystems.InputState.Released(at.x, Screen.height - at.y, 0, 0);
            }

            Click(1);
            yield return null;
            Running.Frame(1.0);
            yield return null;
            Click(1);
            yield return null;
            Assert.IsFalse(UiText.Typing, "one click, a second after the last, opens nothing");
            for (int frame = 0; frame < 6; frame++)
                yield return null;
            Click(2);
            yield return null;
            yield return null;
            yield return null;
            Assert.IsNotNull(workbench.Inspection, "the double-click inspects the AND");
            Assert.IsTrue(UiText.Typing, "and leaves its field with the keyboard");
        }

        /// <summary>
        /// The plan's exit for Part 10c, its first half, docked (Part 11b-2): a double-click on the reference's AND puts
        /// the keyboard in the inspector's bar, a new rise typed and Enter make it -- one step -- and the run is played
        /// again with it. A width the document forbids is refused in the bar, in its words, and REVERT puts it back.
        /// </summary>
        [UnityTest]
        public IEnumerator ADoubleClickOnAGate_OpensItsInspector_AndANewDelayIsPlayedAgain()
        {
            yield return TestScene.Load();
            yield return OpenTheReference();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();

            GatePart and = Top(workbench).Parts.OfType<GatePart>().Single(g => g.Kind == BitSorter.Sim.GateKind.And && g.Fall == 3);
            WorkbenchModel before = workbench.Model;
            yield return DoubleClick(workbench.ScreenPointOf(MiddleOf(workbench, and.Id)));

            Assert.IsNotNull(workbench.Inspection, "a double-click on the AND inspects it");
            StringAssert.StartsWith("AND ", workbench.Inspection.Title);
            Assert.AreEqual("2 ps", workbench.InspectorTyped()["rise"]);
            Assert.IsTrue(UiText.Typing, "the bar's first field has the keyboard");
            StringAssert.Contains("Tpdlh", workbench.InspectorSays, "it says what its fields mean: rise, a change to 1");
            StringAssert.Contains("Tpdhl", workbench.InspectorSays, "and fall, a change to 0");

            Assert.IsTrue(workbench.InspectorType("rise", "5"));
            yield return EnterIn(WorkbenchPanel.InspectorFieldName("rise"));
            Assert.AreEqual(5, ((GatePart)Top(workbench).FindPart(and.Id)).Rise, "Enter made it");
            Assert.IsNull(workbench.InspectorRefusal);

            yield return UntilReplayed(workbench);
            Assert.AreNotSame(before, workbench.Model, "the run shown is the one played again, with the AND's new rise");
            Assert.IsTrue(workbench.IsOpen, "Enter did not leave the workbench");
            Assert.AreEqual("5 ps", workbench.InspectorTyped()["rise"], "and the bar reads the AND again");

            // A width the document forbids is refused in the bar, which keeps what was typed for it to be put right.
            workbench.InspectorType("width", "2000");
            workbench.InspectorApply();
            yield return null;
            StringAssert.Contains("1 to 1024", workbench.InspectorRefusal, "with the document's words in it");
            Assert.AreEqual("2000", workbench.InspectorTyped()["width"]);
            yield return Click(WorkbenchPanel.InspectorRevertName);
            Assert.AreEqual("1", workbench.InspectorTyped()["width"], "REVERT puts it back");
            Assert.IsNull(workbench.InspectorRefusal, "and the refusal with it");
        }

        /// <summary>Enter in a shell field, as a press of it does: UI Toolkit hands the field the key, the game's keyboard has it too.</summary>
        private IEnumerator EnterIn(string fieldName)
        {
            UnityEngine.UIElements.TextField field = ShellPanel.Find<UnityEngine.UIElements.TextField>(fieldName);
            Assert.IsNotNull(field, $"no '{fieldName}' in the shell");
            Press(_keyboard.enterKey);
            ShellPanel.SendKey(field, KeyCode.Return);
            yield return null;
            Release(_keyboard.enterKey);
            yield return null;
            yield return null;
        }

        /// <summary>The inspector follows the selection: a gate's fields with one selected, and with nothing, or two parts, it says so.</summary>
        [UnityTest]
        public IEnumerator TheInspector_SaysWhatIsSelected_AndAFieldTypedIsMade()
        {
            yield return TestScene.Load();
            yield return OpenTheReference();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            string rise = WorkbenchPanel.InspectorFieldName("rise");
            Assert.AreEqual("NOTHING SELECTED", workbench.InspectorTitle);
            Assert.IsNull(ShellPanel.Find<UnityEngine.UIElements.TextField>(rise), "no fields for nothing");

            GatePart and = Top(workbench).Parts.OfType<GatePart>().Single(g => g.Kind == BitSorter.Sim.GateKind.And && g.Fall == 3);
            yield return ClickAt(workbench, MiddleOf(workbench, and.Id));
            StringAssert.StartsWith("AND ", workbench.InspectorTitle, "it follows the selection");
            Assert.IsFalse(workbench.InspectorCardUp, "in the side panel, which is open");
            Assert.AreEqual("2 ps", workbench.InspectorTyped()["rise"]);

            Assert.IsTrue(workbench.InspectorType("rise", "4"));
            yield return EnterIn(rise);
            Assert.AreEqual(4, ((GatePart)Top(workbench).FindPart(and.Id)).Rise, "Enter makes it");
            Assert.AreEqual("4 ps", workbench.InspectorTyped()["rise"], "and it is read again");

            GatePart other = Top(workbench).Parts.OfType<GatePart>().Single(g => g.Kind == BitSorter.Sim.GateKind.And && g.Id != and.Id);
            Press(_keyboard.leftShiftKey);
            yield return ClickAt(workbench, MiddleOf(workbench, other.Id));
            Release(_keyboard.leftShiftKey);
            yield return null;
            Assert.AreEqual("2 PARTS SELECTED", workbench.InspectorTitle, "two parts are said, not inspected");
            Assert.IsNull(workbench.Inspection);
        }

        /// <summary>
        /// With the side panel folded, what is selected comes up in a card over the circuit (2026-12-25): the circuit's window
        /// and the drawing stay where they were, the card never stands on the part it is of, so a double-click still lands on
        /// it, a press on the card is not the circuit's, and it goes with the selection.
        /// </summary>
        [UnityTest]
        public IEnumerator WithTheSidePanelFolded_TheInspectorIsACard_ThatMovesNothing_AndNeverCoversItsPart()
        {
            yield return TestScene.Load();
            yield return OpenTheReference();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.Fold(ShellFold.Side);
            for (int frame = 0; frame < 10; frame++)
                yield return null;
            Assert.IsFalse(workbench.InspectorCardUp, "nothing selected, no card");
            ShellRegions before = workbench.Regions;

            foreach (Part part in Top(workbench).Parts.ToList())
            {
                Vector2 at = workbench.ScreenPointOf(MiddleOf(workbench, part.Id));
                string hint = workbench.LessonText;
                yield return ClickAt(workbench, MiddleOf(workbench, part.Id));
                yield return null;
                Assert.IsTrue(workbench.InspectorCardUp, $"{part.Name} selected: its card is up");
                Assert.AreEqual(before, workbench.Regions, "the circuit's window as it was");
                if (hint != workbench.LessonText)   // a first-time hint came up along the foot, and the circuit was fitted over it
                    at = workbench.ScreenPointOf(MiddleOf(workbench, part.Id));
                Assert.AreEqual(at, workbench.ScreenPointOf(MiddleOf(workbench, part.Id)), $"and the drawing, {part.Name} selected");
                Assert.IsFalse(ShellPanel.OverControlAt(at), $"the card is not on {part.Name}");
            }

            Vector2 title = ShellPanel.ScreenPointOf(ShellPanel.Find<UnityEngine.UIElements.VisualElement>("inspector scroll"));
            Assert.IsTrue(ShellPanel.OverControlAt(title), "a press on the card is the card's");

            workbench.Editor.Selection.Clear();
            yield return null;
            yield return null;
            Assert.IsFalse(workbench.InspectorCardUp, "it goes with the selection");
        }

        /// <summary>
        /// The plan's exit for Part 10c, its second half: NOT B's net, added to the waveform with Alt and a click, then
        /// named through its inspector -- opened with Enter on the wire selected -- says its new name on the hover chip
        /// and on its row, which keeps its place.
        /// </summary>
        [UnityTest]
        public IEnumerator ANetNamedInTheInspector_IsNamedSoOnTheHoverChip_AndOnItsRow()
        {
            yield return TestScene.Load();
            yield return OpenTheReference();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();

            Netlist nets = Netlist.Of(workbench.Session.Project, Top(workbench));
            int wire = nets.Named("nb").Wires[0];
            BoardPoint on = OnWireAt(workbench, wire, 0.5);

            // Its row, as Alt and a click add it.
            yield return PointAt(workbench, on);
            Press(_keyboard.leftAltKey);
            yield return ClickAt(workbench, on);
            Release(_keyboard.leftAltKey);
            yield return null;
            int row = Row(workbench, "nb");

            // Selected with a click, and Enter puts the keyboard in its inspector.
            yield return ClickAt(workbench, on);
            Assert.IsTrue(workbench.Editor.Selection.HasWire(wire), "the click selects NOT B's wire");
            StringAssert.StartsWith("WIRE nb", workbench.InspectorTitle, "the bar inspects the wire selected");
            yield return Tap(_keyboard.enterKey);
            Assert.IsTrue(UiText.Typing, "Enter put the keyboard in the bar's first field");

            workbench.InspectorType("name", "not_b");
            yield return Click(WorkbenchPanel.InspectorApplyName);
            Assert.IsNull(workbench.InspectorRefusal, "APPLY made it");
            yield return UntilReplayed(workbench);

            Assert.AreEqual(row, Row(workbench, "not_b"), "its row says its new name, where it was");
            Assert.GreaterOrEqual(workbench.List.Lines[row].Signal.Signal, 0, "and finds it in the run played again");

            yield return PointAt(workbench, new BoardPoint(on.X, on.Y + 3));
            yield return PointAt(workbench, OnWireAt(workbench, wire, 0.5));
            yield return null;
            StringAssert.Contains("not_b", workbench.HoverSays, "the hover chip says it");
        }

        /// <summary>
        /// Enter gives the inspector's first field the keyboard without being the field's Enter as well. The platform
        /// hands a key to UI Toolkit too, and in the browser that half can come after the game has read the key: the field
        /// given the keyboard in Enter's frame took the Enter, submitted what it held and let go (the Part 11d smoke test).
        /// </summary>
        [UnityTest]
        public IEnumerator Enter_GivesTheInspectorTheKeyboard_AndIsNotItsEnterToo()
        {
            yield return TestScene.Load();
            yield return OpenTheReference();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();

            GatePart and = Top(workbench).Parts.OfType<GatePart>().Single(g => g.Kind == BitSorter.Sim.GateKind.And && g.Fall == 3);
            yield return ClickAt(workbench, MiddleOf(workbench, and.Id));
            StringAssert.StartsWith("AND ", workbench.InspectorTitle, "sanity: the click selects the AND");
            UnityEngine.UIElements.TextField first = ShellPanel.Find<UnityEngine.UIElements.TextField>(WorkbenchPanel.InspectorFieldName("name"));
            Assert.IsNotNull(first, "sanity: the AND's inspector has a name field");

            // Enter, its UI Toolkit half arriving in the frame the game read it, after the game.
            Press(_keyboard.enterKey);
            yield return null;
            using (UnityEngine.UIElements.KeyDownEvent down = UnityEngine.UIElements.KeyDownEvent.GetPooled('\0', KeyCode.Return, EventModifiers.None))
            {
                first.panel.visualTree.SendEvent(down);
            }

            Release(_keyboard.enterKey);
            yield return null;
            yield return null;
            yield return null;

            Assert.IsTrue(UiText.Typing, "the Enter that asked for the inspector was its field's Enter too, and let it go");
            Assert.IsNull(workbench.InspectorRefusal, "and submitted nothing");
        }

        /// <summary>
        /// Part 12a: a double-click on the full adder's h1 steps inside it -- the canvas draws the half adder, its line
        /// saying an edit there changes both -- and the breadcrumb's top crumb steps back out; STEP INSIDE in h2's quick
        /// panel steps into h2, and Alt+Up out, where Up alone still scrolls the waves.
        /// </summary>
        [UnityTest]
        public IEnumerator ADoubleClickStepsInsideABlock_AndTheBreadcrumbAndAltUp_StepOut()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(2);   // the full adder
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            yield return null;
            int h1 = Top(workbench).FindPart("h1").Id, h2 = Top(workbench).FindPart("h2").Id;

            yield return DoubleClick(workbench.ScreenPointOf(MiddleOf(workbench, h1)));
            CollectionAssert.AreEqual(new[] { "h1" }, workbench.SteppedPath, "a double-click on h1 steps inside it");
            Assert.AreEqual("half_adder", workbench.ShownModule, "the canvas draws the half adder");
            Assert.IsNull(workbench.Inspection, "and inspects nothing");
            StringAssert.Contains("all 2 of them", workbench.InspectorSays, "an edit inside changes both half adders, and the line says so");
            UnityEngine.UIElements.VisualElement crumbs = ShellPanel.Find<UnityEngine.UIElements.VisualElement>(WorkbenchPanel.BreadcrumbName);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.Flex, crumbs.resolvedStyle.display, "the breadcrumb says where the canvas is");

            yield return Click(WorkbenchPanel.CrumbName + "0");
            Assert.IsEmpty(workbench.SteppedPath, "the top's crumb steps back out");
            Assert.AreEqual("full_adder", workbench.ShownModule);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.None, crumbs.resolvedStyle.display, "and at the top there is no breadcrumb");

            yield return ClickAt(workbench, MiddleOf(workbench, h2));
            StringAssert.StartsWith("BLOCK h2", workbench.InspectorTitle, "sanity: the click selects h2");
            yield return Click(WorkbenchPanel.StepInsideName);
            CollectionAssert.AreEqual(new[] { "h2" }, workbench.SteppedPath, "its quick panel's STEP INSIDE");

            yield return Tap(_keyboard.upArrowKey);
            CollectionAssert.AreEqual(new[] { "h2" }, workbench.SteppedPath, "Up alone scrolls the waves and steps nowhere");
            // Alt held first, as a hand holds it, and Up pressed with it.
            Press(_keyboard.leftAltKey);
            yield return null;
            yield return Tap(_keyboard.upArrowKey);
            Release(_keyboard.leftAltKey);
            yield return null;
            Assert.IsEmpty(workbench.SteppedPath, "Alt+Up steps out");
        }

        private IEnumerator Chord(KeyControl key)
        {
            Press(_keyboard.leftCtrlKey);
            yield return Tap(key);
            Release(_keyboard.leftCtrlKey);
            yield return null;
        }

        /// <summary>A right-click at <paramref name="at"/> on the board.</summary>
        private IEnumerator RightClickAt(WorkbenchPanel workbench, BoardPoint at)
        {
            yield return PointAt(workbench, at);
            Press(_mouse.rightButton);
            yield return null;
            Release(_mouse.rightButton);
            yield return null;
            yield return null;
        }

        /// <summary>A NOT and an AND boxed and copied with Ctrl+C, pasted a cell on with Ctrl+V as one step, which Ctrl+Z takes back (Part 10d).</summary>
        [UnityTest]
        public IEnumerator CtrlCAndCtrlV_PasteTheSelection_ACellOn_AsOneStep()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.Pause();

            var ids = new System.Collections.Generic.List<int>();
            yield return Place(workbench, "not", new BoardPoint(3, -2), ids);
            yield return Place(workbench, "and", new BoardPoint(6, -2), ids);
            yield return Drag(workbench, PinOf(workbench, ids[0], "y"), PinOf(workbench, ids[1], "a"));
            Assert.AreEqual(1, Top(workbench).Wires.Count, "sanity: the NOT into the AND");

            yield return Drag(workbench, new BoardPoint(1, 0), new BoardPoint(9, -4));
            CollectionAssert.AreEquivalent(ids, workbench.Editor.Selection.Parts, "sanity: both boxed");
            yield return Chord(_keyboard.cKey);
            yield return Chord(_keyboard.vKey);

            Assert.AreEqual(4, Top(workbench).Parts.Count, "two more parts");
            Assert.AreEqual(2, Top(workbench).Wires.Count, "and the wire between them");
            CollectionAssert.IsEmpty(workbench.Editor.Selection.Parts.Intersect(ids), "what the paste made is selected");
            Part pastedNot = Top(workbench).Parts.Single(p => !ids.Contains(p.Id) && p is GatePart g && g.Kind == BitSorter.Sim.GateKind.Not);
            Assert.AreEqual(new Placement(4, -3), Top(workbench).Layout.PlacementOf(pastedNot.Id), "a cell right and a cell down");

            yield return Chord(_keyboard.zKey);
            Assert.AreEqual(2, Top(workbench).Parts.Count, "Ctrl+Z took the paste back, whole");
        }

        /// <summary>Two parts selected, a right-click on one opens the canvas's menu, and ALIGN TOP lines them up (Part 10d).</summary>
        [UnityTest]
        public IEnumerator ARightClickOnTheSelection_OpensTheMenu_AndAlignTopLinesItUp()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.Pause();

            var ids = new System.Collections.Generic.List<int>();
            yield return Place(workbench, "and", new BoardPoint(3, -2), ids);
            yield return Place(workbench, "or", new BoardPoint(7, -3.5), ids);
            yield return Drag(workbench, new BoardPoint(1, 0), new BoardPoint(9, -6));
            CollectionAssert.AreEquivalent(ids, workbench.Editor.Selection.Parts, "sanity: both boxed");

            yield return RightClickAt(workbench, MiddleOf(workbench, ids[1]));
            Assert.IsTrue(workbench.CanvasMenu.IsOpen, "a right-click on the selection opens the menu");
            CollectionAssert.AreEquivalent(ids, workbench.Editor.Selection.Parts, "and keeps the selection for it");
            UnityEngine.UIElements.Button Offered(CanvasMenuAction action)
            {
                UnityEngine.UIElements.Button item = ShellPanel.Find<UnityEngine.UIElements.Button>(CanvasMenu.ActionItem + action);
                return item != null && item.style.display.value != UnityEngine.UIElements.DisplayStyle.None ? item : null;
            }

            UnityEngine.UIElements.Button alignTop = Offered(CanvasMenuAction.AlignTop);
            Assert.IsNotNull(alignTop, "ALIGN TOP is offered for two parts");
            Assert.IsNull(Offered(CanvasMenuAction.SpreadAcross), "SPREAD needs three");

            ShellPanel.Submit(alignTop);
            yield return null;
            Assert.IsFalse(workbench.CanvasMenu.IsOpen);
            Module top = Top(workbench);
            PartOutline a = PartGeometry.Placed(workbench.Session.Project, top.FindPart(ids[0]), top.Layout.PlacementOf(ids[0]));
            PartOutline b = PartGeometry.Placed(workbench.Session.Project, top.FindPart(ids[1]), top.Layout.PlacementOf(ids[1]));
            Assert.AreEqual(a.Top, b.Top, 1e-9, "their tops in line");
            Assert.IsFalse(workbench.Session.Replaying, "and nothing replays");
        }

        /// <summary>
        /// TIDY on a drawn circuit (Part 15h-4f): two gates placed by hand on MY CIRCUIT put TIDY up, left of the padlock; a
        /// right-click on nothing offers it in the canvas's menu, which lays the circuit out -- one column for two parts fed
        /// by nothing, and TIDY down, it being tidy -- and Ctrl+Z puts it back as it was drawn, TIDY up again.
        /// </summary>
        [UnityTest]
        public IEnumerator ADrawnCircuit_TidiedFromTheMenu_IsLaidOut_AndCtrlZPutsItBack()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.Pause();

            var ids = new System.Collections.Generic.List<int>();
            yield return Place(workbench, "and", new BoardPoint(3, -2), ids);
            yield return Place(workbench, "or", new BoardPoint(7, -3.5), ids);
            yield return null;
            Assert.IsTrue(workbench.TidySwitch.gameObject.activeSelf, "TIDY up over a circuit laid out by hand");
            var tidyCorners = new Vector3[4];
            var lockCorners = new Vector3[4];
            workbench.TidySwitch.GetComponent<RectTransform>().GetWorldCorners(tidyCorners);
            workbench.LockButton.GetComponent<RectTransform>().GetWorldCorners(lockCorners);
            Assert.LessOrEqual(tidyCorners[2].x, lockCorners[0].x, "left of the padlock");
            Placement and = Top(workbench).Layout.PlacementOf(ids[0]), or = Top(workbench).Layout.PlacementOf(ids[1]);

            yield return RightClickAt(workbench, new BoardPoint(5, -6));
            Assert.IsTrue(workbench.CanvasMenu.IsOpen, "a right-click on nothing opens the menu, for TIDY");
            UnityEngine.UIElements.Button tidy = ShellPanel.Find<UnityEngine.UIElements.Button>(CanvasMenu.ActionItem + CanvasMenuAction.Tidy);
            Assert.IsTrue(tidy != null && tidy.style.display.value != UnityEngine.UIElements.DisplayStyle.None, "TIDY offered");
            ShellPanel.Submit(tidy);
            yield return null;
            yield return null;
            Assert.AreEqual(Top(workbench).Layout.PlacementOf(ids[0]).Position.X, Top(workbench).Layout.PlacementOf(ids[1]).Position.X, 1e-9,
                "laid out: two parts fed by nothing in one column");
            Assert.IsFalse(workbench.TidySwitch.gameObject.activeSelf, "TIDY down: it is tidy");

            yield return Chord(_keyboard.zKey);
            yield return null;
            Assert.AreEqual(and, Top(workbench).Layout.PlacementOf(ids[0]), "Ctrl+Z: as it was drawn");
            Assert.AreEqual(or, Top(workbench).Layout.PlacementOf(ids[1]));
            Assert.IsTrue(workbench.TidySwitch.gameObject.activeSelf, "TIDY up again");
        }

        /// <summary>
        /// Part 12b: h2 and the OR selected, the canvas's menu's MAKE BLOCK asks for a name -- block1 offered -- and Enter makes
        /// the block, selected, in PARTS, the waves' rows as they were; Escape in the name asks nothing and makes nothing.
        /// </summary>
        [UnityTest]
        public IEnumerator MakeBlock_AsksForAName_AndEnterMakesTheBlock_WhereEscapeMakesNothing()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(2);   // the full adder
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            int h2 = Top(workbench).FindPart("h2").Id, or = Top(workbench).Parts.Single(p => p is GatePart).Id;
            int rows = workbench.Model.RowCount;

            yield return ClickAt(workbench, MiddleOf(workbench, h2));
            Press(_keyboard.leftShiftKey);
            yield return ClickAt(workbench, MiddleOf(workbench, or));
            Release(_keyboard.leftShiftKey);
            yield return null;
            CollectionAssert.AreEquivalent(new[] { h2, or }, workbench.Editor.Selection.Parts, "sanity: h2 and the OR selected");

            yield return RightClickAt(workbench, MiddleOf(workbench, or));
            UnityEngine.UIElements.Button make = ShellPanel.Find<UnityEngine.UIElements.Button>(CanvasMenu.ActionItem + CanvasMenuAction.MakeBlock);
            Assert.AreNotEqual(UnityEngine.UIElements.DisplayStyle.None, make.style.display.value, "MAKE BLOCK is offered");
            ShellPanel.Submit(make);
            yield return null;
            yield return null;
            WaveRenameField name = workbench.BlockNameField;
            Assert.IsTrue(name.IsOpen, "it asks for a name first");
            Assert.AreEqual("block1", name.Field.value, "offering a free one");

            name.Field.value = "tail";
            Press(_keyboard.enterKey);
            ShellPanel.SendKey(name.Field, KeyCode.Return);
            yield return null;
            Release(_keyboard.enterKey);
            yield return null;
            yield return null;

            Assert.IsFalse(name.IsOpen);
            Assert.IsNotNull(workbench.Session.Project.Find("tail"), "Enter made the block");
            int block = Top(workbench).Parts.Single(p => p is BlockPart b && b.Module == "tail").Id;
            CollectionAssert.AreEquivalent(new[] { block }, workbench.Editor.Selection.Parts, "and selected it");
            Assert.IsNull(Top(workbench).FindPart(h2), "h2 has gone into it");
            Assert.AreEqual(rows, workbench.Model.RowCount, "the waves' rows as they were");
            Assert.IsNotNull(ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.PartButtonName("block:tail")), "PARTS offers it");

            // Asked again, and Escape: nothing made.
            int modules = workbench.Session.Project.Modules.Count;
            yield return RightClickAt(workbench, MiddleOf(workbench, block));
            ShellPanel.Submit(ShellPanel.Find<UnityEngine.UIElements.Button>(CanvasMenu.ActionItem + CanvasMenuAction.MakeBlock));
            yield return null;
            Assert.IsTrue(name.IsOpen, "sanity: asked again");

            // Escape as the browser hands it over (the 11d smoke test's logs): the game's half and UI Toolkit's in one frame.
            Press(_keyboard.escapeKey);
            yield return null;
            ShellPanel.SendKey(name.Field, KeyCode.Escape);
            Release(_keyboard.escapeKey);
            yield return null;
            yield return null;
            Assert.IsFalse(name.IsOpen, "Escape put the question away");
            Assert.AreEqual(modules, workbench.Session.Project.Modules.Count, "and made nothing");
            Assert.IsTrue(workbench.IsOpen, "and was the field's alone");
        }

        /// <summary>
        /// Part 12c: the four half adders' block shows COPIES 4 in its inspector, and a double-click steps inside its first
        /// copy; a wired array refuses another count in the document's words, and a block not yet wired takes one, its pins
        /// widening with it.
        /// </summary>
        [UnityTest]
        public IEnumerator AnArraysCopies_AreInItsInspector_AndItIsSteppedIntoAtItsFirstCopy()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            int four = -1;
            for (int i = 0; i < WorkbenchSamples.Chip.Count; i++)
                if (WorkbenchSamples.Chip[i].Name == "Four half adders")
                    four = i;
            workbench.ShowSample(four);
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            int ha = Top(workbench).Parts.OfType<BlockPart>().Single().Id;

            yield return ClickAt(workbench, MiddleOf(workbench, ha));
            StringAssert.StartsWith("BLOCK ha", workbench.InspectorTitle);
            Assert.AreEqual("4", workbench.InspectorTyped()["copies"], "its copies in the bar");

            // Wired to four-bit buses, two copies would leave its pins narrower than its wires.
            Assert.IsTrue(workbench.InspectorType("copies", "2"));
            workbench.InspectorApply();
            yield return null;
            Assert.IsNotNull(workbench.InspectorRefusal, "refused in the document's words");
            Assert.AreEqual(4, ((BlockPart)Top(workbench).FindPart(ha)).Copies, "and still four");
            yield return Click(WorkbenchPanel.InspectorRevertName);

            // A double-click steps inside the first copy.
            yield return DoubleClick(workbench.ScreenPointOf(MiddleOf(workbench, ha)));
            CollectionAssert.AreEqual(new[] { "ha[0]" }, workbench.SteppedPath, "the first copy");
            Assert.AreEqual("half_adder", workbench.ShownModule);
            StringAssert.Contains("all 4 of them", workbench.InspectorSays, "an edit inside changes every copy");
            Assert.IsTrue(workbench.StepOut());

            // A new block, not yet wired, takes a count, and its pins widen with it.
            var ids = new System.Collections.Generic.List<int>();
            yield return Place(workbench, "block:half_adder", new BoardPoint(12, -3), ids);
            Assert.IsTrue(workbench.InspectorType("copies", "3"));
            workbench.InspectorApply();
            yield return null;
            Assert.IsNull(workbench.InspectorRefusal);
            BlockPart three = (BlockPart)Top(workbench).FindPart(ids[0]);
            Assert.AreEqual(3, three.Copies);
            Assert.IsTrue(three.Pins(workbench.Session.Project).All(p => p.Width == 3), "every pin three bits");
        }

        /// <summary>The chip's index of the sample called <paramref name="name"/>.</summary>
        private static int SampleNamed(string name)
        {
            for (int i = 0; i < WorkbenchSamples.Chip.Count; i++)
                if (WorkbenchSamples.Chip[i].Name == name)
                    return i;
            Assert.Fail($"no sample called {name}");
            return -1;
        }

        private static string AdderText(WorkbenchPanel workbench) => workbench.Session.Project.Find("add4").Source;

        /// <summary>
        /// A written block (Part 12d): a double-click opens its code in the circuit's window; typing applies itself once it
        /// pauses; a fault is marked and listed, the document keeping the code that worked, and a click on it puts the caret
        /// at its line; Escape lets the code go and leaves the workbench up; Alt+Up steps back out to the drawing.
        /// </summary>
        [UnityTest]
        public IEnumerator AWrittenBlock_OpensItsCode_TypingApplies_AndAFaultIsMarkedAndListed()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleNamed("Written adder"));
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            int add = Top(workbench).Parts.OfType<BlockPart>().Single().Id;
            CodeEditorView code = workbench.CodeView;
            Assert.IsFalse(code.gameObject.activeInHierarchy, "no code at the top, which is drawn");

            yield return DoubleClick(workbench.ScreenPointOf(MiddleOf(workbench, add)));
            yield return null;
            CollectionAssert.AreEqual(new[] { "add" }, workbench.SteppedPath);
            Assert.IsTrue(workbench.Session.ShowsDrawingOfCode, "a written block opens as its drawing (Part 15h-4d)");
            Assert.IsFalse(code.gameObject.activeInHierarchy, "no code over its drawing");
            yield return Click(WorkbenchPanel.DrawingSwitchName);
            yield return null;
            Assert.IsTrue(code.gameObject.activeInHierarchy, "CODE: its code in the circuit's window");
            Assert.AreEqual(WorkbenchSamples.AdderSource, Running.CodeShown);
            StringAssert.StartsWith("APPLIED", code.Status);
            Assert.IsNotNull(ShellPanel.Find<UnityEngine.UIElements.Label>(WorkbenchPanel.CodeNoteName), "PARTS says a written block has no parts");
            Assert.IsNull(ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.NewCodeBlockName), "nor offers a code block inside code");

            // Typed: applied once the typing pauses, and the run made again.
            string xor = WorkbenchSamples.AdderSource.Replace("= a + b;", "= {1'b0, a ^ b};");
            Running.TypeCode(xor);
            yield return null;
            Assert.AreEqual(WorkbenchSamples.AdderSource, AdderText(workbench), "not while the typing goes on");
            StringAssert.StartsWith("TYPING", code.Status);
            for (int i = 0; i < 240 && AdderText(workbench) != xor; i++)
                yield return null;
            Assert.AreEqual(xor, AdderText(workbench), "applied once the typing paused");
            yield return null;
            StringAssert.StartsWith("APPLIED", code.Status);
            Assert.IsTrue(workbench.Session.Replaying || workbench.Session.Version > 0, "and the run made again");

            // A fault: marked, listed, and kept from the document.
            string broken = xor.Replace("a ^ b", "a ^ ");
            int line = broken.Split('\n').ToList().FindIndex(l => l.Contains("assign")) + 1;
            Running.TypeCode(broken);
            for (int i = 0; i < 240 && !code.ListedText.Any(); i++)
                yield return null;
            StringAssert.StartsWith($"line {line}: ", code.ListedText.First(), "listed under the code, at its line");
            StringAssert.StartsWith("NOT APPLIED", code.Status);
            Assert.AreEqual(xor, AdderText(workbench), "the document keeps the code that worked");

            // A click on the fault: the keyboard in the code, its caret on that line.
            yield return Click(CodeEditorView.ProblemName + "0");
            Assert.IsTrue(UiText.Typing, "the click puts the keyboard in the code");
            Assert.AreEqual(line, Running.CodeLine, "at the fault's line");

            // Escape lets the code go, and holds the press: the workbench stays up.
            yield return Tap(_keyboard.escapeKey);
            yield return null;
            Assert.IsFalse(UiText.Typing, "Escape let the code go");
            Assert.IsTrue(workbench.IsShowing, "and did not close the workbench as well");
            Assert.AreEqual(broken, Running.CodeShown, "nor took back what was typed");

            // Out again: the drawing, and no code.
            Assert.IsTrue(workbench.StepOut());
            yield return null;
            yield return null;
            Assert.IsFalse(code.gameObject.activeInHierarchy, "the code goes with the step out");
        }

        /// <summary>
        /// A first-time hint stands along the foot of the circuit's window, and the whole circuit is seen over it: the first
        /// thing a new student saw was a full adder with its last output under the strip. GOT IT, and it is back where it was.
        /// </summary>
        [UnityTest]
        public IEnumerator AHint_NeverStandsOnAFittedCircuit()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleNamed("Full adder"));
            workbench.SetDockHeight(5000f);   // the circuit's window as low as it goes, as a smaller screen has it
            yield return null;
            Assert.IsTrue(workbench.IsFitted, "sanity: opened fitted");
            Vector2[] Middles() => Top(workbench).Parts.Select(p => workbench.ScreenPointOf(MiddleOf(workbench, p.Id))).ToArray();
            Vector2[] before = Middles();

            for (int frame = 0; frame < 900 && workbench.HintShown == null; frame++)
                yield return null;
            Assert.IsNotNull(workbench.HintShown, "sanity: a hint came up");
            yield return null;
            yield return null;
            UnityEngine.UIElements.VisualElement strip = ShellPanel.Find<UnityEngine.UIElements.VisualElement>(WorkbenchPanel.LessonName);
            float top = ShellPanel.ScreenPointOf(strip).y + 0.5f * strip.worldBound.height;
            Assert.Less(before.Min(m => m.y), top, "sanity: the lowest part was where the strip came up");
            Assert.Greater(Middles().Min(m => m.y), top + 10f, "every part over the strip");
            Assert.IsTrue(workbench.IsFitted, "and it is the fit still, with no FIT to press");

            yield return Click(WorkbenchPanel.LessonButtonName);
            yield return null;
            Vector2[] after = Middles();
            for (int i = 0; i < before.Length; i++)
                Assert.Less((after[i] - before[i]).magnitude, 0.01f, "back where it was once the strip is down");
        }

        /// <summary>
        /// The code's box is the page's, laid over the drawings and the shell, and outlives the scene: a scene taken down with
        /// its code up takes the box down too. Left up, it lay over the next scene and took its clicks, which GitHub's run of
        /// every test in turn found at a controller's diagram.
        /// </summary>
        [UnityTest]
        public IEnumerator TheCodesBox_GoesWithTheScene()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleNamed("Written adder"));
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            Assert.IsTrue(workbench.StepInto(Top(workbench).Parts.OfType<BlockPart>().Single().Id));
            yield return null;
            yield return Click(WorkbenchPanel.DrawingSwitchName);
            yield return null;
            Assert.IsTrue(Running.CodeUp, "sanity: the code up");

            yield return TestScene.Clear();
            Assert.IsFalse(Running.CodeUp, "gone with its scene");
        }

        /// <summary>
        /// The 14g report: deleting code1's block left code1 in CODE and PARTS, with nothing to take it out. Its last block
        /// deleted says the module stays and how it goes; over its row in PARTS the status line says the same; a right-click
        /// there asks first, CANCEL keeps it, and the answer takes it out of PARTS and the CODE tab -- which Ctrl+Z undoes.
        /// </summary>
        [UnityTest]
        public IEnumerator AModuleWhoseLastBlockWent_IsDeletedFromPARTS_AfterAQuestion_AndCtrlZBringsItBack()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            Assert.IsTrue(workbench.Session.AddWrittenModule("code1").Done);
            CatalogEntry entry = PartsCatalog.For(workbench.Session.Project, workbench.Session.Module).Single(e => e.Module == "code1");
            int block = workbench.Session.Place(entry, new Placement(4, 0)).Id;
            yield return null;
            yield return null;
            string row = WorkbenchPanel.PartButtonName("block:code1");
            Assert.IsNotNull(ShellPanel.Find<UnityEngine.UIElements.Button>(row), "sanity: PARTS offers code1");

            // The last block of it deleted on the canvas: the module stays, and the bar's line says how it goes.
            yield return ClickAt(workbench, MiddleOf(workbench, block));
            CollectionAssert.AreEqual(new[] { block }, workbench.Editor.Selection.Parts.ToArray(), "sanity: the click selected the block");
            yield return Tap(_keyboard.deleteKey);
            Assert.IsEmpty(Top(workbench).Parts.OfType<BlockPart>(), "Delete took the block away");
            Assert.IsNotNull(workbench.Session.Project.Find("code1"), "and left its module, the player's code");
            StringAssert.Contains("right-click it in PARTS to delete it", workbench.ChipText);

            // Over its row, the status line names the gesture.
            Vector2 onRow = ShellPanel.ScreenPointOf(ShellPanel.Find<UnityEngine.UIElements.Button>(row));
            Move(_mouse.position, onRow);
            yield return null;
            yield return null;
            StringAssert.StartsWith("blocks:", workbench.StatusText);

            // A right-click asks first; CANCEL keeps it.
            Press(_mouse.rightButton);
            yield return null;
            Release(_mouse.rightButton);
            yield return null;
            Assert.IsTrue(workbench.Ask.IsOpen, "a right-click on the row asks");
            StringAssert.Contains("Delete the module code1? Its code goes with it", workbench.Ask.Question);
            yield return Click(AskMenu.NoItem);
            Assert.IsFalse(workbench.Ask.IsOpen);
            Assert.IsNotNull(workbench.Session.Project.Find("code1"), "CANCEL keeps it");

            // The answer takes it out of PARTS and the CODE tab.
            Move(_mouse.position, onRow);
            yield return null;
            Press(_mouse.rightButton);
            yield return null;
            Release(_mouse.rightButton);
            yield return null;
            yield return Click(AskMenu.YesItem);
            yield return null;
            Assert.IsNull(workbench.Session.Project.Find("code1"), "the answer deletes it");
            Assert.IsNull(ShellPanel.Find<UnityEngine.UIElements.Button>(row), "gone from PARTS");
            Assert.AreEqual(-1, workbench.Session.Listing.FileOf("code1"), "and from the CODE tab");
            StringAssert.Contains("Ctrl+Z brings it back", workbench.ChipText);

            Press(_keyboard.leftCtrlKey);
            yield return Tap(_keyboard.zKey);
            Release(_keyboard.leftCtrlKey);
            yield return null;
            yield return null;
            Assert.IsNotNull(workbench.Session.Project.Find("code1"), "Ctrl+Z brings it back");
            Assert.IsNotNull(ShellPanel.Find<UnityEngine.UIElements.Button>(row), "and PARTS offers it again");
        }

        /// <summary>A module in use is not deleted from PARTS: the right-click says where it is used instead of asking.</summary>
        [UnityTest]
        public IEnumerator AModuleInUse_RightClickedInPARTS_SaysWhereInsteadOfAsking()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            Assert.IsTrue(workbench.Session.AddWrittenModule("code1").Done);
            CatalogEntry entry = PartsCatalog.For(workbench.Session.Project, workbench.Session.Module).Single(e => e.Module == "code1");
            Assert.IsTrue(workbench.Session.Place(entry, new Placement(4, 0)).Done);
            yield return null;
            yield return null;

            Move(_mouse.position, ShellPanel.ScreenPointOf(ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.PartButtonName("block:code1"))));
            yield return null;
            Press(_mouse.rightButton);
            yield return null;
            Release(_mouse.rightButton);
            yield return null;
            Assert.IsFalse(workbench.Ask.IsOpen, "nothing to ask: it cannot go");
            StringAssert.Contains("my_circuit has a block of it", workbench.ChipText);
            Assert.IsNotNull(workbench.Session.Project.Find("code1"));
        }

        /// <summary>
        /// Every key of the workbench, each with its modifiers, pressed while a field has the keyboard: none of them does
        /// anything -- not to the document, the run, the view, the rows, or what is open -- since each is the field's.
        /// </summary>
        private IEnumerator EveryWorkbenchKeyDoesNothing(WorkbenchPanel workbench, string field)
        {
            Assert.IsTrue(UiText.Typing, $"sanity: {field} has the keyboard");
            Project before = workbench.Session.Project;
            int sample = workbench.Sample, rows = workbench.List.Lines.Count;
            double time = workbench.Time;
            float zoom = workbench.Zoom;
            string[] path = workbench.SteppedPath.ToArray();

            foreach (KeyBinding binding in WorkbenchKeys.All)
            {
                KeyControl key = _keyboard[(Key)System.Enum.Parse(typeof(Key), binding.Key)];
                if (binding.Ctrl)
                    Press(_keyboard.leftCtrlKey);
                if (binding.Shift)
                    Press(_keyboard.leftShiftKey);
                if (binding.Alt)
                    Press(_keyboard.leftAltKey);
                yield return null;   // the modifiers held first, as a hand holds them, so the key would act if it could
                yield return Tap(key);
                if (binding.Alt)
                    Release(_keyboard.leftAltKey);
                if (binding.Shift)
                    Release(_keyboard.leftShiftKey);
                if (binding.Ctrl)
                    Release(_keyboard.leftCtrlKey);
                yield return null;

                string said = $"{binding.Cap}, pressed while {field} had the keyboard, ";
                Assert.AreSame(before, workbench.Session.Project, said + "changed the document");
                Assert.IsTrue(workbench.IsOpen, said + "closed the workbench");
                Assert.AreEqual(sample, workbench.Sample, said + "changed the sample");
                CollectionAssert.AreEqual(path, workbench.SteppedPath, said + "stepped in or out");
                Assert.IsFalse(workbench.Playing, said + "played");
                Assert.AreEqual(time, workbench.Time, 1e-9, said + "moved the time");
                Assert.AreEqual(zoom, workbench.Zoom, said + "zoomed");
                Assert.AreEqual(rows, workbench.List.Lines.Count, said + "changed the rows");
                Assert.IsFalse(workbench.KeyMapPopup.IsOpen, said + "opened the keyboard map");
                Assert.IsFalse(workbench.Picker.IsOpen, said + "opened the add list");
                Assert.IsTrue(UiText.Typing, said + "took the keyboard from it");
            }
        }

        /// <summary>
        /// Ahmad's question (2026-10-27): is Ctrl+V the workbench's while code is typed? No -- while the code, or any field,
        /// has the keyboard, no key of the workbench does anything, Ctrl+V, C, X, A, Z and Y, Delete, Space and the arrows
        /// included; and the same Ctrl+V, with the code let go, pastes the parts copied, on the circuit.
        /// </summary>
        [UnityTest]
        public IEnumerator WhileAFieldHasTheKeyboard_NoWorkbenchKeyActs_AndCtrlVPastesPartsOnlyOnTheCircuit()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleNamed("Written adder"));
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            int add = Top(workbench).Parts.OfType<BlockPart>().Single().Id;

            // Something to paste: the block, copied on the circuit.
            yield return ClickAt(workbench, MiddleOf(workbench, add));
            Press(_keyboard.leftCtrlKey);
            yield return Tap(_keyboard.cKey);
            Release(_keyboard.leftCtrlKey);
            yield return null;

            // Inside it, the keyboard in its code: every key is the code's.
            yield return DoubleClick(workbench.ScreenPointOf(MiddleOf(workbench, add)));
            yield return null;
            workbench.Session.DrawCode(false);   // a written block opens as its drawing (Part 15h-4d): its code
            yield return null;
            CodeEditorView code = workbench.CodeView;
            code.GoTo(1, 1);
            yield return null;
            Assert.IsTrue(UiText.Typing, "sanity: the code has the keyboard");
            yield return EveryWorkbenchKeyDoesNothing(workbench, "the code");

            // And in a field of the shell's, RUN TO -- its own keyboard, asked of the shell: UiText.Typing is the code's as well,
            // which the Enter above left selected (it reached the code as the event system's submit, there being no platform
            // key for TextMesh Pro to take), so a click that never reached RUN TO passed every check until Escape (2026-11-11).
            yield return ClickAtScreen(ShellPanel.ScreenPointOf(ShellPanel.Find<UnityEngine.UIElements.TextField>(WorkbenchPanel.RunToField)));
            Assert.IsTrue(ShellPanel.Typing, "sanity: the click gave RUN TO the keyboard");
            yield return EveryWorkbenchKeyDoesNothing(workbench, "RUN TO");
            Press(_keyboard.escapeKey);
            ShellPanel.SendKey(ShellPanel.Find<UnityEngine.UIElements.TextField>(WorkbenchPanel.RunToField), KeyCode.Escape);
            yield return null;
            Release(_keyboard.escapeKey);
            // The field lets go a frame or two later (ShellTheme.Field); waited for, not counted, with a cap that fails loudly.
            for (int i = 0; i < 30 && UiText.Typing; i++)
                yield return null;
            Assert.IsFalse(UiText.Typing, "sanity: Escape let RUN TO go");

            // The same Ctrl+V on the circuit, nothing typed: the block copied is pasted.
            Press(_keyboard.leftAltKey);
            yield return null;
            yield return Tap(_keyboard.upArrowKey);
            Release(_keyboard.leftAltKey);
            yield return null;
            Assert.IsEmpty(workbench.SteppedPath, "sanity: stepped back out to the circuit");
            Press(_keyboard.leftCtrlKey);
            yield return null;
            yield return Tap(_keyboard.vKey);
            Release(_keyboard.leftCtrlKey);
            yield return null;
            Assert.AreEqual(2, Top(workbench).Parts.OfType<BlockPart>().Count(), "Ctrl+V on the circuit pastes the block copied");
        }

        /// <summary>+ CODE (Part 12d) asks for a name, makes the module from its template, and puts a block of it in hand to place.</summary>
        [UnityTest]
        public IEnumerator PlusCode_AsksForAName_AndPutsABlockOfItInHand()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();

            yield return Click(WorkbenchPanel.NewCodeBlockName);
            yield return null;
            WaveRenameField name = workbench.CodeNameField;
            Assert.IsTrue(name.IsOpen, "it asks for a name first");
            Assert.AreEqual("code1", name.Field.value, "offering a free one");

            name.Field.value = "adder";
            Press(_keyboard.enterKey);
            ShellPanel.SendKey(name.Field, KeyCode.Return);
            yield return null;
            Release(_keyboard.enterKey);
            yield return null;
            yield return null;

            Assert.IsFalse(name.IsOpen);
            Module adder = workbench.Session.Project.Find("adder");
            Assert.IsNotNull(adder, "Enter made the module");
            Assert.AreEqual(WrittenModules.Template("adder"), adder.Source, "written, from the template");
            Assert.AreEqual("adder", workbench.Editor.InHand?.Module, "and a block of it is in hand");
            Assert.IsNotNull(ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.PartButtonName("block:adder")), "PARTS offers it");

            yield return ClickAt(workbench, new BoardPoint(4, 0));
            BlockPart placed = Top(workbench).Parts.OfType<BlockPart>().SingleOrDefault();
            Assert.IsNotNull(placed, "a click places it");
            CollectionAssert.AreEqual(new[] { "a", "y" }, placed.Pins(workbench.Session.Project).Select(p => p.Name), "its pins its header's");
        }

        /// <summary>
        /// The dock's CODE tab (Part 12e): the module shown as it prints, a chip a file; a gate placed is in it at once; a chip
        /// shows another file; stepping inside a block, the code follows the module shown; WAVES puts it away.
        /// </summary>
        [UnityTest]
        public IEnumerator TheCodeTab_ShowsTheModuleAsItPrints_AndFollowsTheDrawing()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleNamed("Full adder"));
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;

            yield return Click(WorkbenchPanel.CodeTabName);
            Assert.IsTrue(workbench.CodeShown);
            Assert.IsTrue(workbench.ListingView.gameObject.activeInHierarchy, "the code over the dock");
            Assert.AreEqual("full_adder", workbench.ListingCaption, "the module the circuit's window shows");
            StringAssert.Contains("module full_adder", workbench.ListingView.Text);
            Assert.AreEqual(4, workbench.ListingChips, "the cells, the half adder, the full adder, the testbench");

            var ids = new System.Collections.Generic.List<int>();
            yield return Place(workbench, "and", new BoardPoint(6, -4), ids);
            yield return null;
            StringAssert.Contains(Top(workbench).FindPart(ids[0]).Name, workbench.ListingView.Text, "a gate placed is in the code at once");

            yield return Click(WorkbenchPanel.CodeFileChip("TESTBENCH"));
            Assert.AreEqual("TESTBENCH", workbench.ListingCaption);
            StringAssert.Contains("initial", workbench.ListingView.Text, "the testbench made from the stimulus");

            // An edit draws the stage again, and its replay taking over draws it again: the file chosen stays.
            yield return Place(workbench, "or", new BoardPoint(10, -4), ids);
            workbench.Session.Finish();
            yield return null;
            yield return null;
            Assert.AreEqual("TESTBENCH", workbench.ListingCaption, "an edit and its replay keep the file chosen");

            Assert.IsTrue(workbench.StepInto(Top(workbench).FindPart("h1").Id));
            yield return null;
            Assert.AreEqual("half_adder", workbench.ListingCaption, "stepping inside, the code follows the module shown");
            Assert.IsTrue(workbench.StepOut());

            yield return Click(WorkbenchPanel.WavesTabName);
            Assert.IsFalse(workbench.CodeShown);
            Assert.IsFalse(workbench.ListingView.gameObject.activeInHierarchy, "WAVES puts the code away");
        }

        /// <summary>
        /// Over its library's gate budget, the TRANSCRIPT says so as a warning (Part 14g, Ahmad's choice), in the TIMING tab's
        /// own count; a click on the warning opens the TIMING tab, where the gates are counted by kind.
        /// </summary>
        [UnityTest]
        public IEnumerator OverTheGateBudget_TheTranscriptWarns_AndAClickOpensTiming()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleNamed("Full adder"));
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            Assert.IsTrue(workbench.Session.SetLibrary(GateLibrary.CourseCells(1) with { GateBudget = 4 }).Done);
            yield return null;
            yield return null;

            workbench.ShowTranscript();
            yield return null;
            string over = workbench.Session.OverBudget;
            Assert.IsNotNull(over, "sanity: the full adder's five gates are over a budget of four");
            int line = -1;
            for (int i = 0; i < workbench.Transcript.Lines.Count; i++)
                if (workbench.Transcript.Lines[i].Text == over)
                    line = i;
            Assert.GreaterOrEqual(line, 0, "the TRANSCRIPT lists the warning");
            Assert.AreEqual(TranscriptSeverity.Warning, workbench.Transcript.Lines[line].Severity);

            workbench.ActOnTranscript(line);
            yield return null;
            Assert.IsTrue(workbench.TimingShown, "a click on it opens the TIMING tab");
        }

        /// <summary>A pointer pressed on <paramref name="element"/>'s middle, as UI Toolkit hands it on.</summary>
        private static void Press(UnityEngine.UIElements.VisualElement element)
        {
            using (var down = new UnityEngine.UIElements.PointerDownEvent { clickCount = 1, position = element.worldBound.center })
            {
                down.target = element;
                element.SendEvent(down);
            }
        }

        /// <summary>An <paramref name="bits"/>-bit ripple adder, gate by gate: paths of every length, and one longer than any row.</summary>
        private static string RippleAdder(int bits)
        {
            var s = new System.Text.StringBuilder("module add(input logic cin");
            for (int i = 0; i < bits; i++)
                s.Append(", input logic a" + i + ", input logic b" + i);
            for (int i = 0; i < bits; i++)
                s.Append(", output logic s" + i);
            s.Append(", output logic cout);\n");
            for (int i = 0; i <= bits; i++)
                s.Append("    wire c" + i + ";\n");
            for (int i = 0; i < bits; i++)
                s.Append("    wire t" + i + ", u" + i + ", v" + i + ";\n");
            s.Append("    buf g0(c0, cin);\n");
            for (int i = 0; i < bits; i++)
                s.Append($"    xor x{i}(t{i}, a{i}, b{i});\n    xor y{i}(s{i}, t{i}, c{i});\n    and p{i}(u{i}, a{i}, b{i});\n    and q{i}(v{i}, t{i}, c{i});\n    or r{i}(c{i + 1}, u{i}, v{i});\n");
            s.Append("    buf g1(cout, c" + bits + ");\nendmodule\n");
            return s.ToString();
        }

        /// <summary>
        /// TIMING's rows fold (Part 15h): a 16-bit adder's paths start shut under PATHS's arrow, and a press on it opens them
        /// and picks nothing; the critical path, longer than its row, opens onto the rows under it, its label and numbers on
        /// its own row and its text running on; and a press on a row picks its line, a row it runs on to included. Ahmad's
        /// imported ALU listed two hundred paths, each cut short (2026-10-28).
        /// </summary>
        [UnityTest]
        public IEnumerator TheTimingTab_FoldsManyPathsUnderAnArrow_AndOpensALongLine()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.Import(new[] { new SourceFile("add.sv", RippleAdder(16)) });
            yield return null;
            workbench.ShowTiming();
            yield return null;
            yield return null;

            TimingView timing = workbench.Timing;
            Assert.IsNull(workbench.Measuring, "sanity: 33 inputs are too many to measure, so nothing moves under the test");
            int paths = timing.Lines.ToList().FindIndex(l => l.Label == "PATHS");
            Assert.Greater(TimingFold.Under(timing.Lines, paths), TimingFold.ShutPast, "sanity: more paths than open to begin with");
            int header = workbench.TimingRows.ToList().FindIndex(r => r.Line == paths);
            Assert.AreEqual(TimingArrow.Shut, workbench.TimingRows[header].Arrow, "many paths start shut");
            Assert.IsFalse(workbench.TimingRows.Any(r => r.Line > paths), "and none of them is a row");
            UnityEngine.UIElements.VisualElement arrow = ShellPanel.Find<UnityEngine.UIElements.VisualElement>(WorkbenchPanel.TimingArrowName + header);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.Flex, arrow.resolvedStyle.display, "its arrow drawn");

            int picked = workbench.TimingPicked;
            Press(arrow);
            yield return null;
            yield return null;
            Assert.AreEqual(TimingArrow.Open, workbench.TimingRows[header].Arrow, "the arrow opens it");
            Assert.IsTrue(workbench.TimingRows.Any(r => r.Line == paths + 1), "its paths rows");
            Assert.AreEqual(picked, workbench.TimingPicked, "and a press on the arrow picks nothing");
            Press(ShellPanel.Find<UnityEngine.UIElements.VisualElement>(WorkbenchPanel.TimingRowName + (header + 1)));
            yield return null;
            Assert.AreEqual(paths + 1, workbench.TimingPicked, "a press on a path's row picks it");

            // The critical path, the first row, is longer than any row: its arrow opens it onto the rows under it.
            int critical = timing.Critical;
            Assert.AreEqual(0, workbench.TimingRows.ToList().FindIndex(r => r.Line == critical), "sanity: the critical path is the first row");
            Assert.AreEqual(TimingArrow.Shut, workbench.TimingRows[0].Arrow, "longer than its row, so it opens");
            Press(ShellPanel.Find<UnityEngine.UIElements.VisualElement>(WorkbenchPanel.TimingArrowName + "0"));
            yield return null;
            yield return null;
            int runsOn = workbench.TimingRows.Count(r => r.Line == critical);
            Assert.Greater(runsOn, 1, "opened onto the rows under it");
            string LabelOf(int row) => UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Label>(ShellPanel.Find<UnityEngine.UIElements.VisualElement>(WorkbenchPanel.TimingRowName + row), "label").text;
            string NumbersOf(int row) => UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Label>(ShellPanel.Find<UnityEngine.UIElements.VisualElement>(WorkbenchPanel.TimingRowName + row), "numbers").text;
            Assert.AreEqual("CRITICAL PATH", LabelOf(0), "its label on its own row");
            Assert.AreEqual(timing.Lines[critical].Numbers, NumbersOf(0), "and its numbers");
            Assert.AreEqual("", LabelOf(1), "not on the rows it runs on to");
            Assert.AreEqual("", NumbersOf(1));

            // A press on a row the critical path runs on to picks it again.
            Press(ShellPanel.Find<UnityEngine.UIElements.VisualElement>(WorkbenchPanel.TimingRowName + "1"));
            yield return null;
            Assert.AreEqual(critical, workbench.TimingPicked, "a row a line runs on to picks the line");
        }

        /// <summary>
        /// The dock's TIMING tab (Part 14b): the full adder's critical path picked and lit from the start -- a to cout through
        /// both blocks and the OR -- another path picked lighting its own, the light following the drawing inside a block, and
        /// another tab putting it out. Then the counter: its minimum period, 3, moves to 5 with its register's clock to Q of 2,
        /// typed in the register's quick field.
        /// </summary>
        [UnityTest]
        public IEnumerator TheTimingTab_LightsThePathPicked_AndFollowsARegistersClockToQ()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleNamed("Full adder"));
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            Assert.AreEqual(0, workbench.Overlay.PathParts.Count, "sanity: nothing lit before the tab");

            yield return Click(WorkbenchPanel.TimingTabName);
            Assert.IsTrue(workbench.TimingShown);
            TimingView timing = workbench.Timing;
            Assert.AreEqual(timing.Critical, workbench.TimingPicked, "the critical path, picked to begin with");
            StringAssert.StartsWith("a → cout", timing.Lines[timing.Critical].Text);
            Assert.AreEqual(3, workbench.Overlay.PathParts.Count, "h1, h2 and the OR lit");
            Assert.AreEqual(3, workbench.Overlay.PathPorts.Count, "and a, b and cout: a to cout and b to cout are one line, both lit");
            Assert.IsNotNull(ShellPanel.Find<UnityEngine.UIElements.VisualElement>(WorkbenchPanel.TimingRowName + "0"), "its lines on screen");

            int toS = timing.Lines.ToList().FindIndex(l => l.CanPick && l.Text.StartsWith("a → s"));
            Assert.Greater(toS, 0, "sanity: a path to s is listed");
            workbench.PickTiming(toS);
            yield return null;
            yield return null;
            Assert.AreEqual(2, workbench.Overlay.PathParts.Count, "a to s is the two blocks, through both XORs");

            Assert.IsTrue(workbench.StepInto(Top(workbench).FindPart("h1").Id));
            yield return null;
            yield return null;
            Assert.AreEqual(1, workbench.Overlay.PathParts.Count, "inside h1, the XOR it passes through");
            Assert.IsTrue(workbench.StepOut());
            yield return null;

            yield return Click(WorkbenchPanel.WavesTabName);
            yield return null;
            Assert.AreEqual(0, workbench.Overlay.PathParts.Count, "another tab puts the light out");
            Assert.IsNull(workbench.Editor.Path);

            workbench.ShowSample(SampleNamed("Counter"));
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            yield return Click(WorkbenchPanel.TimingTabName);
            string unit = workbench.Session.Project.Settings?.TimeUnit ?? BitSorter.SystemVerilog.TimeUnits.Default;
            Assert.AreEqual("3 " + unit, workbench.Timing.Lines.Single(l => l.Label == "MINIMUM PERIOD").Numbers);

            RegisterPart register = Top(workbench).Parts.OfType<RegisterPart>().Single();
            yield return DoubleClick(workbench.ScreenPointOf(MiddleOf(workbench, register.Id)));
            Assert.IsTrue(workbench.InspectorType("tcq", "2"));
            workbench.InspectorApply();
            Assert.IsNull(workbench.InspectorRefusal);
            yield return UntilReplayed(workbench);
            yield return null;
            Assert.AreEqual(2, ((RegisterPart)Top(workbench).FindPart(register.Id)).Tcq);
            Assert.AreEqual("5 " + unit, workbench.Timing.Lines.Single(l => l.Label == "MINIMUM PERIOD").Numbers, "clock to Q 2 + logic 3");
        }

        /// <summary>
        /// The measured worst and STEP TEST (Part 14c): the TIMING tab measures the full adder while it is up, a slice a frame,
        /// and lays the slowest seen beside its critical path -- 4, as computed; STEP TEST makes the stimulus a step test, one
        /// undo step.
        /// </summary>
        [UnityTest]
        public IEnumerator TheTimingTab_MeasuresTheWorst_AndSTEPTESTMakesTheStimulus()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleNamed("Full adder"));
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;

            yield return Click(WorkbenchPanel.TimingTabName);
            Assert.IsNotNull(workbench.Measuring, "a full adder is measured");
            for (int frame = 0; frame < 600 && !workbench.Measuring.Done; frame++)
                yield return null;
            Assert.IsTrue(workbench.Measuring.Done, "measured within the cap");
            yield return null;

            string unit = workbench.Session.Project.Settings?.TimeUnit ?? BitSorter.SystemVerilog.TimeUnits.Default;
            Assert.AreEqual("4 " + unit, workbench.Timing.Lines.Single(l => l.Label == "MEASURED WORST").Numbers);
            StringAssert.StartsWith("Measured", workbench.TimingSays);

            StepMeasure measured = workbench.Measuring;
            yield return Click(WorkbenchPanel.StepTestName);
            Assert.AreEqual(42, workbench.Session.Project.Stimulus.End, "each input up and down, 6 to settle");
            yield return UntilReplayed(workbench);
            Assert.AreSame(measured, workbench.Measuring, "STEP TEST changes no gate: what was measured stands");
            Assert.AreEqual("4 " + unit, workbench.Timing.Lines.Single(l => l.Label == "MEASURED WORST").Numbers, "and is still shown");
            workbench.UndoEdit();
            yield return null;
            Assert.AreEqual(WorkbenchSamples.FullAdderEnd, workbench.Session.Project.Stimulus.End, "and one undo puts the stimulus back");
        }

        /// <summary>
        /// Gate-library mode (Part 14d): COURSE CELLS from the LIBRARY menu holds the full adder to the course's cells --
        /// PARTS offers no MUX nor BUFIF1, a gate placed is its cell, and taking out XOR, which the design is built of, is
        /// refused with the rules' words on the chip, the library as it was.
        /// </summary>
        [UnityTest]
        public IEnumerator TheLibrary_HoldsTheDesignToItsCells()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleNamed("Full adder"));
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            Assert.IsNotNull(ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.PartButtonName("mux")), "sanity: a MUX in PARTS before");

            yield return Click(WorkbenchPanel.TimingTabName);
            yield return Click(WorkbenchPanel.LibraryButtonName);
            Assert.IsTrue(workbench.LibraryMenu.IsOpen);
            yield return Click(LibraryMenu.CourseItem);
            yield return null;
            Assert.AreEqual(GateLibrary.CourseCellsName, workbench.Session.Project.Settings.Library.Name);
            Assert.IsNull(ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.PartButtonName("mux")), "no MUX in PARTS: no cell");
            Assert.IsNull(ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.PartButtonName("bufif1")), "nor a tri-state");
            Assert.IsNotNull(ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.PartButtonName("nand")), "a NAND is");

            var ids = new System.Collections.Generic.List<int>();
            yield return Place(workbench, "nand", new BoardPoint(10, -4), ids);
            GatePart nand = (GatePart)Top(workbench).FindPart(ids[0]);
            long delay = workbench.Session.Project.Settings.DefaultGateDelay;
            Assert.AreEqual((2, delay, delay), (nand.Inputs, nand.Rise, nand.Fall), "the library's NAND2");

            yield return Click(WorkbenchPanel.LibraryButtonName);
            yield return Click(LibraryMenu.KindItem + BitSorter.Sim.GateKind.Xor);
            StringAssert.Contains("which the library has no cell for", workbench.ChipText, "refused, in the rules' words");
            Assert.IsTrue(workbench.Session.Project.Settings.Library.Allows(BitSorter.Sim.GateKind.Xor), "and the library as it was");
        }

        /// <summary>
        /// A notice too long for the chip's one line is shown whole, on the lines it needs, over the timeline's row. COURSE
        /// CELLS refused on the reference, which has a BUFIF1, names every cell the library has, and the chip cut it off
        /// after NAND2 (the Part 14g browser smoke test). A line that fits keeps the chip as it was.
        /// </summary>
        [UnityTest]
        public IEnumerator ANoticeTooLongForOneLine_IsShownWhole_OnTheLinesItNeeds()
        {
            const float OneLine = 26f;
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleNamed("Reference"));
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            UnityEngine.UIElements.VisualElement chip = workbench.Chip;
            Assert.AreEqual(OneLine, chip.layout.height, 0.5f, "sanity: one line, as it was");

            yield return Click(WorkbenchPanel.TimingTabName);
            yield return Click(WorkbenchPanel.LibraryButtonName);
            yield return Click(LibraryMenu.CourseItem);
            yield return null;
            yield return null;
            StringAssert.Contains("which the library has no cell for: it has INV, BUF", workbench.ChipText, "sanity: COURSE CELLS refused, the cells named");

            Assert.Greater(chip.layout.height, OneLine + 10f, "the whole refusal, on the lines it needs, where it was cut off");
            var words = UnityEngine.UIElements.UQueryExtensions.Q<UnityEngine.UIElements.Label>(chip);
            Vector2 needs = words.MeasureTextSize(words.text, words.contentRect.width, UnityEngine.UIElements.VisualElement.MeasureMode.Exactly,
                0f, UnityEngine.UIElements.VisualElement.MeasureMode.Undefined);
            Assert.LessOrEqual(needs.y, words.contentRect.height + 0.5f, "every line of it inside the chip");
            UnityEngine.UIElements.VisualElement root = chip.parent.parent;
            Assert.Greater(root.IndexOf(chip.parent), root.IndexOf(UnityEngine.UIElements.UQueryExtensions.Q(root, "timeline")), "drawn over the timeline's row");
            Assert.AreEqual(UnityEngine.UIElements.PickingMode.Ignore, chip.pickingMode, "and taking no clicks, so the slider under it still does");
        }

        /// <summary>
        /// Two code fields at once (Part 12e): a plain click in the read-only listing leaves the workbench its keys, since it
        /// draws no caret to say it has them; a drag selects and keeps them for Ctrl+C; and a click from there into a written
        /// block's code leaves the keyboard with the code -- the listing lets go of itself alone.
        /// </summary>
        [UnityTest]
        public IEnumerator TheListingKeepsTheKeysOnlyWhileTextIsSelected_AndGivesThemToTheCodeClicked()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleNamed("Written adder"));
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            Assert.IsTrue(workbench.StepInto(Top(workbench).Parts.OfType<BlockPart>().Single().Id));
            workbench.Session.DrawCode(false);   // a written block opens as its drawing (Part 15h-4d): its code
            workbench.ShowCode();
            yield return null;
            yield return null;
            CodeListingView listing = workbench.ListingView;
            CodeEditorView code = workbench.CodeView;
            Assert.AreEqual("add4", workbench.ListingCaption, "sanity: the written block's own file");
            Rect text = WorldRect(listing.Field.textViewport);

            yield return ClickAtScreen(new Vector2(text.xMin + 40f, text.yMax - 12f));
            yield return null;
            Assert.IsFalse(UiText.Typing, "a plain click in the read-only listing leaves the workbench its keys");

            Move(_mouse.position, new Vector2(text.xMin + 10f, text.yMax - 12f));
            yield return null;
            Press(_mouse.leftButton);
            yield return null;
            Move(_mouse.position, new Vector2(text.xMin + 300f, text.yMax - 70f));
            yield return null;
            yield return null;
            Release(_mouse.leftButton);
            yield return null;
            yield return null;
            Assert.AreNotEqual(listing.Field.selectionStringAnchorPosition, listing.Field.selectionStringFocusPosition, "a drag selected some of the file");
            Assert.IsTrue(UiText.Typing, "and keeps the keys while it is selected, for Ctrl+C");

            // The code is the page's own box, so a click on it is the page's: the workbench is told that the box has the keyboard.
            code.GoTo(1, 1);
            yield return null;
            yield return null;
            Assert.IsTrue(UiText.Typing, "the workbench's keys stay off while the code has the keyboard");
        }

        /// <summary>
        /// The code is set in IBM Plex Mono, which ships with the game beside Plex Sans (Part 12f), rather than in a face the
        /// computer may not have; and a shell popup open is known, for the browser's code editor to hide under.
        /// </summary>
        [UnityTest]
        public IEnumerator TheCodesFace_ShipsWithTheGame_AndAPopupOpenIsKnown()
        {
            yield return TestScene.Load();
            yield return OpenTheReference();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            Assert.IsNotNull(ShellFonts.Mono, "the scene holds IBM Plex Mono, so every build ships it");
            Assert.AreEqual("IBMPlexMono-Regular", CodeFont.Asset.sourceFontFile.name, "and the code is set in it");

            Assert.IsFalse(ShellPopup.AnyOpen, "sanity: no popup up");
            yield return RightClickAt(workbench, MiddleOf(workbench, Top(workbench).Parts.First(p => p is GatePart).Id));
            Assert.IsTrue(ShellPopup.AnyOpen, "the canvas's menu is a popup open");
            yield return Tap(_keyboard.escapeKey);
            yield return null;
            Assert.IsFalse(ShellPopup.AnyOpen, "and closed, none is");
        }

        /// <summary>
        /// FILE (Part 13a): its menu's EXPORT PROJECT saves the document as a zip of every file it prints as and a run.do, in
        /// the Exports folder -- redirected while a test runs, as every export is.
        /// </summary>
        [UnityTest]
        public IEnumerator FileExportProject_SavesAZipOfTheFilesAndARunScript()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleNamed("Full adder"));
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;

            yield return Click(WorkbenchPanel.FileButton);
            Assert.IsTrue(workbench.FileMenu.IsOpen, "FILE opens its menu");
            yield return Click(FileMenu.ActionItem + FileAction.ExportProject);
            Assert.IsFalse(workbench.FileMenu.IsOpen, "and a choice closes it");

            string path = System.IO.Path.Combine(FileSaver.Folder, WaveExport.FileName("Full adder", "zip"));
            Assert.IsTrue(System.IO.File.Exists(path), path);
            byte[] zip = System.IO.File.ReadAllBytes(path);
            Assert.AreEqual(new byte[] { 0x50, 0x4B, 0x03, 0x04 }, zip.Take(4).ToArray(), "a zip");
            string bytes = System.Text.Encoding.UTF8.GetString(zip);
            StringAssert.Contains("full_adder/" + ProjectExport.RunScript, bytes, "with the script, stored as it reads");
            StringAssert.Contains("vsim -voptargs=+acc work.full_adder_tb", bytes);
            StringAssert.Contains("module full_adder", bytes);
        }

        /// <summary>
        /// EXPORT PROJECT hands over the code on screen (Part 13a). Code typed into a written block and not yet applied is
        /// applied first, as the editor would after its pause, and code that cannot apply is refused with what is wrong with
        /// it -- never exported as the last text that worked, which is older than what the student is looking at.
        /// </summary>
        [UnityTest]
        public IEnumerator FileExportProject_ExportsTheCodeOnScreen_AndRefusesCodeThatDoesNotApply()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleNamed("Written adder"));
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            Assert.IsTrue(workbench.StepInto(Top(workbench).Parts.OfType<BlockPart>().Single().Id));
            workbench.Session.DrawCode(false);   // a written block opens as its drawing (Part 15h-4d): its code
            yield return null;
            CodeDocument code = workbench.Session.Code;
            Assert.IsNotNull(code, "sanity: the written block's code is on screen");
            Assert.IsFalse(code.Pending, "sanity: and is the document's");
            string path = System.IO.Path.Combine(FileSaver.Folder, WaveExport.FileName("Written adder", "zip"));
            Assert.IsNotNull(FileSaver.Redirected, "sanity: the Exports folder is the test's scratch one, never the player's");
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);   // an earlier run's, in the scratch folder

            // The editor's clock is the game's in milliseconds. Typed a minute ahead of it, the text is "just typed" however
            // many frames the menu takes, so the pause never runs out and applies it before the export looks.
            double justTyped = Time.timeAsDouble * 1000.0 + 60000.0;
            string typed = WorkbenchSamples.AdderSource.Replace("= a + b;", "= {1'b0, a ^ b};");
            string broken = typed.Replace("a ^ b", "a ^ ");

            // Typed with a fault, and not applied: refused, and nothing saved.
            code.Type(broken, justTyped);
            Assert.IsTrue(code.Pending, "sanity: on screen, not the document's");
            yield return Click(WorkbenchPanel.FileButton);
            yield return Click(FileMenu.ActionItem + FileAction.ExportProject);
            yield return null;
            Assert.IsFalse(System.IO.File.Exists(path), "code on screen that does not apply is not exported as the last that did");
            StringAssert.Contains("does not apply", workbench.ChipText, "and the chip says so");
            Assert.AreEqual(WorkbenchSamples.AdderSource, AdderText(workbench), "the document keeps the last code that worked");

            // Typed and not applied yet: applied, then exported.
            code.Type(typed, justTyped);
            Assert.AreEqual(WorkbenchSamples.AdderSource, AdderText(workbench), "sanity: not applied yet");
            yield return Click(WorkbenchPanel.FileButton);
            yield return Click(FileMenu.ActionItem + FileAction.ExportProject);

            Assert.IsTrue(System.IO.File.Exists(path), path);
            string bytes = System.Text.Encoding.UTF8.GetString(System.IO.File.ReadAllBytes(path));
            StringAssert.Contains("assign #3 {cout, s} = {1'b0, a ^ b};", bytes, "the code on screen is in the file");
            StringAssert.DoesNotContain("= a + b;", bytes, "not the last code that applied before it");
            Assert.AreEqual(typed, AdderText(workbench), "applied on the way out");
            Assert.IsFalse(workbench.Session.Code.Pending);
        }

        private const string ImportedMux =
            "module mux2 (input logic a, input logic b, input logic s, output logic y);\n" +
            "    logic s_n, n0, n1;\n" +
            "    INV   #(.Tpdlh(2), .Tpdhl(1)) g0 (.A(s), .Z(s_n));\n" +
            "    NAND2 #(.Tpdlh(3), .Tpdhl(2)) g1 (.A(a), .B(s_n), .Z(n0));\n" +
            "    NAND2 #(.Tpdlh(3), .Tpdhl(2)) g2 (.A(b), .B(s), .Z(n1));\n" +
            "    NAND2 #(.Tpdlh(3), .Tpdhl(2)) g3 (.A(n0), .B(n1), .Z(y));\n" +
            "endmodule\n";

        private const string ImportedMuxBench =
            "module mux2_tb;\n" +
            "    logic a, b, s, y;\n" +
            "    mux2 dut (.a(a), .b(b), .s(s), .y(y));\n" +
            "    initial begin\n" +
            "        a = 0; b = 1; s = 0;\n" +
            "        #10 s = 1;\n" +
            "        #10 $display(\"y is %b\", y);\n" +
            "        $stop;\n" +
            "    end\n" +
            "endmodule\n";

        /// <summary>
        /// The files of a project put in the Import folder -- redirected while a test runs -- which is emptied first: the folder a
        /// test's import chooses, as the player chooses any folder in Windows' Open dialog (5.1), and where COMPARE finds a dump.
        /// </summary>
        private static void PutInTheImportFolder(params (string Name, string Text)[] files)
        {
            Assert.IsNotNull(FileImport.Redirected, "sanity: the Import folder is the test's scratch one, never the player's");
            if (System.IO.Directory.Exists(FileImport.Folder))
                System.IO.Directory.Delete(FileImport.Folder, true);
            System.IO.Directory.CreateDirectory(FileImport.Folder);
            foreach ((string name, string text) in files)
            {
                string path = System.IO.Path.Combine(FileImport.Folder, name);
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                System.IO.File.WriteAllText(path, text);
            }
        }

        /// <summary>
        /// FILE, IMPORT A PROJECT'S FOLDER reads the folder chosen as a circuit of its own, named after its project (Part 13d,
        /// 15a; any folder on a desktop since 5.1): the testbench runs the design as written, what the import said is in the
        /// TRANSCRIPT with its file and line, and a file that does not read is named there.
        /// </summary>
        [UnityTest]
        public IEnumerator FileImport_BringsTheProjectInAsACircuit_RunByItsTestbench()
        {
            PutInTheImportFolder(("mux2.sv", ImportedMux), ("mux2_tb.sv", ImportedMuxBench), ("broken.sv", "module broken (input a;\nendmodule\n"),
                (".git/HEAD", "ref: refs/heads/main\n"), (".git/config", "[core]\n"));
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;

            yield return Click(WorkbenchPanel.FileButton);
            Assert.IsTrue(workbench.FileMenu.Offers(FileAction.ImportPickedFolder) && workbench.FileMenu.Offers(FileAction.ImportFiles),
                "a desktop offers the folder and the files, chosen in Windows' Open dialog, as a browser does");
            SaveGuard.AnswerTheNextChoice(FileImport.Folder);
            yield return Click(FileMenu.ActionItem + FileAction.ImportPickedFolder);
            Assert.AreEqual(true, SaveGuard.AskedForAFolder, "the dialog was asked for a folder");
            Assert.IsFalse(workbench.Ask.IsOpen, "an import asks nothing: it touches no circuit already there");
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;

            Assert.AreEqual(0, workbench.Sample, "a circuit, not a sample");
            Assert.AreEqual(BitSorter.ViewModel.Documents.KeyOf("mux2"), workbench.DocumentKey, "named after its project");
            Assert.AreEqual("mux2_tb", workbench.Session.Project.Bench);
            Assert.AreEqual("mux2", workbench.Session.Project.Top);
            Assert.AreEqual("mux2_tb.dut", workbench.Session.Run.Model.Layout.DesignPath);
            Assert.AreEqual(20, workbench.Session.Run.Model.End, "shown to where the testbench stops");

            workbench.ShowTranscript();
            yield return null;
            Assert.IsTrue(workbench.Transcript.Lines.Any(l => l.Severity == TranscriptSeverity.Error && l.Text.Contains("broken.sv:1:")),
                "the file that did not read, named with its line");
            Assert.IsTrue(workbench.Transcript.Lines.Any(l => l.Text == "y is 1"), "and what the testbench printed: s is 1 by then, so y is b");
            Assert.IsEmpty(workbench.Session.Project.Files, "a hidden folder's files, .git's, are not the project's");

            Assert.IsTrue(workbench.Session.SetUnit("ns").Done);
            yield return null;
            Assert.IsFalse(workbench.Transcript.Lines.Any(l => l.Text.Contains("broken.sv:")), "what the import said goes with the first edit");
        }

        /// <summary>
        /// FILE, IMPORT A PROJECT'S FILES (5.1 on a desktop): the files chosen in Windows' Open dialog, from a folder anywhere,
        /// come in as a project, each by its name.
        /// </summary>
        [UnityTest]
        public IEnumerator FilesChosen_ComeInAsAProject_EachByItsName()
        {
            PutInTheImportFolder(("deep/inside/mux2.sv", ImportedMux), ("deep/inside/mux2_tb.sv", ImportedMuxBench));
            string inside = System.IO.Path.Combine(FileImport.Folder, "deep", "inside");
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;

            yield return Click(WorkbenchPanel.FileButton);
            SaveGuard.AnswerTheNextChoice(System.IO.Path.Combine(inside, "mux2.sv"), System.IO.Path.Combine(inside, "mux2_tb.sv"));
            yield return Click(FileMenu.ActionItem + FileAction.ImportFiles);
            Assert.AreEqual(false, SaveGuard.AskedForAFolder, "the dialog was asked for files");
            yield return null;

            Assert.AreEqual(BitSorter.ViewModel.Documents.KeyOf("mux2"), workbench.DocumentKey, "a circuit of its own, named after its project");
            Assert.AreEqual("mux2_tb", workbench.Session.Project.Bench, "run by its testbench");
            Assert.AreEqual("mux2", workbench.Session.Project.Top);
        }

        /// <summary>
        /// An import whose dialog is cancelled -- the folder's or the files' -- changes nothing: the circuit open stays open, as it
        /// was, and nothing is said. The two tests above are its pair: the same clicks, answered, do import.
        /// </summary>
        [UnityTest]
        public IEnumerator AnImportCancelled_ChangesNothing()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.Pause();
            workbench.Session.Finish();   // the run settled, so the chip says one thing until something is said
            yield return null;
            string key = workbench.DocumentKey;
            Project before = workbench.Session.Project;
            string chip = workbench.ChipText;

            foreach (FileAction action in new[] { FileAction.ImportPickedFolder, FileAction.ImportFiles })
            {
                yield return Click(WorkbenchPanel.FileButton);
                yield return Click(FileMenu.ActionItem + action);   // the guard cancels every import a test does not answer
                yield return null;
                Assert.AreEqual(action == FileAction.ImportPickedFolder, SaveGuard.AskedForAFolder, $"{action}: the dialog was asked");
                Assert.AreEqual(key, workbench.DocumentKey, $"{action}: the circuit open stays open");
                Assert.AreSame(before, workbench.Session.Project, $"{action}: as it was");
                Assert.AreEqual(chip, workbench.ChipText, $"{action}: and nothing is said");
            }
        }

        /// <summary>
        /// A folder chosen that cannot make a project is refused, saying why: one with nothing in it, and one with more files
        /// than an import takes -- a folder chosen a level too high, Documents or a drive, whose walk stops as soon as it is
        /// past the limit.
        /// </summary>
        [UnityTest]
        public IEnumerator AFolderChosenEmpty_OrALevelTooHigh_IsRefused_SayingWhy()
        {
            var many = new System.Collections.Generic.List<(string, string)>();
            for (int i = 0; i < ProjectImporter.MaxFiles + 40; i++)
                many.Add(($"project{i % 7}/file{i}.sv", "// nothing\n"));
            PutInTheImportFolder(many.ToArray());
            string empty = System.IO.Path.Combine(FileImport.Folder, "empty");
            System.IO.Directory.CreateDirectory(empty);
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;
            string key = workbench.DocumentKey;

            workbench.ImportFrom(empty);
            yield return null;
            Assert.AreEqual(key, workbench.DocumentKey, "nothing imported from an empty folder");
            StringAssert.StartsWith("empty is empty", workbench.ChipText);

            workbench.ImportFrom(FileImport.Folder);
            yield return null;
            Assert.AreEqual(key, workbench.DocumentKey, "nothing imported from a folder of too many files");
            StringAssert.Contains($"holds more than {ProjectImporter.MaxFiles} files", workbench.ChipText);
            StringAssert.Contains("choose the folder that holds just the project", workbench.ChipText);
        }

        /// <summary>The start page's IMPORT A PROJECT asks for the project's files, and imports them.</summary>
        [UnityTest]
        public IEnumerator TheStartPagesImport_AsksForTheFiles_AndBringsThemIn()
        {
            PutInTheImportFolder(("mux2.sv", ImportedMux), ("mux2_tb.sv", ImportedMuxBench));
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;
            Assert.IsTrue(workbench.StartPageShowing, "sanity: BitSorter opens on its start page");

            SaveGuard.AnswerTheNextChoice(System.IO.Directory.GetFiles(FileImport.Folder));
            yield return Click(WorkbenchPanel.StartImportItem);
            yield return null;
            Assert.AreEqual(false, SaveGuard.AskedForAFolder, "its files were asked for");
            Assert.AreEqual(BitSorter.ViewModel.Documents.KeyOf("mux2"), workbench.DocumentKey, "and the project came in");
            Assert.IsFalse(workbench.StartPageShowing, "opened, over the start page");
        }

        /// <summary>
        /// A design imported without its testbench is said to have inputs nothing drives, and the notice names the ways to drive
        /// them that there are: INPUTS, or the testbench -- never a double-click on the waves, which since 5.1 changes no input.
        /// </summary>
        [UnityTest]
        public IEnumerator ADesignImportedAlone_SaysHowToDriveItsInputs_AndOnlyWaysThereAre()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;

            workbench.Import(new[] { new SourceFile("mux2.sv", ImportedMux) });
            yield return null;
            Assert.AreEqual("mux2", workbench.Session.Project.Top, "sanity: imported, with no testbench");
            Assert.IsNull(workbench.Session.Project.Bench, "sanity: nothing drives its inputs");

            StringAssert.Contains("Nothing drives a, b, s yet", workbench.ChipText, "the inputs nothing drives, named");
            StringAssert.Contains("give them values in INPUTS", workbench.ChipText);
            StringAssert.Contains("import the testbench too", workbench.ChipText);
            StringAssert.DoesNotContain("double-click", workbench.ChipText, "the waves change no input since 5.1");
        }

        /// <summary>
        /// A new circuit written in code (5.1, Ahmad: "I open a new circuit and I want to code instead of putting blocks"): NEW
        /// CIRCUIT, then CODE at the circuit's top right shows the starter + CODE gives a block, nothing changed; what is typed and
        /// applied makes it written without a part placed; DRAWING shows the drawing of it, and Ctrl+Z gives the blank back.
        /// </summary>
        [UnityTest]
        public IEnumerator ANewCircuit_IsWrittenInCode_FromTheCodeSwitch()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;
            workbench.NewCircuit("adder in code");
            yield return null;
            Assert.AreEqual(BitSorter.ViewModel.Documents.KeyOf("adder in code"), workbench.DocumentKey, "sanity: the new circuit open");
            Assert.IsTrue(workbench.DrawingSwitch.gameObject.activeSelf, "a drawn circuit, even a blank one, has the switch");
            Project blank = workbench.Session.Project;
            string module = blank.Top;

            yield return Click(WorkbenchPanel.DrawingSwitchName);
            Assert.IsTrue(workbench.Session.ShowsCode, "CODE: its code");
            CodeDocument code = workbench.Session.Code;
            Assert.AreEqual(WrittenModules.Template(module), code.Text, "the starter, to type over");
            Assert.AreSame(blank, workbench.Session.Project, "nothing changed yet");

            string typed = "module " + module + " (input logic a, input logic b, output logic sum, output logic carry);\n" +
                "    xor #1 g1 (sum, a, b);\n    and #1 g2 (carry, a, b);\nendmodule\n";
            code.Type(typed, Time.timeAsDouble * 1000.0);
            EditResult applied = code.Apply();   // Ctrl+Enter
            Assert.IsTrue(applied.Done, applied.Refusal);
            yield return null;
            Assert.IsTrue(Top(workbench).IsWritten, "written: a circuit made without a part placed");
            Assert.AreEqual(typed, Top(workbench).Source);

            yield return Click(WorkbenchPanel.DrawingSwitchName);
            Assert.IsTrue(workbench.Session.ShowsDrawingOfCode, "DRAWING: the drawing of the code");

            Assert.IsTrue(workbench.Session.Undo());
            yield return null;
            Assert.AreSame(blank.TopModule, Top(workbench), "Ctrl+Z: the blank circuit back");
        }

        /// <summary>
        /// Code is written in its colours (5.1, Ahmad: "all the text is white") in the CODE tab's listing, as the editor's box writes it in the page:
        /// a keyword in the keyword's ink, a comment in the comment's, a name in the text's -- in the mesh drawn, not only in
        /// what the view says, and with every letter where it was, rich text left off.
        /// </summary>
        [UnityTest]
        public IEnumerator Code_IsWrittenInItsColours_InTheCodeTab()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;
            workbench.NewCircuit("coloured");
            yield return null;
            string module = workbench.Session.Project.Top;
            string code = "// a half adder, coloured\nmodule " + module + " (input logic a, input logic b, output logic sum, output logic carry);\n" +
                "    xor #1 g1 (sum, a, b);\n    and #1 g2 (carry, a, b);\nendmodule\n";
            yield return Click(WorkbenchPanel.DrawingSwitchName);
            workbench.Session.Code.Type(code, Time.timeAsDouble * 1000.0);
            Assert.IsTrue(workbench.Session.Code.Apply().Done, "sanity: the code applies");
            yield return null;
            yield return null;

            SchematicPalette palette = SchematicPalette.Current;
            void Holds(TMP_Text shown, CodeInkView ink, string word, BitSorter.ViewModel.CodeKind kind, string where)
            {
                int index = shown.text.IndexOf(word, System.StringComparison.Ordinal);
                Color32 expected = palette.CodeInk(kind);
                Assert.AreEqual(expected, ink.InkAt(index), $"{where}: '{word}' is {kind}");
                TMP_CharacterInfo letter = System.Array.Find(shown.textInfo.characterInfo, l => l.index == index && l.isVisible);
                Color32 drawn = shown.textInfo.meshInfo[letter.materialReferenceIndex].colors32[letter.vertexIndex];
                Assert.AreEqual((expected.r, expected.g, expected.b), (drawn.r, drawn.g, drawn.b), $"{where}: and drawn so");
            }

            workbench.ShowCode();
            yield return null;
            yield return null;
            TMP_Text listing = workbench.ListingView.Field.textComponent;
            Assert.IsFalse(listing.richText, "rich text off: every caret and column the text's own");
            Holds(listing, workbench.ListingView.Ink, "module", BitSorter.ViewModel.CodeKind.Keyword, "the CODE tab");
            Holds(listing, workbench.ListingView.Ink, "endmodule", BitSorter.ViewModel.CodeKind.Keyword, "the CODE tab");
            Holds(listing, workbench.ListingView.Ink, "// a half", BitSorter.ViewModel.CodeKind.Comment, "the CODE tab");
            Holds(listing, workbench.ListingView.Ink, "g1", BitSorter.ViewModel.CodeKind.Plain, "the CODE tab");
        }

        /// <summary>
        /// A project imported that is gates only comes in drawn (Ahmad's, 2026-11-11: a half adder exported and imported again,
        /// with no way to edit its code): CODE is at its top right, its code shown and, the import locked, what is typed refused
        /// saying how to unlock it; unlocked, it applies and the circuit is written.
        /// </summary>
        [UnityTest]
        public IEnumerator ADrawnImport_HasItsCode_ReadOnlyWhileLocked_TheStudentsOnceUnlocked()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;
            workbench.Import(new[] { new SourceFile("ha.sv", "module ha (input logic a, input logic b, output logic sum, output logic carry);\n" +
                "    xor g1 (sum, a, b);\n    and g2 (carry, a, b);\nendmodule\n") });
            yield return null;
            Assert.IsFalse(Top(workbench).IsWritten, "sanity: gates only, so it is drawn");
            Assert.IsTrue(workbench.Session.Locked, "sanity: an import opens locked");
            Assert.IsTrue(workbench.DrawingSwitch.gameObject.activeSelf, "CODE at its top right, where only TIDY, the padlock and FIT were");

            yield return Click(WorkbenchPanel.DrawingSwitchName);
            CodeDocument code = workbench.Session.Code;
            Assert.IsNotNull(code, "its code shown");
            StringAssert.Contains("module ha", code.Text);
            code.Type("// the half adder, mine now\n" + code.Text, Time.timeAsDouble * 1000.0);
            EditResult refused = code.Apply();
            Assert.IsFalse(refused.Done, "locked");
            Assert.AreEqual(WorkbenchSession.LockedRefusal, refused.Refusal, "refused saying how to unlock it");
            Assert.IsFalse(Top(workbench).IsWritten);

            workbench.Session.Locked = false;   // the padlock pressed
            EditResult applied = code.Apply();
            Assert.IsTrue(applied.Done, applied.Refusal);
            yield return null;
            Assert.IsTrue(Top(workbench).IsWritten, "unlocked, its code is the student's to change");
        }

        /// <summary>
        /// FILE, COMPARE WITH MODELSIM'S RUN (Part 15i-5): the .vcd chosen held to the run -- here the run's
        /// own dump, which agrees, then the same with one value changed, which is found at its moment and said at the head of
        /// the TRANSCRIPT, the run taken there.
        /// </summary>
        [UnityTest]
        public IEnumerator CompareWithModelSim_SaysTheyAgree_OrFindsTheFirstDifference()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(WorkbenchSamples.All.ToList().FindIndex(s => s.Name == "Counter"));
            yield return null;
            workbench.Session.Finish();
            WorkbenchModel model = workbench.Session.Run.Model;
            var dump = new System.IO.StringWriter();
            BitSorter.Sim.VcdWriter.Write(dump, model.Session.Design, model.Session.History, model.End);

            PutInTheImportFolder(("modelsim.vcd", dump.ToString()));
            SaveGuard.AnswerTheNextChoice(System.IO.Path.Combine(FileImport.Folder, "modelsim.vcd"));
            workbench.CompareWithModelSim();
            yield return null;
            yield return null;
            Assert.IsTrue(workbench.LastComparison.Agree, "the run's own dump: " + workbench.LastComparison.Signal);
            Assert.IsTrue(workbench.Transcript.Lines.Any(l => l.Text.StartsWith("COMPARE: ModelSim's run agrees")), "said at the TRANSCRIPT's head");

            // One value changed.
            string text = dump.ToString();
            var traces = BitSorter.Sim.VcdReader.Read(new System.IO.StringReader(text));
            BitSorter.Sim.VcdTrace trace = traces.Values.First(t => t.Changes.Count > 2 && Declared(text, t.Name) == 1);
            long at = trace.Changes[2].Time;
            PutInTheImportFolder(("modelsim.vcd", Mutated(text, trace, at)));
            SaveGuard.AnswerTheNextChoice(System.IO.Path.Combine(FileImport.Folder, "modelsim.vcd"));
            workbench.CompareWithModelSim();
            yield return null;
            yield return null;
            Assert.IsFalse(workbench.LastComparison.Agree, "a value changed is a difference");
            Assert.LessOrEqual(workbench.LastComparison.Time, at);
            TranscriptLine said = workbench.Transcript.Lines.First(l => l.Text.StartsWith("COMPARE: at t = "));
            Assert.AreEqual(workbench.LastComparison.Time, said.Time, "at its moment");
        }

        /// <summary>How many variables of <paramref name="name"/>'s last part a dump declares, in any scope.</summary>
        private static int Declared(string dump, string name)
        {
            string last = name.Substring(name.LastIndexOf('.') + 1);
            return dump.Replace("\r", "").Split('\n').Count(line =>
            {
                string[] words = line.Split(' ');
                return words.Length >= 5 && words[0] == "$var" && words[4] == last;
            });
        }

        /// <summary>A dump with <paramref name="trace"/>'s value at <paramref name="at"/> written as its opposite.</summary>
        private static string Mutated(string dump, BitSorter.Sim.VcdTrace trace, long at)
        {
            var lines = dump.Replace("\r", "").Split('\n').ToList();
            string id = null;
            string last = trace.Name.Substring(trace.Name.LastIndexOf('.') + 1);
            foreach (string line in lines)
            {
                string[] words = line.Split(' ');
                if (words.Length >= 5 && words[0] == "$var" && words[4] == last)
                {
                    id = words[3];
                    break;
                }
            }
            Assert.IsNotNull(id, "sanity: the signal's id in the dump");
            int from = lines.IndexOf("#" + at);
            Assert.GreaterOrEqual(from, 0, "sanity: the moment in the dump");
            for (int i = from + 1; i < lines.Count && !lines[i].StartsWith("#"); i++)
            {
                string line = lines[i];
                if (line.EndsWith(" " + id) && line.StartsWith("b"))
                {
                    string bits = line.Substring(1, line.Length - id.Length - 2);
                    lines[i] = "b" + new string(bits.Select(c => c == '0' ? '1' : '0').ToArray()) + " " + id;
                    return string.Join("\n", lines);
                }
                if (line.Length == id.Length + 1 && line.EndsWith(id))
                {
                    lines[i] = (line[0] == '0' ? "1" : "0") + id;
                    return string.Join("\n", lines);
                }
            }
            Assert.Fail("sanity: the change at its moment in the dump");
            return dump;
        }

        /// <summary>A gate slower than every pulse into it: every edge of the clock is a change on its way to y that the next swallows.</summary>
        private const string SlowBuffer =
            "module slow (input logic a, output logic y);\n" +
            "    buf #7 g (y, a);\n" +
            "endmodule\n";

        private const string SlowBufferBench =
            "module slow_tb;\n" +
            "    logic a = 1'b0, y;\n" +
            "    slow dut (.a(a), .y(y));\n" +
            "    always #2 a = ~a;\n" +
            "    initial #4000 $stop;\n" +
            "endmodule\n";

        /// <summary>
        /// A glitch swallowed is named where there is room for its words (Part 16d's sweep). The waves made a "glitch swallowed"
        /// label for every one in view, none ever destroyed and every one moved again on every frame: a fast clock into a slow
        /// gate swallows every pulse, and its run of 4,000 units, fitted, made some 2,000 labels in one frame. Every glitch is
        /// still marked, by its cross.
        /// </summary>
        [UnityTest]
        public IEnumerator ManyGlitchesSwallowed_AreNamedOnlyWhereTheirWordsHaveRoom()
        {
            PutInTheImportFolder(("slow.sv", SlowBuffer), ("slow_tb.sv", SlowBufferBench));
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;
            workbench.ImportFrom(FileImport.Folder);
            yield return null;
            Assert.AreEqual("slow", workbench.Session.Project.Top, "sanity: imported, the design its top");
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            workbench.Wave.Fit(workbench.Model.End);   // the whole run in view, however the import opened the waves (the review)
            workbench.Seek(workbench.Model.End);
            yield return null;
            Assert.IsTrue(workbench.Wave.IsFitted && workbench.Wave.Start == 0.0 && workbench.Wave.End >= workbench.Model.End,
                "sanity: every glitch of the run in view, as many as there can be");

            int swallowed = 0;
            for (int row = 0; row < workbench.Model.RowCount; row++)
                swallowed += workbench.Model.RowSwallowedSoFar(row);
            Assert.Greater(swallowed, 1000, "sanity: the buffer swallows the clock's pulses, all of them by the end");

            int labels = Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Count(label => label.text == "glitch swallowed");
            Assert.Greater(labels, 0, "sanity: a glitch swallowed is still named");
            Assert.LessOrEqual(labels, 64, $"{labels} labels for {swallowed} glitches: one where there is room for its words, and no more");
        }

        /// <summary>
        /// An import never replaces a circuit (Part 15a, where it asked before replacing MY CIRCUIT): the same project imported
        /// twice is two circuits, the second numbered, MY CIRCUIT as it was, and FILE, OPEN lists all three, the latest first.
        /// </summary>
        [UnityTest]
        public IEnumerator FileImport_IsACircuitOfItsOwn_EveryTime_AndMyCircuitIsLeftAlone()
        {
            PutInTheImportFolder(("mux2.sv", ImportedMux), ("mux2_tb.sv", ImportedMuxBench));
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(0);
            yield return null;
            Assert.AreEqual(WorkbenchSamples.MyCircuitKey, workbench.DocumentKey, "sanity: MY CIRCUIT open");
            yield return Place(workbench, "and", new BoardPoint(4, 0), new System.Collections.Generic.List<int>());
            Project mine = workbench.Session.Project;

            workbench.ImportFrom(FileImport.Folder);
            yield return null;
            Assert.AreEqual("mux2", workbench.Session.Project.Top, "sanity: imported");
            Assert.AreEqual(BitSorter.ViewModel.Documents.KeyOf("mux2"), workbench.DocumentKey);

            workbench.ImportFrom(FileImport.Folder);
            yield return null;
            Assert.IsFalse(workbench.Ask.IsOpen, "nothing to ask");
            Assert.AreEqual(BitSorter.ViewModel.Documents.KeyOf("mux2 2"), workbench.DocumentKey, "the same project again, numbered");

            workbench.OpenOpenMenu();
            yield return null;
            CollectionAssert.AreEqual(new[] { BitSorter.ViewModel.Documents.KeyOf("mux2 2"), BitSorter.ViewModel.Documents.KeyOf("mux2"),
                WorkbenchSamples.MyCircuitKey }, workbench.OpenMenu.Listed, "every circuit, the latest first");
            yield return Click(BitSorter.View.DocumentMenu.SlotName(2));
            yield return null;
            Assert.AreEqual(WorkbenchSamples.MyCircuitKey, workbench.DocumentKey);
            Assert.AreEqual(mine.TopModule.Parts.Count, workbench.Session.Project.TopModule.Parts.Count, "MY CIRCUIT as it was left, its AND and all");
        }

        /// <summary>
        /// FILE's circuits (Part 15a): NEW asks a name, offering a free one, and opens a blank circuit of that name, kept apart
        /// from MY CIRCUIT; RENAME and DELETE are offered for it, never for MY CIRCUIT; a name taken is refused, saying so; DELETE
        /// asks first and opens MY CIRCUIT; and an old free-play board, which the save's migration made a document, is listed.
        /// </summary>
        [UnityTest]
        public IEnumerator FileNewRenameDeleteAndOpen_KeepEachCircuitApart()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(0);
            yield return null;
            ProgressStore store = Find<ProgressTracker>().Store;
            string board = Documents.FreePlayPrefix + "My board";
            store.SetProject(board, Project.New("My_board"));

            yield return Click(WorkbenchPanel.FileButton);
            Assert.IsFalse(workbench.FileMenu.Offers(FileAction.RenameCircuit), "MY CIRCUIT is not renamed");
            Assert.IsFalse(workbench.FileMenu.Offers(FileAction.DeleteCircuit), "nor deleted");
            yield return Click(FileMenu.ActionItem + FileAction.NewCircuit);
            yield return null;
            Assert.IsTrue(workbench.CircuitNameField.IsOpen, "NEW asks a name");
            Assert.AreEqual("circuit1", workbench.CircuitNameField.Field.value, "offering a free one");
            workbench.CircuitNameField.Confirm("adder");
            yield return null;
            Assert.AreEqual(Documents.KeyOf("adder"), workbench.DocumentKey);
            Assert.AreEqual("adder", workbench.Session.Project.Top, "a blank circuit, its module named for it");
            yield return Place(workbench, "xor", new BoardPoint(4, 0), new System.Collections.Generic.List<int>());
            yield return Click(WorkbenchPanel.FileButton);
            Assert.IsTrue(workbench.FileMenu.Offers(FileAction.RenameCircuit), "a circuit of their own is renamed");
            workbench.FileMenu.Close();
            yield return null;

            workbench.RenameCircuit("My Circuit");
            StringAssert.Contains("called my circuit already", workbench.ChipText, "a name taken, by any case, refused");
            workbench.RenameCircuit("half adder");
            yield return null;
            Assert.AreEqual(Documents.KeyOf("half adder"), workbench.DocumentKey);
            Assert.IsTrue(store.HasProject(Documents.KeyOf("half adder")) && !store.HasProject(Documents.KeyOf("adder")), "kept under its new name");
            Assert.AreEqual(WaveExport.FileName("half adder", "vcd"), workbench.ExportVcd(), "and exported under it, not MY CIRCUIT's");

            workbench.OpenOpenMenu();
            yield return null;
            CollectionAssert.AreEquivalent(new[] { Documents.KeyOf("half adder"), WorkbenchSamples.MyCircuitKey, board }, workbench.OpenMenu.Listed,
                "every circuit, the old free-play board among them");
            Assert.AreEqual(Documents.KeyOf("half adder"), workbench.OpenMenu.Listed[0], "the one open first");
            workbench.OpenMenu.Close();
            yield return null;

            workbench.AskDeleteCircuit();
            Assert.IsTrue(workbench.Ask.IsOpen, "DELETE asks first");
            StringAssert.Contains("Delete the circuit half adder? It cannot be brought back.", workbench.Ask.Question);
            yield return Click(AskMenu.NoItem);
            Assert.AreEqual(Documents.KeyOf("half adder"), workbench.DocumentKey, "NO keeps it");
            workbench.AskDeleteCircuit();
            yield return Click(AskMenu.YesItem);
            yield return null;
            Assert.AreEqual(WorkbenchSamples.MyCircuitKey, workbench.DocumentKey, "and MY CIRCUIT opens in its place");
            Assert.IsFalse(store.HasProject(Documents.KeyOf("half adder")));
            Assert.IsEmpty(workbench.Session.Project.TopModule.Parts.OfType<GatePart>(), "with nothing of the deleted circuit's in it");
        }

        /// <summary>FILE, OPEN pages through the circuits twelve at a time (Part 15a), so none is out of reach.</summary>
        [UnityTest]
        public IEnumerator FileOpen_PagesThroughEveryCircuit()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(0);
            yield return null;
            ProgressStore store = Find<ProgressTracker>().Store;
            for (int i = 1; i <= 15; i++)
                store.SetProject(Documents.KeyOf("c" + i), Project.New("c" + i));

            workbench.OpenOpenMenu();
            yield return null;
            Assert.AreEqual(DocumentMenu.Slots, workbench.OpenMenu.Listed.Count, "a page at a time");
            Assert.IsTrue(workbench.OpenMenu.OffersOlder && !workbench.OpenMenu.OffersNewer, "the first page, the rest older");
            yield return Click(DocumentMenu.OlderItem);
            yield return null;
            Assert.IsTrue(workbench.OpenMenu.IsOpen, "OLDER keeps the list up");
            Assert.AreEqual(16 - DocumentMenu.Slots, workbench.OpenMenu.Listed.Count, "the rest on the next page");
            Assert.IsTrue(workbench.OpenMenu.OffersNewer && !workbench.OpenMenu.OffersOlder, "the last page, the rest newer");

            int at = workbench.OpenMenu.Listed.ToList().FindIndex(key => key != WorkbenchSamples.MyCircuitKey);
            string chosen = workbench.OpenMenu.Listed[at];
            yield return Click(DocumentMenu.SlotName(at));
            yield return null;
            Assert.AreEqual(chosen, workbench.DocumentKey, "and one there opens");
        }

        /// <summary>
        /// RESET PROGRESS starts the exercises over and keeps the student's circuits (Part 15g): the circuit open stays open,
        /// as it was, and is still in the save. It used to empty the save, circuits and all (Part 15a), and Ahmad asked for
        /// it to forget the exercises only (2026-10-28).
        /// </summary>
        [UnityTest]
        public IEnumerator ResetProgress_KeepsTheCircuits_AndTheOneOpen()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(0);
            yield return null;
            workbench.NewCircuit("foo");
            yield return null;
            yield return Place(workbench, "xor", new BoardPoint(4, 0), new System.Collections.Generic.List<int>());
            yield return Click(WorkbenchPanel.SettingsButton);

            ProgressStore store = Find<ProgressTracker>().Store;
            Assert.IsTrue(store.HasProject(Documents.KeyOf("foo")), "sanity: going under Settings kept it");
            Assert.IsTrue(Find<ProgressTracker>().ResetProgress());
            yield return Click(SettingsPanel.BackButton);
            yield return null;

            Assert.IsTrue(store.HasProject(Documents.KeyOf("foo")), "the circuit is kept");
            Assert.AreEqual(Documents.KeyOf("foo"), workbench.DocumentKey, "the circuit open stays open");
            Assert.AreEqual(1, workbench.Session.Project.TopModule.Parts.OfType<GatePart>().Count(), "as it was");
            Assert.IsFalse(workbench.StartPageShowing);
        }

        /// <summary>
        /// RESET PROGRESS with the start page up (the 15g-1 review): coming back from Settings, its EXERCISES column says the
        /// exercises start over -- it went on saying what had been solved until HOME.
        /// </summary>
        [UnityTest]
        public IEnumerator ResetProgress_WithTheStartPageUp_ShowsTheExercisesStartingOver()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            Assert.IsTrue(workbench.StartPageShowing, "sanity: a fresh save opens on the start page");
            ProgressStore store = Find<ProgressTracker>().Store;
            store.MarkComplete(ExerciseCatalog.Run[0].Id);
            workbench.ShowHome();
            yield return null;
            StringAssert.Contains(ExerciseCatalog.Run[1].Title.ToUpperInvariant(), workbench.StartContinueCaption, "sanity: the next after the first solved");

            yield return Click(WorkbenchPanel.SettingsButton);
            Assert.IsTrue(Find<ProgressTracker>().ResetProgress());
            yield return Click(SettingsPanel.BackButton);
            yield return null;
            Assert.IsTrue(workbench.StartPageShowing);
            StringAssert.Contains(ExerciseCatalog.Run[0].Title.ToUpperInvariant(), workbench.StartContinueCaption, "the first again");
        }

        /// <summary>
        /// RESET PROGRESS with an exercise open (Part 15g): its solve and its answer are forgotten, the workbench lets it go
        /// without writing it back, and the start page opens over MY CIRCUIT, which is kept.
        /// </summary>
        [UnityTest]
        public IEnumerator ResetProgress_WithAnExerciseOpen_ForgetsItsAnswer_AndOpensTheStartPage()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(0);
            yield return null;
            yield return Place(workbench, "and", new BoardPoint(2, 0), new System.Collections.Generic.List<int>());
            workbench.OpenExercise("half-adder");
            yield return null;
            workbench.ExerciseCard.Close();   // its brief opens over the circuit
            yield return null;
            yield return Place(workbench, "xor", new BoardPoint(0, 0), new System.Collections.Generic.List<int>());
            yield return Click(WorkbenchPanel.SettingsButton);

            ProgressStore store = Find<ProgressTracker>().Store;
            store.MarkComplete("half-adder");
            Assert.IsTrue(store.HasProject("half-adder"), "sanity: its answer was kept");
            Assert.IsTrue(Find<ProgressTracker>().ResetProgress());
            Assert.IsFalse(store.HasProject("half-adder"), "its answer is forgotten");
            Assert.IsFalse(store.IsComplete("half-adder"), "and its solve");
            Assert.IsTrue(store.HasProject(WorkbenchSamples.MyCircuitKey), "MY CIRCUIT is kept");

            yield return Click(SettingsPanel.BackButton);
            yield return null;
            Assert.IsTrue(workbench.StartPageShowing, "the start page, over MY CIRCUIT");
            Assert.AreEqual(WorkbenchSamples.MyCircuitKey, workbench.DocumentKey);
            Assert.AreEqual(1, workbench.Session.Project.TopModule.Parts.OfType<GatePart>().Count(), "MY CIRCUIT as it was");
            yield return Click(WorkbenchPanel.SettingsButton);
            Assert.IsFalse(store.HasProject("half-adder"), "nothing of the exercise written back");
        }

        /// <summary>
        /// RESET PROGRESS on Settings with an exercise open, Settings then left by the header's HOME rather than BACK (the
        /// 15g-2 review). Settings is a page over the workbench, which stays in sight, so MY CIRCUIT takes the exercise's
        /// place at once: left on the stage, the exercise's circuit was MY CIRCUIT's to keep, and its next edit wrote it over
        /// the student's own. And the start page the reset owes comes up once, not again on a later BACK.
        /// </summary>
        [UnityTest]
        public IEnumerator ResetProgress_OnSettings_LeftByHome_LeavesNothingOfTheExerciseOpen()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(0);
            yield return null;
            yield return Place(workbench, "and", new BoardPoint(2, 0), new System.Collections.Generic.List<int>());
            workbench.OpenExercise("half-adder");
            yield return null;
            workbench.ExerciseCard.Close();   // its brief opens over the circuit
            yield return null;
            yield return Place(workbench, "xor", new BoardPoint(0, 0), new System.Collections.Generic.List<int>());
            yield return Click(WorkbenchPanel.SettingsButton);

            Assert.IsTrue(Find<ProgressTracker>().ResetProgress());
            Assert.IsTrue(Find<SettingsPanel>().IsShowing, "sanity: still on Settings");
            Assert.AreEqual(WorkbenchSamples.MyCircuitKey, workbench.DocumentKey);
            Assert.AreEqual(BitSorter.Sim.GateKind.And, Top(workbench).Parts.OfType<GatePart>().Single().Kind,
                "MY CIRCUIT's AND on the stage at once, not the exercise's XOR");

            yield return Click(WorkbenchPanel.HomeButton);
            Assert.IsFalse(Find<SettingsPanel>().IsShowing, "HOME took Settings down");
            Assert.IsTrue(workbench.StartPageShowing);
            yield return Tap(_keyboard.escapeKey);
            Assert.IsFalse(workbench.StartPageShowing, "sanity: Escape took the start page down");
            Assert.AreEqual(BitSorter.Sim.GateKind.And, Top(workbench).Parts.OfType<GatePart>().Single().Kind, "MY CIRCUIT under it");

            yield return Click(WorkbenchPanel.SettingsButton);
            yield return Click(SettingsPanel.BackButton);
            Assert.IsFalse(workbench.StartPageShowing, "the start page the reset owed was seen to by HOME, and does not come up again");
        }

        /// <summary>
        /// RESET PROGRESS with code typed in an exercise and not yet applied, and no page up (the review of Part 16d's sweep):
        /// the exercise is let go as it is, nothing of it applied or kept, and MY CIRCUIT opens under the start page. MY CIRCUIT
        /// was opened through the way a student leaves a circuit, which applies code typed first: after the reset had made MY
        /// CIRCUIT the key the stage keeps under, so the exercise's code, applied, was written over MY CIRCUIT and opened as it.
        /// </summary>
        [UnityTest]
        public IEnumerator ResetProgress_WithCodeTypedInAnExercise_WritesNothingOfItUnderMyCircuit()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(0);
            yield return null;
            yield return Place(workbench, "and", new BoardPoint(2, 0), new System.Collections.Generic.List<int>());
            workbench.OpenExercise("half-adder");
            yield return null;
            workbench.ExerciseCard.Close();   // its brief opens over the circuit
            yield return Click(WorkbenchPanel.DrawingSwitchName);   // CODE, where WRITE IT was before 5.1
            WorkbenchSession session = workbench.Session;
            Assert.IsTrue(session.ShowsCode, "sanity: CODE shows the answer's code");
            CodeDocument code = session.Code;
            code.Type(code.Text + "// typed, and not applied\n", Time.timeAsDouble * 1000.0);   // on the editor's clock: inside its pause
            Assert.IsTrue(code.Pending, "sanity: typed and not applied");
            Assert.IsFalse(Find<SettingsPanel>().IsShowing, "sanity: no page up, so MY CIRCUIT opens at once");

            Assert.IsTrue(Find<ProgressTracker>().ResetProgress());
            yield return null;

            Assert.AreEqual(WorkbenchSamples.MyCircuitKey, workbench.DocumentKey);
            Assert.IsTrue(workbench.StartPageShowing, "the start page, over MY CIRCUIT");
            Assert.IsFalse(Top(workbench).IsWritten, "MY CIRCUIT on the stage, not the exercise's code");
            Assert.AreEqual(BitSorter.Sim.GateKind.And, Top(workbench).Parts.OfType<GatePart>().Single().Kind, "MY CIRCUIT's AND");
            ProgressStore store = Find<ProgressTracker>().Store;
            Assert.IsTrue(store.TryGetProject(WorkbenchSamples.MyCircuitKey, out Project kept, new System.Collections.Generic.List<string>()));
            Assert.IsFalse(kept.TopModule.IsWritten, "and MY CIRCUIT in the save is the student's own");
            Assert.IsFalse(store.HasProject("half-adder"), "nothing of the exercise written back");
        }

        /// <summary>
        /// While Settings is up the workbench takes no keys (the 15g-2 review): S, the sample chip's key on the start page,
        /// changed the circuit under Settings unseen. The chip itself, in the header over Settings, still lists the samples,
        /// and one chosen takes Settings down as HOME does.
        /// </summary>
        [UnityTest]
        public IEnumerator UnderSettings_TheWorkbenchTakesNoKeys_AndTheSampleChipTakesSettingsDown()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(0);
            yield return null;
            yield return Click(WorkbenchPanel.SettingsButton);
            Assert.IsTrue(Find<SettingsPanel>().IsShowing, "sanity: Settings is up");

            yield return Tap(_keyboard.sKey);
            Assert.AreEqual(0, workbench.Sample, "S on Settings is not the sample chip's");
            Assert.IsTrue(Find<SettingsPanel>().IsShowing);

            yield return Click(WorkbenchPanel.SampleButton);
            yield return Click(SampleMenu.ItemName(1));
            Assert.AreEqual(1, workbench.Sample, "the chip over Settings shows a sample");
            Assert.IsFalse(Find<SettingsPanel>().IsShowing, "and takes Settings down");
        }

        /// <summary>
        /// The key that takes the credits down is theirs alone (the 15g-2 review): from HELP's ABOUT, over a circuit with a
        /// part chosen, Delete takes the roll down and deletes nothing. Under a uGUI panel the workbench came back "opened
        /// this frame", which held the key; as a page over it, whichever updated second took it too.
        /// </summary>
        [UnityTest]
        public IEnumerator TheKeyThatTakesTheCreditsDown_DoesNothingElse()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(0);
            yield return null;
            yield return Place(workbench, "and", new BoardPoint(2, 0), new System.Collections.Generic.List<int>());
            Assert.AreEqual(1, workbench.Editor.Selection.Parts.Count, "sanity: the AND is chosen");

            Find<CreditsPanel>().Open(workbench.Resume);   // as HELP's ABOUT opens it
            yield return null;
            yield return null;
            Assert.IsTrue(Find<CreditsPanel>().IsShowing, "sanity: the roll is up");

            yield return Tap(_keyboard.deleteKey);
            Assert.IsFalse(Find<CreditsPanel>().IsShowing, "a key takes the roll down");
            Assert.AreEqual(1, Top(workbench).Parts.Count, "and deletes nothing");
        }

        /// <summary>
        /// INPUTS under a written testbench (Part 15h): what it applies, read from a run of it, read only -- its line in full over
        /// the table, its values as text, no DEL, and CONVERT where the editing tools were, which asks and then leaves the rows
        /// to edit. It was the column heads over nothing, and Ahmad "couldn't do anything in inputs" (2026-10-28).
        /// </summary>
        [UnityTest]
        public IEnumerator InputsUnderATestbench_ShowWhatItApplies_AndConvertIsBesideThem()
        {
            PutInTheImportFolder(("mux2.sv", ImportedMux), ("mux2_tb.sv", ImportedMuxBench));
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;
            workbench.ImportFrom(FileImport.Folder);
            yield return null;
            workbench.Pause();
            workbench.ShowInputs();
            yield return null;
            yield return null;

            Assert.AreEqual("mux2_tb", workbench.Inputs.AppliedBy, "what the testbench applies");
            UnityEngine.UIElements.Label line = ShellPanel.Find<UnityEngine.UIElements.Label>(WorkbenchPanel.InputsBenchName);
            Assert.IsNotNull(line, "its line over the table");
            StringAssert.Contains("mux2_tb applies to the inputs", line.text);
            StringAssert.Contains("CONVERT", line.text, "and how to change them");
            UnityEngine.UIElements.Label s10 = ShellPanel.Find<UnityEngine.UIElements.Label>(WorkbenchPanel.InputCellName + "s 1");
            Assert.IsNotNull(s10, "a cell is text, never a field to type in");
            Assert.AreEqual("1", s10.text, "s set to 1 at 10");
            Assert.IsNull(ShellPanel.Find<UnityEngine.UIElements.VisualElement>(WorkbenchPanel.InputRemoveName + "0"), "no DEL");
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.None,
                ShellPanel.Find<UnityEngine.UIElements.VisualElement>(WorkbenchPanel.AddRowName).resolvedStyle.display, "+ ROW edits nothing here, so it is gone");

            // An import opens locked (Part 15h-4d), and CONVERT takes its testbench, code, out of it: the padlock first.
            Assert.IsTrue(workbench.Session.Locked, "sanity: an import opens locked");
            yield return Click(WorkbenchPanel.LockButtonName);
            yield return Click(WorkbenchPanel.InputsConvertName);
            Assert.IsTrue(workbench.Ask.IsOpen, "CONVERT asks first, as FILE's does");
            yield return Click(AskMenu.YesItem);
            yield return null;
            yield return null;

            Assert.IsNull(workbench.Session.Project.Bench, "converted");
            Assert.IsNull(workbench.Inputs.AppliedBy, "the rows are the stimulus's own now");
            Assert.IsFalse(workbench.Inputs.ReadOnly);
            Assert.IsNull(ShellPanel.Find<UnityEngine.UIElements.Label>(WorkbenchPanel.InputsBenchName), "the line gone");
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.Flex,
                ShellPanel.Find<UnityEngine.UIElements.VisualElement>(WorkbenchPanel.AddRowName).resolvedStyle.display, "and + ROW back");
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.None,
                ShellPanel.Find<UnityEngine.UIElements.VisualElement>(WorkbenchPanel.InputsConvertName).resolvedStyle.display, "CONVERT gone");
            Assert.IsNotNull(ShellPanel.Find<UnityEngine.UIElements.TextField>(WorkbenchPanel.InputCellName + "s 1"), "a cell to type in");
        }

        private const string WideAnd =
            "module wide_and (input logic [63:0] a, input logic [63:0] b, output logic [63:0] y);\n" +
            "    assign y = a & b;\n" +
            "endmodule\n";

        private const string WideAndBench =
            "module wide_and_tb;\n" +
            "    logic [63:0] a, b, y;\n" +
            "    wide_and dut (.a(a), .b(b), .y(y));\n" +
            "    initial begin\n" +
            "        a = {64{1'b1}}; b = 64'h0F0F_0F0F_0F0F_0F0F;\n" +
            "        #10 $stop;\n" +
            "    end\n" +
            "endmodule\n";

        /// <summary>
        /// A testbench's 64-bit value in binary is cut short at its cell, never drawn over the next column. In Ahmad's browser
        /// build his ALU's a and b, 64 digits each, ran over b, cin and op (2026-10-29): a typed cell is a field, which clips,
        /// and a testbench's is text, which did not.
        /// </summary>
        [UnityTest]
        public IEnumerator InputsUnderATestbench_AWideValueIsCutShort_NeverRunsIntoTheNextColumn()
        {
            PutInTheImportFolder(("wide_and.sv", WideAnd), ("wide_and_tb.sv", WideAndBench));
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;
            workbench.ImportFrom(FileImport.Folder);
            yield return null;
            workbench.Pause();
            workbench.ShowInputs();
            yield return null;
            yield return null;

            Assert.AreEqual("wide_and_tb", workbench.Inputs.AppliedBy, "sanity: what the testbench applies");
            for (int i = 0; i < 4 && workbench.Inputs.Columns[0].Radix != Radix.Binary; i++)
                yield return Click(WorkbenchPanel.InputRadixName + "a");
            Assert.AreEqual(Radix.Binary, workbench.Inputs.Columns[0].Radix, "sanity: a in binary");

            UnityEngine.UIElements.Label cell = ShellPanel.Find<UnityEngine.UIElements.Label>(WorkbenchPanel.InputCellName + "a 0");
            Assert.AreEqual(64, cell.text.Length, "sanity: all 64 digits, wider than any column");
            // The shell sets every style inline -- there is no USS -- so its own styles are what the cell is drawn with.
            Assert.AreEqual(UnityEngine.UIElements.Overflow.Hidden, cell.style.overflow.value, "cut at its cell, never drawn over the next column");
            Assert.AreEqual(UnityEngine.UIElements.TextOverflow.Ellipsis, cell.style.textOverflow.value, "and an ellipsis says it is cut");
        }

        /// <summary>
        /// FILE, CONVERT is offered only while a testbench drives the inputs (Part 13d); it asks, saying what the stimulus will
        /// not keep, and then the inputs are steps SET can change.
        /// </summary>
        [UnityTest]
        public IEnumerator FileConvert_AsksWhatItLoses_ThenTheInputsAreSteps()
        {
            PutInTheImportFolder(("mux2.sv", ImportedMux), ("mux2_tb.sv", ImportedMuxBench));
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;
            workbench.ImportFrom(FileImport.Folder);
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            Assert.IsFalse(workbench.Session.SetInput("a", 0, 5, LogicVec.FromBinary("1")).Done, "sanity: the testbench drives the inputs");

            // An import opens locked (Part 15h-4d), and CONVERT takes its written testbench, code, out of it: refused, saying
            // how to unlock it, until the lock is pressed.
            Assert.IsTrue(workbench.Session.Locked, "an import opens locked");
            Assert.AreEqual(WorkbenchSession.LockedRefusal, workbench.Session.ConvertBench().Refusal);
            yield return Click(WorkbenchPanel.LockButtonName);
            Assert.IsFalse(workbench.Session.Locked, "the lock pressed, unlocked");

            yield return Click(WorkbenchPanel.FileButton);
            yield return Click(FileMenu.ActionItem + FileAction.ConvertTestbench);
            Assert.IsTrue(workbench.Ask.IsOpen, "CONVERT asks first");
            StringAssert.Contains("$display, in one place", workbench.Ask.Question, "saying what will not be kept");
            yield return Click(AskMenu.YesItem);
            yield return null;
            workbench.Session.Finish();
            yield return null;

            Assert.IsNull(workbench.Session.Project.Bench);
            Assert.IsTrue(workbench.Session.SetInput("a", 0, 5, LogicVec.FromBinary("1")).Done, "the inputs are the stimulus's now");

            yield return Click(WorkbenchPanel.FileButton);
            Assert.IsFalse(workbench.FileMenu.Offers(FileAction.ConvertTestbench), "and CONVERT is not offered without a testbench");
            workbench.FileMenu.Close();
        }

        /// <summary>
        /// An imported project opens locked (Part 15h-4d, asked 2026-10-29): the padlock shut over it, its code read only, an
        /// edit refused saying how to unlock it; the padlock pressed, the code takes typing again.
        /// </summary>
        [UnityTest]
        public IEnumerator AnImportOpensLocked_ItsCodeReadOnly_UntilThePadlockIsPressed()
        {
            PutInTheImportFolder(("mux2.sv", "module mux2 (input logic a, input logic b, input logic s, output logic y);\n" +
                "    always_comb y = s ? b : a;\nendmodule\n"), ("mux2_tb.sv", ImportedMuxBench));
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;
            workbench.ImportFrom(FileImport.Folder);
            yield return null;
            Assert.IsTrue(workbench.Session.Locked, "an import opens locked");
            workbench.Session.DrawCode(false);   // its code, which opens as its drawing (Part 15h-4d)
            yield return null;
            Assert.IsTrue(workbench.Session.ShowsCode, "sanity: its code shown");
            Assert.IsTrue(Running.CodeReadOnly, "read only while locked");
            Assert.AreEqual(WorkbenchSession.LockedRefusal, workbench.Session.SetSource(workbench.Session.Project.TopModule.Source + "// a note\n").Refusal);

            yield return Click(WorkbenchPanel.LockButtonName);
            yield return null;
            Assert.IsFalse(workbench.Session.Locked, "the padlock pressed, unlocked");
            Assert.IsFalse(Running.CodeReadOnly, "the code takes typing again");
            string original = workbench.Session.Project.TopModule.Source;
            Assert.IsTrue(workbench.Session.SetSource(original + "// a note\n").Done);

            // FILE, BACK TO AS IMPORTED (Part 15h-4d): asked first, then the code as it came in, locked again.
            workbench.Session.DrawCode(false);
            yield return null;
            Running.TypeCode(original + "// typed, not applied\n");   // typed and left: it goes with the put-back
            yield return Click(WorkbenchPanel.FileButton);
            Assert.IsTrue(workbench.FileMenu.Offers(FileAction.BackToImported), "offered on an import");
            yield return Click(FileMenu.ActionItem + FileAction.BackToImported);
            Assert.IsTrue(workbench.Ask.IsOpen, "it asks first");
            yield return Click(AskMenu.YesItem);
            yield return null;
            Assert.AreEqual(original, workbench.Session.Project.TopModule.Source, "the code as it came in");
            Assert.IsTrue(workbench.Session.Locked, "locked again");
            Assert.IsNull(workbench.Session.PendingCode, "and nothing typed left over it");

            workbench.OpenDocument(WorkbenchSamples.MyCircuitKey);
            yield return null;
            yield return Click(WorkbenchPanel.FileButton);
            Assert.IsFalse(workbench.FileMenu.Offers(FileAction.BackToImported), "never offered on a circuit that was not imported");
            workbench.FileMenu.Close();
        }

        /// <summary>
        /// The padlock stands clear of FIT's key (found 2026-10-29 in shot 33): FIT comes up with the circuit zoomed, its key, F,
        /// in a cap just left of it, and the padlock left of FIT's place used to stand over that cap and hide it.
        /// </summary>
        [UnityTest]
        public IEnumerator ThePadlock_StandsClearOfFitsKey()
        {
            yield return TestScene.Load();
            yield return OpenMyCircuit();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ZoomAboutTheMiddleForTests(3);
            yield return null;
            yield return null;

            GameObject fit = GameObject.Find(WorkbenchPanel.FitButton);
            Assert.IsNotNull(fit, "sanity: FIT up, the circuit zoomed");
            var key = fit.transform.Find("key") as RectTransform;
            Assert.IsNotNull(key, "sanity: FIT's key in its cap");
            Assert.IsTrue(key.gameObject.activeInHierarchy, "sanity: FIT's key shown");
            Assert.IsTrue(workbench.LockButton.gameObject.activeInHierarchy, "sanity: the padlock up over MY CIRCUIT");

            Rect cap = WorldRect(key), padlock = WorldRect((RectTransform)workbench.LockButton.transform);
            Assert.IsFalse(padlock.Overlaps(cap), $"the padlock {padlock} stands over FIT's key {cap}");
        }

        /// <summary>
        /// PARTS shows each part's symbol over its name (2026-12-26), a block a name alone; and in a laptop's window all of
        /// the fixed parts, MUX and REG among them, stand in it with nothing to scroll.
        /// </summary>
        [UnityTest]
        public IEnumerator Parts_ShowTheirSymbols_AndALaptopsWindowHoldsThemAll()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;
            foreach (string key in new[] { "input", "clock", "and", "xnor", "mux", "register", "lamp" })
            {
                var button = ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.PartButtonName(key));
                var symbol = UnityEngine.UIElements.UQueryExtensions.Q<DrawnSheet>(button);
                Assert.IsNotNull(symbol, key);
                Assert.Greater(symbol.layout.height, 10f, key);
                Assert.LessOrEqual(symbol.layout.yMax, button.layout.height, $"{key}'s symbol inside its button");
            }
            Assert.AreEqual(0f, workbench.PartsOverflow, "every part in sight");
        }

        /// <summary>
        /// The zoom controls (Part 15h-4d, asked 2026-10-29): the circuit's slider follows its zoom -- the keys, FIT -- and a
        /// drag on it zooms the circuit; the waves' range bar shows the stretch on screen, an end dragged zooming and the
        /// middle dragged moving through time, and is down while another dock tab is up.
        /// </summary>
        [UnityTest]
        public IEnumerator TheZoomControls_FollowTheirWindowsZoom_AndADragZoomsIt()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;

            var circuit = workbench.CircuitZoom;
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.Flex, circuit.resolvedStyle.display, "up over a circuit");
            Assert.Less(circuit.layout.yMax, 36f, "in the strip a fitted circuit leaves at the top, on no part");
            float fitted = circuit.value;
            workbench.ZoomAboutTheMiddleForTests(3);
            yield return null;
            Assert.Greater(circuit.value, fitted + 0.01f, "the keys' zoom moves it");
            workbench.FitView();
            yield return null;
            Assert.AreEqual(fitted, circuit.value, 1e-4f, "and FIT puts it back");

            circuit.value = 1f;   // dragged all the way in
            yield return null;
            Assert.AreEqual(SchematicView.MaxZoom, workbench.Zoom, 1e-4f, "a drag zooms the circuit, about its middle");

            var percent = ShellPanel.Find<UnityEngine.UIElements.Label>(WorkbenchPanel.CircuitZoomSays);
            yield return null;
            Assert.AreEqual(Mathf.RoundToInt(SchematicView.MaxZoom * 100f) + "%", percent.text, "the zoom said beside it");
            yield return Click(WorkbenchPanel.CircuitZoomOut);
            Assert.Less(workbench.Zoom, SchematicView.MaxZoom, "- a notch out");
            Assert.AreEqual(Mathf.RoundToInt(workbench.Zoom * 100f) + "%", percent.text);
            float notch = workbench.Zoom;
            yield return Click(WorkbenchPanel.CircuitZoomIn);
            Assert.Greater(workbench.Zoom, notch, "+ a notch in");

            var waves = workbench.WavesRange;
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.Flex, waves.resolvedStyle.display, "up over the waves");
            Assert.AreEqual(1.0, workbench.Wave.Zoom, 1e-9, "sanity: the waves fitted");
            Assert.AreEqual(0f, waves.From, 1e-6f, "the stretch the whole run");
            Assert.AreEqual(1f, waves.To, 1e-6f);

            waves.PressAt(0.999f);   // its end
            waves.MoveBy(-0.5f);
            waves.Release();
            yield return null;
            Assert.AreEqual(2.0, workbench.Wave.Zoom, 1e-6, "its end dragged to the half: twice in");
            Assert.AreEqual(0.5f, waves.To, 1e-3f, "and the stretch shows it");

            waves.PressAt(0.25f);   // its middle
            waves.MoveBy(0.25f);
            waves.Release();
            yield return null;
            Assert.AreEqual(workbench.Wave.Span * 0.25, workbench.Wave.Start, workbench.Wave.Span * 1e-3, "its middle dragged: later in the run");
            Assert.AreEqual(2.0, workbench.Wave.Zoom, 1e-6, "at the same zoom");

            workbench.Wave.ZoomAbout(0f, -40);   // the wheel all the way out
            yield return null;
            Assert.AreEqual(0f, waves.From, 1e-6f, "the wheel moves the stretch too");
            Assert.AreEqual(1f, waves.To, 1e-6f);

            workbench.ShowTranscript();
            yield return null;
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.None, waves.resolvedStyle.display, "down over another tab");
        }

        /// <summary>
        /// The waves stand on whole screen pixels at any dock height (Ahmad, 2026-10-29: "why the lines so pale here and when I
        /// expand it more its the opposite"): their window and their rows, scrolled to the foot or not. Off a whole pixel a
        /// two-pixel line falls across three rows and comes out pale and soft, and the share changed as the dock was dragged.
        /// </summary>
        [UnityTest]
        public IEnumerator TheWaves_StandOnWholePixels_AtAnyDockHeight()
        {
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;
            workbench.Pause();
            var corners = new Vector3[4];
            foreach (float height in new[] { 300f, 301.5f, 350.7f, 452.3f })
            {
                workbench.SetDockHeight(height);
                yield return null;
                foreach (RectTransform rect in new[] { workbench.WavesWindow, workbench.WavesRows })
                {
                    rect.GetWorldCorners(corners);   // an overlay canvas: world is screen pixels
                    float top = corners[1].y;
                    Assert.AreEqual(Mathf.Round(top), top, 1e-3f, $"{rect.name}'s top at a dock {height} tall is on a whole pixel");
                }
            }
        }

        /// <summary>A homework file in the course's style, written for this test: the student's code goes between its markers.</summary>
        private const string TemplateMux =
            "// Homework: a 2-to-1 multiplexer. Written for BitSorter's tests, in the course's style.\n" +
            "module mux2 (input logic a, input logic b, input logic s, output logic y);\n" +
            "    // Put your code here\n" +
            "\n" +
            "    // End of your code\n" +
            "endmodule\n";

        /// <summary>
        /// FILE, EXPORT FOR SUBMISSION (Part 13e) is offered once a module came from a course template, and saves the template
        /// as given with the code on screen between its markers, in the Exports folder -- redirected while a test runs. Code
        /// typed and not yet applied is applied first, and code that cannot apply is refused, never handed in as the last text
        /// that did.
        /// </summary>
        [UnityTest]
        public IEnumerator FileExportForSubmission_SavesTheTemplateWithTheCodeOnScreenBetweenItsMarkers()
        {
            PutInTheImportFolder(("mux2.sv", TemplateMux), ("mux2_tb.sv", ImportedMuxBench));
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;

            yield return Click(WorkbenchPanel.FileButton);
            Assert.IsFalse(workbench.FileMenu.Offers(FileAction.ExportSubmission), "not offered while nothing came from a template");
            workbench.FileMenu.Close();
            yield return null;

            workbench.ImportFrom(FileImport.Folder);
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            Module mux = workbench.Session.Project.Find("mux2");
            Assert.AreEqual("mux2.sv", mux.Template?.File, "sanity: the import remembered the template");
            Assert.AreEqual("mux2", workbench.Session.Module, "sanity: the code shown is the design's");
            Assert.AreEqual(Documents.KeyOf("mux2"), workbench.DocumentKey, "sanity: the import is a circuit of its own (Part 15a)");
            string path = System.IO.Path.Combine(FileSaver.Folder, WaveExport.FileName("mux2 submission", "zip"));   // named after it
            Assert.IsNotNull(FileSaver.Redirected, "sanity: the Exports folder is the test's scratch one, never the player's");
            if (System.IO.File.Exists(path))
                System.IO.File.Delete(path);   // an earlier run's, in the scratch folder

            // Typed with a fault, and not applied: refused, and nothing saved. Typed on the code editor's clock, in
            // milliseconds (CodeEditorView), or the view would find the pause long over and apply clean code itself.
            Assert.IsTrue(workbench.Session.ShowsCode, "a course template opens on its code, to be written into (the review of #111)");
            CodeDocument code = workbench.Session.Code;
            code.Type(mux.Source.Replace("    // Put your code here\n", "    // Put your code here\n    assign y = s ? b : a\n"), Time.timeAsDouble * 1000.0);
            yield return Click(WorkbenchPanel.FileButton);
            Assert.IsTrue(workbench.FileMenu.Offers(FileAction.ExportSubmission), "offered: the design came from a template");
            yield return Click(FileMenu.ActionItem + FileAction.ExportSubmission);
            Assert.IsFalse(System.IO.File.Exists(path), "code on screen that does not apply is not handed in as the last that did");
            Assert.AreEqual(mux.Source, workbench.Session.Project.Find("mux2").Source, "and the document keeps the last code that worked");

            // Typed and not applied yet, then a look at the drawing: applied, then handed in (the review of #111 -- with the
            // drawing up, the older code went out without a word).
            code.Type(mux.Source.Replace("    // Put your code here\n", "    // Put your code here\n    assign y = s ? b : a;\n"), Time.timeAsDouble * 1000.0);
            workbench.Session.DrawCode(true);
            yield return null;
            Assert.IsTrue(workbench.Session.ShowsDrawingOfCode, "sanity: the drawing is up, the code out of sight");
            yield return Click(WorkbenchPanel.FileButton);
            Assert.IsTrue(code.Pending, "sanity: still typed and not applied, inside the editor's pause, as the export is chosen");
            yield return Click(FileMenu.ActionItem + FileAction.ExportSubmission);

            Assert.IsTrue(System.IO.File.Exists(path), path);
            string bytes = System.Text.Encoding.UTF8.GetString(System.IO.File.ReadAllBytes(path));
            StringAssert.Contains("-submission/mux2.sv", bytes, "under the template's own name");
            StringAssert.Contains("// Homework: a 2-to-1 multiplexer.", bytes, "the template as given");
            StringAssert.Contains("    // Put your code here\n    assign y = s ? b : a;\n", bytes, "with the code on screen between its markers");
            Assert.IsFalse(code.Pending, "applied on the way out");
            Assert.IsNull(workbench.Session.PendingCode, "and nothing left pending");
        }

        /// <summary>
        /// Every item the FILE menu shows fits it: a caption wider than its item runs out past the menu's edge. Shown on a
        /// template run by its testbench, so CONVERT (Part 13d) and EXPORT FOR SUBMISSION (13e) are both up.
        /// </summary>
        [UnityTest]
        public IEnumerator TheFileMenu_ShowsEveryItemsCaptionWhole()
        {
            PutInTheImportFolder(("mux2.sv", TemplateMux), ("mux2_tb.sv", ImportedMuxBench));
            yield return TestScene.Load();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            yield return null;
            workbench.ImportFrom(FileImport.Folder);
            yield return null;

            yield return Click(WorkbenchPanel.FileButton);
            Assert.IsTrue(workbench.FileMenu.Offers(FileAction.ConvertTestbench) && workbench.FileMenu.Offers(FileAction.ExportSubmission),
                "sanity: every item that can be is up");
            var tooWide = new System.Collections.Generic.List<string>();
            int measured = 0;
            foreach (FileAction action in System.Enum.GetValues(typeof(FileAction)))
            {
                UnityEngine.UIElements.Button item = ShellPanel.Find<UnityEngine.UIElements.Button>(FileMenu.ActionItem + action);
                if (item == null || item.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.None)
                    continue;
                Vector2 caption = item.MeasureTextSize(item.text, 0, UnityEngine.UIElements.VisualElement.MeasureMode.Undefined,
                    0, UnityEngine.UIElements.VisualElement.MeasureMode.Undefined);
                measured++;
                if (caption.x > item.contentRect.width + 0.5f)
                    tooWide.Add($"{item.text}: {caption.x:0} wide in {item.contentRect.width:0}");
            }

            workbench.FileMenu.Close();
            Assert.Greater(measured, 3, "sanity: the items were measured");
            Assert.IsEmpty(tooWide, "captions wider than their items");
        }

        /// <summary>Zoomed in, the minimap shows; a click on its left side moves the view there; FIT puts it away (Part 10d).</summary>
        [UnityTest]
        public IEnumerator TheMinimap_ShowsOffTheFit_AClickOnItMovesTheView_AndFitPutsItAway()
        {
            yield return TestScene.Load();
            yield return OpenTheReference();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            Assert.IsNull(workbench.Map, "at the fit, no map");

            for (int i = 0; i < 4; i++)
                yield return Tap(_keyboard.equalsKey);
            Minimap map = workbench.Map;
            Assert.IsNotNull(map, "zoomed in, the map is up");
            Rect2 before = map.Window;

            // A zoom moves the window on the map and draws nothing else of it: the map's drawing is the whole circuit's.
            WorkbenchGraphic[] graphics = GameObject.Find(WorkbenchPanel.RootName).GetComponentsInChildren<WorkbenchGraphic>();
            WorkbenchGraphic drawing = graphics.Single(g => g.Draws == WorkbenchGraphic.Layer.Minimap), frame = graphics.Single(g => g.Draws == WorkbenchGraphic.Layer.MinimapWindow);
            int drawn = drawing.Rebuilds, framed = frame.Rebuilds;
            Assert.Greater(drawing.VertexCount, 0, "sanity: the map is drawn");
            yield return Tap(_keyboard.equalsKey);
            yield return Tap(_keyboard.minusKey);
            Assert.AreEqual(drawn, drawing.Rebuilds, "the drawing kept");
            Assert.Greater(frame.Rebuilds, framed, "the window on it moved");
            Assert.AreEqual(WorldRect((RectTransform)drawing.transform), WorldRect((RectTransform)frame.transform), "and lies over it");

            // Beside the circuit's window, never on it (Part 10e): in its corner it hid what was there. In the side panel,
            // at its foot (Part 11b).
            RectTransform[] parts = GameObject.Find(WorkbenchPanel.RootName).GetComponentsInChildren<RectTransform>();
            Rect onMap = WorldRect(parts.Single(r => r.name == "minimap")), window = WorldRect(parts.Single(r => r.name == "schematic view"));
            Assert.IsFalse(onMap.Overlaps(window), $"the map, {onMap}, is over the circuit's window, {window}");
            Rect side = ShellPanel.ScreenRectOf(ShellPanel.Find<UnityEngine.UIElements.VisualElement>(WorkbenchPanel.SidePanelName));
            Assert.IsTrue(side.Contains(onMap.min) && side.Contains(onMap.max), $"the map, {onMap}, is not in the side panel, {side}");
            Assert.Less(onMap.yMin - side.yMin, side.yMax - onMap.yMax, "and at its foot");

            yield return ClickAtScreen(workbench.ScreenPointOfMap(new Vec2(map.Size.x * 0.1f, map.Size.y * 0.5f)));
            Assert.Less(workbench.Map.Window.center.x, before.center.x, "a click on the map's left moved the window left");
            Assert.AreEqual(0, Top(workbench).Parts.Count(p => workbench.Editor.Selection.HasPart(p.Id)), "and selected nothing under it");

            yield return Tap(_keyboard.fKey);
            Assert.IsNull(workbench.Map, "FIT puts it away");
        }

        private IEnumerator ClickAtScreen(Vector2 point)
        {
            Move(_mouse.position, point);
            yield return null;
            Press(_mouse.leftButton);
            yield return null;
            Release(_mouse.leftButton);
            yield return null;
            yield return null;
        }

        /// <summary>
        /// Part 15h-6e: stepping into the multicycle processor's controller opens on its state diagram, the state the run is in
        /// lit; over it the pointer is the diagram's, never the drawing's; DRAWING turns to the drawing of its code, GATES
        /// beside it again, and DIAGRAM back.
        /// </summary>
        [UnityTest]
        public IEnumerator AController_OpensOnItsDiagram_LitAsTheRunGoes_TheDrawingOneClickAway()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            int sample = -1;
            for (int i = 0; i < WorkbenchSamples.Chip.Count; i++)
                if (WorkbenchSamples.Chip[i].Name == "Multicycle RISC-V")
                    sample = i;
            workbench.ShowSample(sample);
            yield return null;
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            Assert.IsTrue(workbench.StepInto(workbench.Session.DrawnModule.Parts.First(p => p.Name == "control").Id));
            workbench.Session.Finish();
            workbench.Seek(6000);
            yield return null;
            yield return null;
            yield return null;

            ControllerView diagram = workbench.ControllerView;
            Assert.IsTrue(workbench.Session.ShowsController, "a whole controller opens on its diagram");
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.Flex, diagram.resolvedStyle.display);
            Assert.IsNotNull(diagram.Layout, "laid out once it has a size");
            Assert.AreEqual(11, diagram.Layout.Boxes.Count);
            Assert.GreaterOrEqual(diagram.LitState, 0, "the state the run is in, lit");
            Assert.AreEqual(WorkbenchPanel.DrawingCaption, workbench.ControllerSwitch.GetComponentInChildren<TMP_Text>().text);
            Assert.IsFalse(workbench.GatesSwitch.gameObject.activeSelf, "GATES belongs to the drawing");
            Assert.IsTrue(ShellPanel.OverControlAt(ShellPanel.ScreenPointOf(diagram)), "over the diagram the pointer is the diagram's");
            Assert.IsNull(ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.PartButtonName("and")),
                "PARTS offers nothing to place on the diagram, which takes no edit");
            StringAssert.Contains("textbook", ShellPanel.Find<UnityEngine.UIElements.Label>(WorkbenchPanel.CodeNoteName).text,
                "and says what it is looking at");

            yield return Click(WorkbenchPanel.ControllerSwitchName);
            yield return null;
            Assert.IsFalse(workbench.Session.ShowsController, "DRAWING");
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.None, diagram.resolvedStyle.display);
            Assert.AreEqual(WorkbenchPanel.DiagramCaption, workbench.ControllerSwitch.GetComponentInChildren<TMP_Text>().text);
            Assert.IsTrue(workbench.GatesSwitch.gameObject.activeSelf, "GATES beside it again");
            Assert.IsNotNull(ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.PartButtonName("and")),
                "and PARTS its parts, to place on the drawing");

            yield return Click(WorkbenchPanel.ControllerSwitchName);
            yield return null;
            Assert.IsTrue(workbench.Session.ShowsController, "and DIAGRAM back");
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.Flex, diagram.resolvedStyle.display);
            yield return null;
            Assert.Greater(diagram.WordCount, 40, "its words back with it, every state's and arrow's (the review of 15h-6e)");
        }

        /// <summary>
        /// Part 15h-5: a part selected on the drawing of code marks the line of the code it comes from in the CODE tab, in view;
        /// a click on a line of the code selects the parts it makes on the drawing, and the chip says how many.
        /// </summary>
        [UnityTest]
        public IEnumerator ThePartsOfADrawingOfCode_AndTheLinesOfItsCode_PointAtEachOther()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            int sample = -1;
            for (int i = 0; i < WorkbenchSamples.Chip.Count; i++)
                if (WorkbenchSamples.Chip[i].Name == "Written adder")
                    sample = i;
            workbench.ShowSample(sample);
            yield return null;
            yield return null;
            workbench.Pause();
            Assert.IsTrue(workbench.StepInto(Top(workbench).Parts.First(p => p is BlockPart).Id));
            workbench.Session.Finish();
            yield return null;
            yield return null;
            Assert.IsTrue(workbench.Session.ShowsDrawingOfCode, "sanity: the written adder as its drawing");

            yield return Click(WorkbenchPanel.CodeTabName);
            yield return null;
            CodeListingView listing = workbench.ListingView;
            CodeListing printed = workbench.Session.Listing;
            int body = printed.BodyLine(printed.FileOf(workbench.Session.Module));
            string[] code = WorkbenchSamples.AdderSource.Split('\n');

            OperatorPart plus = workbench.Session.DrawnModule.Parts.OfType<OperatorPart>().Single(p => p.Op == OperatorKind.Add);
            int line = workbench.Session.LineOfPart(plus.Id);
            StringAssert.Contains("a + b", code[line - 1], "the + comes from the assign");
            workbench.Editor.Selection.Pick(new CanvasTarget(CanvasTargetKind.Part, part: plus.Id), extend: false, toggle: false);
            yield return null;
            yield return null;
            CollectionAssert.AreEqual(new[] { line + body - 1 }, listing.Marked, "its line marked in the code");
            Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(listing.Field.textViewport, listing.ScreenPointOfLine(line + body - 1), null),
                "and in view");

            PortPart b = workbench.Session.DrawnModule.Parts.OfType<PortPart>().Single(p => p.Name == "b");
            int bLine = workbench.Session.LineOfPart(b.Id);
            StringAssert.Contains("input  logic [N-1:0] b", code[bLine - 1]);
            yield return ClickAtScreen(listing.ScreenPointOfLine(bLine + body - 1));
            CollectionAssert.AreEquivalent(new[] { b.Id }, workbench.Editor.Selection.Parts, "a click on b's line selects b");
            StringAssert.Contains("1 part selected on the drawing", workbench.ChipText);
            CollectionAssert.AreEqual(new[] { bLine + body - 1 }, listing.Marked, "and marks the line");

            yield return ClickAtScreen(listing.ScreenPointOfLine(body));
            StringAssert.Contains("makes no part of the drawing", workbench.ChipText, "a comment makes nothing");
            CollectionAssert.AreEquivalent(new[] { b.Id }, workbench.Editor.Selection.Parts, "and leaves the selection");

            // A drag over lines selects their text to copy, and nothing on the drawing (the review of 15h-5).
            string chip = workbench.ChipText;
            Move(_mouse.position, listing.ScreenPointOfLine(line + body - 1));
            yield return null;
            Press(_mouse.leftButton);
            yield return null;
            Vector2 from = listing.ScreenPointOfLine(line + body - 1), to = listing.ScreenPointOfLine(bLine + body - 1);
            for (int step = 1; step <= 6; step++)
            {
                Move(_mouse.position, Vector2.Lerp(from, to, step / 6f));
                yield return null;
            }
            Release(_mouse.leftButton);
            yield return null;
            yield return null;
            CollectionAssert.AreEquivalent(new[] { b.Id }, workbench.Editor.Selection.Parts, "a drag selects nothing on the drawing");
            Assert.AreEqual(chip, workbench.ChipText, "and says nothing");
        }

        /// <summary>
        /// Part 15h-6c: the start page opens a processor on the program asked for, its PROGRAM chip says it, and the chip's
        /// menu runs another, as one undo step.
        /// </summary>
        [UnityTest]
        public IEnumerator AProcessor_OpensOnTheProgramAskedFor_AndItsChipRunsAnother()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            int index = -1;
            for (int i = 0; i < WorkbenchSamples.All.Count; i++)
                if (WorkbenchSamples.All[i].Name == "Single-cycle RISC-V")
                    index = i;
            workbench.ShowHome();
            yield return null;
            yield return Click(WorkbenchPanel.ProcessorItem(index, "FIBONACCI"));
            yield return null;
            yield return null;
            Assert.AreEqual("FIBONACCI", workbench.Session.Choices.Single().Chosen, "opened on Fibonacci");
            Assert.AreEqual("PROGRAM: FIBONACCI", workbench.ProgramChoice != null ? "PROGRAM: " + BenchChoice.Said(workbench.ProgramChoice.Chosen).ToUpperInvariant() : null);
            Assert.AreEqual(UnityEngine.UIElements.DisplayStyle.Flex, ShellPanel.Find<UnityEngine.UIElements.Button>(WorkbenchPanel.ProgramButton).resolvedStyle.display);

            yield return Click(WorkbenchPanel.ProgramButton);
            yield return null;
            Assert.IsTrue(workbench.ChoiceMenu.IsOpen, "the chip opens its menu");
            yield return Click(ChoiceMenu.SlotName(2));
            yield return null;
            yield return null;
            Assert.AreEqual("ISA", workbench.Session.Choices.Single().Chosen, "ISA chosen from the menu");
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            yield return null;
            Assert.GreaterOrEqual(workbench.WaveWindow.End, workbench.Session.Run.Model.End - 1,
                "ISA's run shown whole, never Fibonacci's shorter window (the 15h-6c shots)");
            Assert.IsTrue(workbench.Session.Undo(), "one step");
            yield return null;
            Assert.AreEqual("FIBONACCI", workbench.Session.Choices.Single().Chosen);
        }

        /// <summary>
        /// M3 (Ahmad, 2026-11-02: every part of the processors described): a click on the single-cycle datapath's ALU puts
        /// what the code says of it at the head of the inspector's line -- what an ALU is for, not only "an instance of".
        /// </summary>
        [UnityTest]
        public IEnumerator AClickOnAProcessorsALU_SaysWhatItIsFor_InTheCodesOwnWords()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleIndex("Single-cycle RISC-V") + 1);
            yield return null;
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            if (workbench.Session.DrawnModule.FindPart("datapath") == null)
                Assert.IsTrue(workbench.StepInto(workbench.Session.DrawnModule.Parts.OfType<BlockPart>().First(b => b.Module == "scpu").Id),
                    "into the processor under its testbench");
            Assert.IsTrue(workbench.StepInto(workbench.Session.DrawnModule.FindPart("datapath").Id), "into the datapath");
            workbench.FitView();
            yield return null;
            yield return null;

            BlockPart alu = workbench.Session.DrawnModule.Parts.OfType<BlockPart>().Single(b => b.Name == "alu");
            PartOutline box = PartGeometry.Placed(workbench.Session.DrawnProject, alu, workbench.Session.DrawnModule.Layout.PlacementOf(alu.Id));
            yield return ClickAt(workbench, new BoardPoint((box.Left + box.Right) / 2, (box.Bottom + box.Top) / 2));
            Assert.IsTrue(workbench.Editor.Selection.Parts.Contains(alu.Id), "a click selects the ALU");
            StringAssert.StartsWith("The ALU: the result of an arithmetic instruction", workbench.InspectorSays,
                "the comment over its line, first");
            StringAssert.Contains("scpu_alu", workbench.InspectorSays, "then what the drawing says of it");
        }

        // 5 in a0, doubled by a function called with jal and left in memory at 0x100.
        private const string Doubling = "00500513\n00c000ef\n10a02023\n0000006f\n00a50533\n00008067\n";

        /// <summary>
        /// A student's own machine code (Ahmad, 2026-12-25): a processor's YOURS card opens the window on the example, LOAD AND RUN
        /// runs what is put in it and the TRANSCRIPT says what it left; the save keeps it for all three processors.
        /// </summary>
        [UnityTest]
        public IEnumerator AStudentsMachineCode_IsLoadedAndRun_AndKeptForEveryProcessor()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowHome();
            yield return null;
            yield return Click(WorkbenchPanel.ProcessorItem(SampleIndex("Single-cycle RISC-V"), "YOURS"));
            yield return null;
            yield return null;
            ProgramLoader loader = workbench.ProgramLoader;
            Assert.IsTrue(loader.IsOpen, "its card opens the window");
            StringAssert.Contains("00b50633", loader.Text.value, "on the example");
            Assert.AreEqual("SUM", workbench.Session.Choices.Single().Chosen, "nothing chosen until it is loaded");

            loader.Text.value = Doubling;
            Assert.AreEqual("6 instructions", loader.Status);
            yield return Click(ProgramLoader.LoadButton);
            yield return null;
            yield return null;
            Assert.IsFalse(loader.IsOpen, "loaded, and closed");
            Assert.AreEqual("YOURS", workbench.Session.Choices.Single().Chosen);
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            Assert.IsTrue(workbench.Transcript.Lines.Any(l => l.Text.Contains("100 = 0000000a")), "10 at 0x100, said in the transcript");

            workbench.ShowSample(SampleIndex("Pipelined RISC-V") + 1);
            yield return null;
            yield return null;
            Assert.AreEqual("SUM", workbench.Session.Choices.Single().Chosen, "another processor stays on its own program");
            workbench.Choose("PROGRAM", "YOURS");
            yield return null;
            Assert.IsTrue(loader.IsOpen);
            StringAssert.StartsWith("00500513  // 000: addi a0, zero, 5\n00c000ef  // 004: jal ra, 010\n", loader.Text.value,
                "and has the student's program ready, each word with what it says");

            var saved = new ProgressStore(ProgressStore.DefaultPath);
            saved.Load();
            StringAssert.StartsWith("00500513  // 000: addi a0, zero, 5\n", saved.OwnProgram, "written to the save, for the next launch");
            Assert.AreEqual("YOURS", saved.SamplePrograms("Single-cycle RISC-V")["PROGRAM"]);
        }

        /// <summary>
        /// What is not machine code is refused with its line and changes nothing; a file picked goes into the window and never to an
        /// import while it is up; CANCEL leaves the run as it was.
        /// </summary>
        [UnityTest]
        public IEnumerator TheProgramWindow_RefusesWhatIsNotMachineCode_AndTakesAFile()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleIndex("Multicycle RISC-V") + 1);
            yield return null;
            yield return null;
            workbench.OpenProgramLoader();
            yield return null;
            ProgramLoader loader = workbench.ProgramLoader;
            loader.Text.value = "00500513\naddi a0, a0, 1\n";
            yield return Click(ProgramLoader.LoadButton);
            yield return null;
            Assert.IsTrue(loader.IsOpen, "it stays up");
            StringAssert.StartsWith("Line 2: ", loader.Status);
            Assert.AreEqual("SUM", workbench.Session.Choices.Single().Chosen);

            loader.Picked(new[] { new SourceFile("double.hex", Doubling) });
            yield return null;
            Assert.AreEqual(Doubling, loader.Text.value, "the file is in the window");
            Assert.AreEqual("6 instructions", loader.Status);
            loader.Picked(new[] { new SourceFile("a.out", "\u007fELF\0") });
            StringAssert.StartsWith("a.out is not text", loader.Status);
            Assert.AreEqual(Doubling, loader.Text.value, "and what was there stays");

            yield return Click(ProgramLoader.CancelButton);
            yield return null;
            Assert.IsFalse(loader.IsOpen);
            Assert.AreEqual("SUM", workbench.Session.Choices.Single().Chosen);
            Assert.IsFalse(workbench.Session.Undo(), "nothing to take back");
        }

        /// <summary>
        /// The run holds still under the program window and goes on from there once it is cancelled: on a slow computer its frames
        /// were so long that OPEN A FILE reached the page after the browser had stopped counting the click, and nothing opened.
        /// </summary>
        [UnityTest]
        public IEnumerator TheRun_HoldsStillUnderTheProgramWindow()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleIndex("Single-cycle RISC-V") + 1);
            yield return null;
            yield return null;
            workbench.Session.Finish();
            yield return null;
            Assert.IsTrue(workbench.Playing, "a sample plays as it opens");
            double before = workbench.Time;
            for (int i = 0; i < 10; i++)
                yield return null;
            Assert.Greater(workbench.Time, before, "sanity: it plays");

            workbench.OpenProgramLoader();
            yield return null;
            double held = workbench.Time;
            for (int i = 0; i < 10; i++)
                yield return null;
            Assert.AreEqual(held, workbench.Time, "still while the window is open");

            yield return Click(ProgramLoader.CancelButton);
            for (int i = 0; i < 10; i++)
                yield return null;
            Assert.Greater(workbench.Time, held, "and on from there once it is shut");
        }

        private static int SampleIndex(string name)
        {
            for (int i = 0; i < WorkbenchSamples.All.Count; i++)
                if (WorkbenchSamples.All[i].Name == name)
                    return i;
            Assert.Fail("no sample " + name);
            return -1;
        }

        /// <summary>
        /// A sample opens on the program last chosen on it (Ahmad, 2026-11-02): it is made afresh as it opens, so the save
        /// keeps the choice -- from a start-page card, the chip, or an undo of one -- and puts it back with no step to undo.
        /// </summary>
        [UnityTest]
        public IEnumerator ASample_OpensOnTheProgramLastChosenOnIt()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            int index = SampleIndex("Pipelined RISC-V");
            workbench.ShowHome();
            yield return null;
            yield return Click(WorkbenchPanel.ProcessorItem(index, "FIBONACCI"));
            yield return null;
            yield return null;
            Assert.AreEqual("FIBONACCI", workbench.Session.Choices.Single().Chosen, "opened on Fibonacci from its card");
            long fibonacciEnd = workbench.Session.Project.Stimulus.End;

            IEnumerator Reopen()
            {
                workbench.ShowSample(1);           // another sample
                yield return null;
                yield return null;
                workbench.ShowSample(index + 1);   // and back, as its name on the start page opens it
                yield return null;
                yield return null;
            }

            yield return Reopen();
            Assert.AreEqual("FIBONACCI", workbench.Session.Choices.Single().Chosen, "opened again on the program last chosen");
            Assert.AreEqual(fibonacciEnd, workbench.Session.Project.Stimulus.End,
                "run to where Fibonacci stops, as when it was chosen -- not cut off at SUM's end (the M1 review)");
            Assert.IsFalse(workbench.Session.Undo(), "put back as it opened: no step to undo");

            yield return Click(WorkbenchPanel.ProgramButton);
            yield return null;
            yield return Click(ChoiceMenu.SlotName(2));
            yield return null;
            yield return null;
            Assert.AreEqual("ISA", workbench.Session.Choices.Single().Chosen, "ISA from the chip");
            Assert.IsTrue(workbench.Session.Undo());
            yield return null;
            yield return null;
            yield return Reopen();
            Assert.AreEqual("FIBONACCI", workbench.Session.Choices.Single().Chosen, "the undo remembered too: the program running is the one kept");

            workbench.ShowHome();
            yield return null;
            yield return Click(WorkbenchPanel.ProcessorItem(index, "SUM"));
            yield return null;
            yield return null;
            Assert.AreEqual("SUM", workbench.Session.Choices.Single().Chosen, "its SUM card puts it back on SUM");

            var saved = new ProgressStore(ProgressStore.DefaultPath);
            saved.Load();
            Assert.AreEqual("SUM", saved.SamplePrograms("Pipelined RISC-V")["PROGRAM"], "written to the save, for the next launch");
        }

        /// <summary>
        /// Every processor opens on the rows that show it working, after clk and rst (5.1, Ahmad: every program showed only
        /// those two), each found in its run; and another sample opens on its ports alone, as before.
        /// </summary>
        [UnityTest]
        public IEnumerator AProcessor_OpensOnTheRowsThatShowItWorking()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            foreach (string name in new[] { "Single-cycle RISC-V", "Multicycle RISC-V", "Pipelined RISC-V" })
            {
                workbench.ShowSample(SampleIndex(name) + 1);
                yield return null;
                yield return null;
                string[] keys = workbench.List.AllSignals.Select(s => s.Key).ToArray();
                CollectionAssert.AreEqual(new[] { "clk", "rst" }.Concat(WorkbenchSamples.StartingRows(name)).ToArray(), keys,
                    $"{name}: clk and rst, then the rows it names");
                Assert.IsTrue(workbench.List.AllSignals.All(s => s.Signal >= 0), $"{name}: every row found in its run");
            }

            workbench.ShowSample(SampleIndex("Full adder") + 1);
            yield return null;
            yield return null;
            CollectionAssert.AreEqual(new[] { "a", "b", "cin", "s", "cout" }, workbench.List.AllSignals.Select(s => s.Key).ToArray(),
                "the full adder on its ports alone");
        }

        /// <summary>
        /// A row dragged by its name moves (5.1, asked by Ahmad, 2026-11-11, "make sure there is no bug of this"): the full
        /// adder's cout, held by its name and dragged above a, goes on top, a line showing where while it is held; Escape
        /// while a row is held puts it back; and an edit of the circuit afterwards -- which put every port's row back in the
        /// layout's order (Part 10e) -- keeps the order made by hand.
        /// </summary>
        [UnityTest]
        public IEnumerator ARowDraggedByItsName_Moves_EscapePutsItBack_AndAnEditKeepsTheOrder()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleIndex("Full adder") + 1);
            yield return null;
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            yield return null;
            string[] Keys() => workbench.List.AllSignals.Select(s => s.Key).ToArray();
            CollectionAssert.AreEqual(new[] { "a", "b", "cin", "s", "cout" }, Keys(), "sanity: the full adder's rows");

            // Over a name, the status line says a name is a handle.
            Move(_mouse.position, workbench.RowNameOnScreen(4));
            yield return null;
            Assert.AreEqual(KeyMap.StatusFor(PointerArea.Names), workbench.StatusText);

            // cout pressed by its name: moved two pixels it is still a click.
            Vector2 from = workbench.RowNameOnScreen(4);
            Press(_mouse.leftButton);
            yield return null;
            Move(_mouse.position, from + new Vector2(0f, 2f));
            yield return null;
            Assert.IsFalse(workbench.DraggingARow, "two pixels: a click so far");

            // Dragged up over a, a little above its middle: the line stands over a, and nothing has moved yet.
            Vector2 rowStep = workbench.RowNameOnScreen(0) - workbench.RowNameOnScreen(1);
            Vector2 aboveA = workbench.RowNameOnScreen(0) + rowStep * 0.4f;
            for (int step = 1; step <= 4; step++)
            {
                Move(_mouse.position, Vector2.Lerp(from, aboveA, step / 4f));
                yield return null;
            }

            Assert.IsTrue(workbench.DraggingARow, "past four pixels, a drag of the row");
            Assert.AreEqual(0, workbench.RowDropShown, "the line over a, where it would go");
            CollectionAssert.AreEqual(new[] { "a", "b", "cin", "s", "cout" }, Keys(), "nothing moved while it is held");

            Release(_mouse.leftButton);
            yield return null;
            yield return null;
            CollectionAssert.AreEqual(new[] { "cout", "a", "b", "cin", "s" }, Keys(), "let go over a: cout on top");
            Assert.AreEqual(-1, workbench.RowDropShown, "and the line gone");
            Assert.IsTrue(workbench.List.Lines[0].Selected, "the row moved, selected");

            // a dragged to the foot, and Escape while it is held: back where it was.
            Vector2 a = workbench.RowNameOnScreen(1);
            Move(_mouse.position, a);
            yield return null;
            Press(_mouse.leftButton);
            yield return null;
            for (int step = 1; step <= 4; step++)
            {
                Move(_mouse.position, Vector2.Lerp(a, workbench.RowNameOnScreen(4) - rowStep * 0.4f, step / 4f));
                yield return null;
            }

            Assert.AreEqual(5, workbench.RowDropShown, "sanity: the line under the last row");
            Press(_keyboard.escapeKey);
            yield return null;
            Release(_keyboard.escapeKey);
            yield return null;
            Assert.IsFalse(workbench.DraggingARow, "Escape let it go");
            Assert.AreEqual(-1, workbench.RowDropShown, "the line gone with it");
            Release(_mouse.leftButton);
            yield return null;
            yield return null;
            CollectionAssert.AreEqual(new[] { "cout", "a", "b", "cin", "s" }, Keys(), "and put down nowhere");
            Assert.IsTrue(workbench.IsOpen, "Escape took the drag, and nothing else");

            // An edit of the circuit: the order made by hand stays.
            Assert.IsTrue(workbench.Session.CanTidy, "sanity: an edit to make");
            Assert.IsTrue(workbench.Session.Tidy().Done);
            yield return UntilReplayed(workbench);
            yield return null;
            CollectionAssert.AreEqual(new[] { "cout", "a", "b", "cin", "s" }, Keys(), "an edit keeps the order made by hand");
        }

        /// <summary>
        /// A bus's value reads without zooming in (5.1, Ahmad: a 64-bit value read only zoomed far in): over the single-cycle
        /// processor's run, whole, a box too narrow for its value shows as much of it as fits and an ellipsis; the pointer on a
        /// box puts up a tip with the whole value, the row's width and its time, and on a one-bit row none; and VALUES + over
        /// the values column -- or W -- shows every value whole there, VALUES - cutting them again.
        /// </summary>
        [UnityTest]
        public IEnumerator ABusValue_IsCutToItsBox_WholeInATip_AndTheValuesColumnWidens()
        {
            yield return TestScene.LoadSimulator();
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            workbench.ShowSample(SampleIndex("Single-cycle RISC-V") + 1);
            yield return null;
            yield return null;
            workbench.Pause();
            workbench.Session.Finish();
            workbench.Seek(workbench.Session.Run.Model.End);
            yield return null;
            yield return null;
            int pc = workbench.List.Lines.ToList().FindIndex(l => l.Signal?.Key == "pc");
            int clk = workbench.List.Lines.ToList().FindIndex(l => l.Signal?.Key == "clk");
            Assert.GreaterOrEqual(pc, 0, "sanity: the processor opens on pc");

            // A box too narrow for the whole value leaves out its leading zeros: pc's addresses whole without them.
            string[] labels = workbench.BusLabelsOf(pc).ToArray();
            Assert.IsTrue(labels.Any(l => l.Length < 8 && !l.EndsWith("\u2026") && !l.EndsWith("...")),
                "an address whole without its leading zeros where it fits: " + string.Join(" | ", labels.Take(8)));

            // Still too long, cut: an instruction's first characters and an ellipsis, two characters at the least.
            int instr = workbench.List.Lines.ToList().FindIndex(l => l.Signal?.Key == "instr");
            labels = workbench.BusLabelsOf(instr).ToArray();
            string[] cut = labels.Where(l => l.EndsWith("\u2026") || l.EndsWith("...")).ToArray();
            Assert.IsNotEmpty(cut, "boxes too narrow for an instruction show part of it: " + string.Join(" | ", labels.Take(8)));
            foreach (string label in cut)
            {
                string kept = label.TrimEnd('.', '\u2026');
                Assert.GreaterOrEqual(kept.Length, 1, "at least a character of the value");
                StringAssert.IsMatch("^[0-9A-FXZ]+$", kept, "the value's first characters, in hex");
                Assert.IsFalse(kept.Length > 1 && kept[0] == '0', "its leading zeros left out before it is cut: " + label);
            }

            // A tip with the whole value where the pointer is, on a box.
            Vector2 onPc = workbench.WaveScreenPointOf(workbench.Session.Run.Model.End * 0.5, pc);
            Move(_mouse.position, onPc);
            yield return null;
            yield return null;
            string tip = workbench.ValueTip;
            Assert.IsNotNull(tip, "a tip on pc's box");
            StringAssert.StartsWith("pc[31:0], 32 bits\n", tip);
            string[] lines = tip.Split('\n');
            StringAssert.IsMatch("^[0-9A-F]{8}h$", lines[1], "the whole value, eight hex digits and its h: " + lines[1]);
            StringAssert.Contains(" to ", lines[2], "the time it holds");

            Move(_mouse.position, workbench.WaveScreenPointOf(workbench.Session.Run.Model.End * 0.5, clk));
            yield return null;
            yield return null;
            Assert.IsNull(workbench.ValueTip, "no tip on a one-bit row");

            // The values column: cut to begin with, whole at a click on its head, cut again with W.
            Assert.IsFalse(workbench.WholeValues);
            Assert.AreEqual(WaveformView.ValuesCutCaption, workbench.ValuesHeadText);
            Assert.IsFalse(workbench.ReadoutWhole(pc), "sanity: a 32-bit value cut to the column");
            Move(_mouse.position, workbench.ValuesHeadOnScreen);
            yield return null;
            Assert.AreEqual(KeyMap.StatusFor(PointerArea.ValuesHead), workbench.StatusText, "the status line says what its head does");
            yield return ClickAtScreen(workbench.ValuesHeadOnScreen);
            Assert.IsTrue(workbench.WholeValues, "a click on its head");
            Assert.AreEqual(WaveformView.ValuesWholeCaption, workbench.ValuesHeadText);
            for (int row = 0; row < workbench.List.Lines.Count; row++)
                Assert.IsTrue(workbench.ReadoutWhole(row), $"row {row}'s value whole");
            CollectionAssert.AreEqual(new[] { "clk", "rst" }.Concat(WorkbenchSamples.StartingRows("Single-cycle RISC-V")).ToArray(),
                workbench.List.AllSignals.Select(s => s.Key).ToArray(), "the rows as they were");

            yield return Tap(_keyboard.wKey);
            Assert.IsFalse(workbench.WholeValues, "W cuts them again");
            Assert.IsFalse(workbench.ReadoutWhole(pc));
        }

        /// <summary>BitSorter launched onto a sample opens it on the program the save kept for it.</summary>
        [UnityTest]
        public IEnumerator ALaunchOntoASample_OpensItOnTheProgramKeptForIt()
        {
            var store = new ProgressStore(ProgressStore.DefaultPath);
            store.Load();
            store.LastOpen = Documents.SampleKey("Multicycle RISC-V");
            store.SetSampleProgram("Multicycle RISC-V", "PROGRAM", "ISA");
            store.SetSampleProgram("Pipelined RISC-V", "PROGRAM", "FIBONACCI");   // another sample's, which this one ignores
            store.Save();

            yield return TestScene.LoadSimulator();
            for (int i = 0; i < 5; i++)
                yield return null;
            WorkbenchPanel workbench = Find<WorkbenchPanel>();
            Assert.AreEqual("Multicycle RISC-V", WorkbenchSamples.Chip[workbench.Sample].Name, "sanity: launched onto the multicycle processor");
            Assert.AreEqual("ISA", workbench.Session.Choices.Single().Chosen, "on the program kept for it");
            long sumEnd = WorkbenchSamples.Chip[workbench.Sample].Build().Stimulus.End;
            Assert.Greater(workbench.Session.Project.Stimulus.End, sumEnd, "run to where ISA stops, far past SUM's end (the M1 review)");
            Assert.IsFalse(workbench.Session.Undo(), "no step to undo");
        }

        private static Rect WorldRect(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            return Rect.MinMaxRect(corners[0].x, corners[0].y, corners[2].x, corners[2].y);
        }
    }
}
