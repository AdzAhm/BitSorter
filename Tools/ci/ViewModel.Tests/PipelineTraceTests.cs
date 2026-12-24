using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BitSorter.Board;
using NUnit.Framework;

namespace BitSorter.ViewModel.Tests
{
    /// <summary>
    /// The PIPELINE tab's reading of a run: which instruction is in each stage of the pipelined processor, held to the same programs run
    /// on the single-cycle one, which has no pipeline to get wrong, and its instructions' text to the listings beside their words.
    /// </summary>
    public class PipelineTraceTests
    {
        private static Project Sample(string name, string program = "SUM")
        {
            var editor = new BoardEditor(WorkbenchSamples.All.Single(s => s.Name == name).Build());
            if (program != "SUM")
                Assert.IsTrue(editor.SetBenchParameter("PROGRAM", program).Done);
            return editor.Project;
        }

        private static WorkbenchModel Run(Project project)
        {
            double now = 0;
            var session = new WorkbenchSession(project, () => now += 0.01);
            session.Finish();
            return session.Run.Model;
        }

        private static PipelineTrace Trace(Project project)
        {
            PipelineTrace trace = PipelineTrace.Find(Run(project));
            Assert.IsNotNull(trace, "a pipeline is found");
            while (trace.Read(100)) { }
            Assert.IsTrue(trace.Done);
            return trace;
        }

        /// <summary>The PCs the single-cycle processor runs, one a cycle: the program's own order.</summary>
        private static List<uint> InOrder(string program)
        {
            WorkbenchModel model = Run(Sample("Single-cycle RISC-V", program));
            var design = model.Session.Design;
            var history = model.Session.History;
            bool found = model.Signals.TryFind("pc", out int pc) & model.Signals.TryFind("clk", out int clk) & model.Signals.TryFind("rst", out int rst);
            Assert.IsTrue(found);
            var ran = new List<uint>();
            for (int i = 0; i < history.ChangeCount(design.SignalAt(clk)); i++)
            {
                var change = history.Change(design.SignalAt(clk), i);
                if (change.Time == 0 || !change.Value.TryGetUInt64(out ulong one) || one != 1)
                    continue;
                history.ValueAt(design.SignalAt(rst), change.Time - 1).TryGetUInt64(out ulong held);
                if (held == 0 && history.ValueAt(design.SignalAt(pc), change.Time - 1).TryGetUInt64(out ulong at))
                    ran.Add((uint)at);
            }
            return ran;
        }

        [TestCase("SUM")]
        [TestCase("FIBONACCI")]
        [TestCase("ISA")]
        public void WhatIsNotDropped_IsWhatTheSingleCycleProcessorRuns_InItsOrder(string program)
        {
            PipelineTrace trace = Trace(Sample("Pipelined RISC-V", program));
            Assert.IsNull(trace.Problem);
            List<uint> want = InOrder(program), got = trace.Instructions.Where(i => !i.Dropped).Select(i => i.Address).ToList();
            Assert.Greater(want.Count, 30, "sanity: a program of some length");
            int both = Math.Min(want.Count, got.Count);
            CollectionAssert.AreEqual(want.Take(both), got.Take(both));
            Assert.GreaterOrEqual(got.Count, want.Count, "all of it");
        }

        [Test]
        public void AnInstruction_GoesThroughItsStagesInOrder_OneToAStage()
        {
            PipelineTrace trace = Trace(Sample("Pipelined RISC-V", "ISA"));
            foreach (PipelineInstruction i in trace.Instructions)
                for (int s = 1; s < i.Stages.Count; s++)
                    Assert.IsTrue(i.Stages[s] == i.Stages[s - 1] + 1 || i.Stages[s] == i.Stages[s - 1] && i.Stages[s] < 2, i.Name);
            for (int c = 0; c < trace.Cycles.Count; c++)
                for (int s = 0; s < 5; s++)
                    Assert.AreEqual(trace.Instructions.Select((x, n) => (x, n)).Where(x => x.x.StageIn(c) == s).Select(x => x.n).DefaultIfEmpty(-1).Single(),
                        trace.Cycles[c].Slots[s], $"cycle {c + 1}, {PipelineTrace.Stages[s]}");
            Assert.AreEqual(trace.Instructions.Count(i => i.Dropped), trace.Dropped);
            Assert.Greater(trace.Waited, 0, "the program loads a word and uses it at once");
            Assert.IsTrue(trace.Cycles.Any(c => c.ForwardFirst == 3) && trace.Cycles.Any(c => c.ForwardSecond != 0), "and forwards to both operands");
        }

        [Test]
        public void TheSum_ReadsAsATextbookDrawsIt()
        {
            PipelineTrace trace = Trace(Sample("Pipelined RISC-V"));
            string Row(int i) => string.Concat(trace.Instructions[i].Stages.Select(s => PipelineTrace.Letters[s])) + (trace.Instructions[i].Dropped ? "x" : "");
            Assert.AreEqual("addi s0, zero, 0", trace.Instructions[0].Text);
            CollectionAssert.AreEqual(new[] { "FDEMW", "FDEMW", "FDEMW", "FDEMW", "FDEMW", "FDEMW", "FDx", "Fx", "FDEMW" },
                Enumerable.Range(0, 9).Select(Row).ToArray(), "the loop's branch drops the two behind it");
            Assert.AreEqual(0x00cu, trace.Instructions[8].Address, "and goes back to its top");
            Assert.AreEqual("Cycle 6: add at 00c is handed t0 early, from addi at 004 in write-back.", trace.Say(5));
            Assert.AreEqual("Cycle 8: blt at 014 goes to 00c, so what was fetched behind it is dropped; blt at 014 is handed t0 early, from addi at 010 in memory.",
                trace.Say(7));
        }

