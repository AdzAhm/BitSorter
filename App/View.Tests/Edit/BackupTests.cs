using System.Collections.Generic;
using System.IO;
using System.Linq;
using BitSorter.Board;
using BitSorter.View;
using BitSorter.ViewModel;
using NUnit.Framework;

namespace BitSorter.EditMode.Tests
{
    /// <summary>All of a student's work in one file, and back: nothing here lost by adding one, and a file that is none refused with nothing changed.</summary>
    public class BackupTests
    {
        private string _here, _there;

        [SetUp]
        public void SetUp()
        {
            _here = Path.Combine(Path.GetTempPath(), "bitsorter-backup-here.json");
            _there = Path.Combine(Path.GetTempPath(), "bitsorter-backup-there.json");
            TearDown();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (string path in new[] { _here, _there })
                foreach (string beside in Directory.GetFiles(Path.GetDirectoryName(path), Path.GetFileName(path) + "*"))
                    File.Delete(beside);
        }

        private static ProgressStore Open(string path)
        {
            var store = new ProgressStore(path);
            store.Load();
            return store;
        }

        /// <summary>A circuit of <paramref name="inputs"/> inputs: another number is another circuit.</summary>
        private static Project Circuit(int inputs)
        {
            var editor = new BoardEditor(Project.New("mine"));
            for (int i = 0; i < inputs; i++)
                Assert.IsTrue(editor.Add("mine", new PortPart { Name = "a" + i }, new Placement(1, 2 * i)).Done);
            return editor.Project;
        }

        private static int Inputs(ProgressStore store, string key) =>
            store.TryGetProject(key, out Project project, new List<string>()) ? project.TopModule.Parts.Count : -1;

        private static ProgressFile Read(string text)
        {
            ProgressFile file = ProgressStore.ReadBackup(text, out string why);
            Assert.IsNotNull(file, why);
            return file;
        }

        /// <summary>The ways a layout gave its wires come with the circuit, each as it was, and are no key a backup is refused for.</summary>
        [Test]
        public void ABackup_KeepsTheWaysOfALaidOutCircuit()
        {
            Project laid = ProjectImporter.Import(new[] { new SourceFile("add.sv",
                "module add(input logic a, b, c, output logic s, co);\n  logic p, g, t;\n  xor x(p, a, b);\n  xor y(s, p, c);\n  and v(g, a, b);\n  and w(t, p, c);\n  or z(co, g, t);\nendmodule\n") }).Project;
            Module module = laid.TopModule;
            Assert.IsTrue(module.Wires.Count > 8 && module.Wires.All(w => module.Layout.Routes[w.Id].Laid != null), "sanity: every wire has a way");
            string key = Documents.KeyOf("add");
            ProgressStore here = Open(_here);
            here.SetProject(key, laid);
            Open(_there).Add(Read(here.Backup()), null);

            Assert.IsTrue(Open(_there).TryGetProject(key, out Project back, new List<string>()));
            foreach (Wire wire in module.Wires)
                CollectionAssert.AreEqual(module.Layout.Routes[wire.Id].Laid, back.TopModule.Layout.Routes[wire.Id].Laid);
        }

        [Test]
        public void ABackup_BroughtToAnotherComputer_HoldsEverything()
        {
            ProgressStore here = Open(_here);
            string adder = Documents.KeyOf("adder");
            here.SetProject(adder, Circuit(3));
            here.SetProject(WorkbenchSamples.MyCircuitKey, Circuit(2));
            here.SetProject("half-adder", Circuit(4));
            here.SetImported(adder, Circuit(1));
            here.SetLocked(adder, true);
            here.SetDrafts(adder, new Dictionary<string, string> { ["mine"] = "typed" });
            here.RecordExerciseBest("half-adder", 2, 1);
            here.MarkComplete("half-adder");

            foreach (bool replace in new[] { false, true })
            {
                ProgressStore there = Open(_there + replace);
                ProgressFile file = Read(here.Backup());
                Assert.AreEqual((2, 1), ProgressStore.InBackup(file));
                if (replace)
                {
                    there.SetProject(Documents.KeyOf("old"), Circuit(5));
                    there.ReplaceWith(file);
                }
                else
                {
                    BackupAdded added = there.Add(file, null);
                    Assert.AreEqual((2, 0, 0, 1, 0), (added.Circuits, added.Renamed, added.Same, added.Solved, added.AnswersLeft));
                }

                there = Open(_there + replace);   // as the next visit reads it
                Assert.AreEqual((3, 2, 4), (Inputs(there, adder), Inputs(there, WorkbenchSamples.MyCircuitKey), Inputs(there, "half-adder")));
                Assert.IsTrue(there.TryGetImported(adder, out Project imported, null) && imported.TopModule.Parts.Count == 1);
                Assert.IsTrue(there.IsLocked(adder));
                Assert.AreEqual("typed", there.Drafts(adder)["mine"]);
                Assert.IsTrue(there.IsComplete("half-adder"));
                Assert.IsTrue(there.TryGetExerciseBest("half-adder", out int gates, out long? settle) && gates == 2 && settle == 1);
                Assert.IsFalse(there.HasProject(Documents.KeyOf("old")), "replaced");
            }
        }

        [Test]
        public void Adding_LosesNothingHere_AndTwiceAddsNothingMore()
        {
            ProgressStore away = Open(_there);
            string adder = Documents.KeyOf("adder"), same = Documents.KeyOf("same");
            away.SetProject(adder, Circuit(3));
            away.SetProject(same, Circuit(6));
            away.SetProject(WorkbenchSamples.MyCircuitKey, Circuit(2));
            away.SetProject("half-adder", Circuit(4));
            away.SetLocked(adder, true);
            ProgressFile file = Read(away.Backup());

            ProgressStore here = Open(_here);
            here.SetProject(Documents.KeyOf("Adder"), Circuit(5));   // the same name, in another case
            here.SetProject(same, Circuit(6));
            here.SetProject(WorkbenchSamples.MyCircuitKey, Circuit(7));
            here.SetProject("half-adder", Circuit(8));
            BackupAdded added = here.Add(file, null);
            Assert.AreEqual((2, 2, 1, 0, 1), (added.Circuits, added.Renamed, added.Same, added.Solved, added.AnswersLeft));
            Assert.AreEqual((5, 6, 7, 8), (Inputs(here, Documents.KeyOf("Adder")), Inputs(here, same), Inputs(here, WorkbenchSamples.MyCircuitKey), Inputs(here, "half-adder")));
            Assert.AreEqual(3, Inputs(here, Documents.KeyOf("adder 2")), "under a name of its own");
            Assert.IsTrue(here.IsLocked(Documents.KeyOf("adder 2")) && !here.IsLocked(Documents.KeyOf("Adder")), "its lock with it");
            Assert.AreEqual(2, Inputs(here, Documents.KeyOf(Documents.MyCircuitName + " 2")));

            int held = here.ProjectKeys().Length;
            added = here.Add(file, null);
            Assert.AreEqual((0, 3), (added.Circuits, added.Same));
            Assert.AreEqual(held, here.ProjectKeys().Length);
        }

        [Test]
        public void ABlankMyCircuit_TakesTheBackups_UnlessItIsOpen()
        {
            ProgressStore away = Open(_there);
            away.SetProject(WorkbenchSamples.MyCircuitKey, Circuit(2));
            away.SetProject("half-adder", Circuit(4));
            ProgressFile file = Read(away.Backup());

            ProgressStore here = Open(_here);
            here.SetProject(WorkbenchSamples.MyCircuitKey, WorkbenchSamples.Blank());
            Assert.AreEqual(0, here.Add(file, "half-adder").Renamed);
            Assert.AreEqual(2, Inputs(here, WorkbenchSamples.MyCircuitKey));
            Assert.AreEqual(-1, Inputs(here, "half-adder"), "open here: the next edit would write over it");

            here = Open(_here + "2");
            here.Add(file, WorkbenchSamples.MyCircuitKey);
            Assert.AreEqual(2, Inputs(here, Documents.KeyOf(Documents.MyCircuitName + " 2")));
        }

        [TestCase("")]
        [TestCase("not a backup")]
        [TestCase("{\"name\":\"another program's\"}")]
        [TestCase("[1,2]")]
        [TestCase("{\"format\":5,\"projects\":[{\"key\":")]
        public void AFileThatIsNone_IsRefused_InWords(string text)
        {
            Assert.IsNull(ProgressStore.ReadBackup(text, out string why));
            StringAssert.Contains("not a BitSorter backup", why);
        }

        [Test]
        public void ANewerBitSortersBackup_IsRefused()
        {
            Assert.IsNull(ProgressStore.ReadBackup("{\"format\":" + (ProjectRecord.Format + 1) + ",\"completed\":[\"a\"]}", out string why));
            StringAssert.Contains("newer", why);
            Assert.IsNull(ProgressStore.ReadBackup("{\"format\":" + ProjectRecord.Format + ",\"completed\":[\"a\"],\"glow\":true}", out why));
            StringAssert.Contains("newer", why);
        }

        [Test]
        public void TheStudentsMachineCode_IsBroughtBack_ButNeverOverTheirsHere()
        {
            ProgressStore here = Open(_here), there = Open(_there);
            here.OwnProgram = "0000006f\n";
            ProgressFile file = Read(here.Backup());

            Assert.IsFalse(there.Add(file, null).ProgramLeft);
            Assert.AreEqual("0000006f\n", Open(_there).OwnProgram, "added where there was none, and saved");
            Assert.IsFalse(there.Add(file, null).ProgramLeft, "the same again is nothing left out");

            there.OwnProgram = "00500513\n";
            BackupAdded added = there.Add(file, null);
            Assert.IsTrue(added.ProgramLeft);
            Assert.AreEqual("00500513\n", there.OwnProgram);
            StringAssert.EndsWith("; the processors keep the machine code you have here", WorkbenchPanel.AddedWords(added));

            there.ReplaceWith(file);
            Assert.AreEqual("0000006f\n", Open(_there).OwnProgram);
        }

        [Test]
        public void WhatWasAdded_IsSaid()
        {
            Assert.AreEqual("added 1 circuit and 2 solved exercises", WorkbenchPanel.AddedWords(new BackupAdded { Circuits = 1, Solved = 2 }));
            Assert.AreEqual("added 3 circuits and 0 solved exercises, 1 under a new name; 1 circuit was here already; 2 exercises keep the answers you have here",
                WorkbenchPanel.AddedWords(new BackupAdded { Circuits = 3, Renamed = 1, Same = 1, AnswersLeft = 2 }));
        }
    }
}