        [Test]
        public void AMomentIsInItsCycle()
        {
            PipelineTrace trace = Trace(Sample("Pipelined RISC-V"));
            for (int c = 0; c < trace.Cycles.Count; c++)
            {
                Assert.AreEqual(c, trace.CycleAt(trace.Cycles[c].From));
                Assert.AreEqual(c, trace.CycleAt(trace.Cycles[c].To - 1));
            }
            Assert.AreEqual(0, trace.CycleAt(0));
        }

        /// <summary>The same processor named as another textbook names one: PCF, InstrD, StallD, FlushD and FlushE.</summary>
        [Test]
        public void StageLettersAfterTheNames_AreFoundToo()
        {
            Project project = Sample("Pipelined RISC-V", "ISA");
            foreach (Module module in project.Modules.Where(m => m.Source != null).ToList())
            {
                string text = module.Source;
                foreach ((string from, string to) in new[] { ("id_instr", "InstrD"), ("ex_rd", "RdE"), ("mem_rd", "RdM"), ("wb_rd", "RdW") })
                    text = Regex.Replace(text, $@"\b{from}\b", to);
                if (module.Name == "pcpu")
                    foreach ((string from, string to) in new[] { ("pc", "PCF"), ("instr", "InstrF"), ("stall", "StallD"), ("redirect", "FlushD") })
                        text = Regex.Replace(text, $@"(?<!\.)\b{from}\b", to);
                project = project.WithModule(module with { Source = text });
            }
            PipelineTrace renamed = Trace(project), plain = Trace(Sample("Pipelined RISC-V", "ISA"));
            Assert.IsNull(renamed.Problem);
            CollectionAssert.AreEqual(plain.Instructions.Select(i => (i.Address, i.First, i.Last, i.Dropped)),
                renamed.Instructions.Select(i => (i.Address, i.First, i.Last, i.Dropped)));
        }

        /// <summary>A pipeline that does not do what its signals say is not drawn as if it did.</summary>
        [Test]
        public void AFlushThatDoesNotFlush_StopsTheDiagram_SayingSo()
        {
            Project project = Sample("Pipelined RISC-V");
            Module top = project.Find("pcpu");
            string broken = Regex.Replace(top.Source, @"\.flush\(redirect\),(\s*)\.pc\(pc\)", ".flush(1'b0),$1.pc(pc)");
            Assert.AreNotEqual(top.Source, broken, "sanity: the flush of IF/ID is where it was");
            PipelineTrace trace = Trace(project.WithModule(top with { Source = broken }));
            StringAssert.StartsWith("In cycle 9 the circuit's decode stage does not hold", trace.Problem);
            Assert.AreEqual(8, trace.Cycles.Count, "what came before it is still shown");
        }

        [Test]
        public void NoOtherSample_HasAPipelineTab()
        {
            foreach ((string Name, string Says, Func<Project> Build) sample in WorkbenchSamples.All)
                Assert.AreEqual(sample.Name == "Pipelined RISC-V", PipelineTrace.Find(Run(sample.Build())) != null, sample.Name);
        }

        /// <summary>Every word of every program, read back as the listing beside it has it; a label is the address it stands at.</summary>
        [Test]
        public void EveryWord_ReadsBackAsItsListing()
        {
            int held = 0;
            foreach ((string file, string text) in WorkbenchProcessors.Files.Where(f => Regex.IsMatch(f.File, @"^rv_(sum|fib|isa)\.hex$")))
            {
                var lines = Regex.Matches(text, @"^([0-9a-f]{8})  // ([0-9a-f]+): (.*)$", RegexOptions.Multiline);
                Assert.Greater(lines.Count, 5, file);
                foreach (Match line in lines)
                {
                    uint word = Convert.ToUInt32(line.Groups[1].Value, 16), address = Convert.ToUInt32(line.Groups[2].Value, 16);
                    string want = Regex.Split(line.Groups[3].Value.Trim(), @"\s{2,}")[0], got = RiscVText.Of(word, address);
                    if (Regex.IsMatch(want, "^(b|jal )"))
                    {
                        int comma = want.LastIndexOf(',');
                        Match label = Regex.Match(text, $@"// ([0-9a-f]+): .*(<- |\(){Regex.Escape(want.Substring(comma + 2))}\b");
                        if (label.Success)
                            want = want.Substring(0, comma + 2) + label.Groups[1].Value;
                        else
                        {
                            want = want.Substring(0, comma);
                            got = got.Substring(0, got.LastIndexOf(','));
                        }
                    }
                    want = Regex.Replace(want, @"(?<!lui.*|auipc.*)0x([0-9a-f]+)", m => Convert.ToInt32(m.Groups[1].Value, 16).ToString());
                    if (want.StartsWith("auipc"))
                        want = Regex.Replace(want, " 0$", " 0x0");
                    Assert.AreEqual(want, got, $"{file} {line.Value}");
                    held++;
                }
            }
            Assert.Greater(held, 300);
        }
    }
}
