using System.Linq;
using BitSorter.Board;
using NUnit.Framework;

namespace BitSorter.ViewModel.Tests
{
    /// <summary>
    /// A student's own machine code on the processor samples (Ahmad, 2026-12-25): what is read as a program and what is refused,
    /// and each processor running one -- a loop, a call through the stack, an array sorted -- to the results worked out by hand.
    /// </summary>
    public class MachineCodeTests
    {
        private static uint[] WordsOf(string text)
        {
            MachineCode code = MachineCode.Read(text);
            Assert.IsNull(code.Error, code.Error);
            return code.Words.Select(w => w.Word).ToArray();
        }

        [TestCase("00500513\n0000006f")]
        [TestCase("0x00500513, 0x0000006F")]
        [TestCase("00500513 0000006f")]
        [TestCase("\uFEFF00500513  # five\r\n\r\n; the end\r\n0000006f // stop\r\n")]
        [TestCase("00000000010100000000010100010011\n0000_0000_0000_0000_0000_0000_0110_1111")]
        [TestCase("00000000 <main>:\n   0:\t00500513          \tli\ta0,5\n   4:\t0000006f          \tj\t4 <main+0x4>\n")]
        public void AProgram_IsReadHoweverItIsWritten(string text) => CollectionAssert.AreEqual(new[] { 0x00500513u, 0x0000006fu }, WordsOf(text));

        [Test]
        public void ACommentWrittenHere_IsMadeAgain_AndTheStudentsOwnIsKept()
        {
            string image = MachineCode.Read("00700513  // 000: addi a0, zero, 6\n00700593  // seven\n0000006f").Image;
            Assert.That(image, Is.EqualTo("00700513  // 000: addi a0, zero, 7\n00700593  // seven\n0000006f  // 008: jal zero, 008\n"));
        }

        [Test]
        public void AProgramWithNoEnd_IsGivenAJumpToItself_AndOnlyOnce()
        {
            MachineCode code = MachineCode.Read("00500513 // five\n\n\n");
            CollectionAssert.AreEqual(new[] { 0x00500513u, 0x0000006fu }, code.Words.Select(w => w.Word).ToArray());
            Assert.AreEqual(1, code.Given);
            Assert.IsTrue(code.Words[1].Added);
            MachineCode again = MachineCode.Read(code.Image);
            Assert.AreEqual(code.Image, again.Image, "read again, it is as it was");
            Assert.AreEqual(2, again.Words.Count);
            StringAssert.Contains("00500513  // five\n", code.Image, "the student's own comments are kept");
        }

        [TestCase("", 0, "Paste a program")]
        [TestCase("// nothing here\n", 0, "Paste a program")]
        [TestCase("00500513\naddi a0, zero, 5", 2, "addi is not machine code")]
        [TestCase("00500513\n\n0050513", 3, "0050513 has 7 digits")]
        [TestCase("0x00500513a", 1, "has 9 digits")]
        [TestCase("@0\n00500513", 1, "@0 is an address")]
        [TestCase("0050051g", 1, "is not machine code")]
        [TestCase("0x", 1, "is not machine code")]
        [TestCase("00500513 /* five */", 1, "/* is not machine code")]
        public void WhatIsNotAProgram_IsRefused_SayingWhere(string text, int line, string why)
        {
            MachineCode code = MachineCode.Read(text);
            Assert.AreEqual(line, code.ErrorLine);
            StringAssert.Contains(why, code.Error);
            Assert.IsNull(code.Image);
        }

        [Test]
        public void AProgramAsLongAsTheMemory_IsTaken_AndOneLongerIsNot()
        {
            string Nops(int count) => string.Join("\n", Enumerable.Repeat("00000013", count));
            Assert.AreEqual(1024, MachineCode.Read(Nops(1023)).Words.Count, "the end in the last word");
            StringAssert.Contains("no jump to itself", MachineCode.Read(Nops(1024)).Error);
            Assert.IsNull(MachineCode.Read(Nops(1023) + "\n0000006f").Error);
            Assert.AreEqual(1025, MachineCode.Read(Nops(1025)).ErrorLine);
        }

        [TestCase("00050503", "runs as lw")]      // lb a0, 0(a0)
        [TestCase("00a50023", "runs as sw")]      // sb a0, 0(a0)
        [TestCase("02b50533", "no multiply")]   // mul a0, a0, a1
        [TestCase("00000073", "no system calls")]   // ecall
        [TestCase("ffffffff", "skipped")]
        [TestCase("00500513", null)]
        public void WhatTheProcessorsDoNotRun_IsSaid(string word, string trouble)
        {
            MachineCode code = MachineCode.Read(word);
            Assert.IsNull(code.Error);
            Assert.AreEqual(trouble == null ? 0 : 1, code.Troubled);
            if (trouble == null)
                Assert.IsNull(code.Words[0].Trouble);
            else
                StringAssert.Contains(trouble, code.Words[0].Trouble);
        }

        /// <summary>Every word the three built-in programs hold is one the processors run.</summary>
        [Test]
        public void TheBuiltInPrograms_AreAllInstructionsTheProcessorsRun()
        {
            foreach ((string file, string text) in WorkbenchProcessors.Files.Where(f => f.File is "rv_sum.hex" or "rv_fib.hex" or "rv_isa.hex" or "rv_own.hex"))
            {
                MachineCode code = MachineCode.Read(text);
                Assert.IsNull(code.Error, file);
                Assert.AreEqual(0, code.Troubled, file);
                Assert.AreEqual(code.Given, code.Words.Count, file + " ends itself");
            }
        }

        // Assembled for these tests. Factorial of 5 by a recursive call, its frames on the stack, multiplying by adding; ends on a
        // plain fall off its last word after a jump over the function.
        private const string Factorial =
            "00500513\n" +   // 00 addi a0, zero, 5
            "008000ef\n" +   // 04 jal  ra, 0c
            "0480006f\n" +   // 08 jal  zero, 50
            "ff810113\n" +   // 0c addi sp, sp, -8
            "00112223\n" +   // 10 sw   ra, 4(sp)
            "00a12023\n" +   // 14 sw   a0, 0(sp)
            "00100293\n" +   // 18 addi t0, zero, 1
            "02a2d263\n" +   // 1c bge  t0, a0, 40
            "fff50513\n" +   // 20 addi a0, a0, -1
            "fe9ff0ef\n" +   // 24 jal  ra, 0c
            "00012303\n" +   // 28 lw   t1, 0(sp)
            "00000393\n" +   // 2c addi t2, zero, 0
            "00a383b3\n" +   // 30 add  t2, t2, a0
            "fff30313\n" +   // 34 addi t1, t1, -1
            "fe031ce3\n" +   // 38 bne  t1, zero, 30
            "0003e533\n" +   // 3c or a0, t2, zero
            "00412083\n" +   // 40 lw   ra, 4(sp)
            "00810113\n" +   // 44 addi sp, sp, 8
            "00008067\n" +   // 48 jalr zero, 0(ra)
            "00000013\n" +   // 4c addi zero, zero, 0
            "00a02023\n";    // 50 sw   a0, 0(zero)

        private static WorkbenchSession Open(string sample)
        {
            double now = 0;
            var session = new WorkbenchSession(WorkbenchSamples.All.Single(s => s.Name == sample).Build(), () => now += 0.01);
            session.Finish();
            return session;
        }

        private static string Printed(WorkbenchSession session) =>
            string.Join("\n", session.Run.Model.Session.History.Messages.Select(m => m.Text));

        [TestCase("Single-cycle RISC-V")]
        [TestCase("Multicycle RISC-V")]
        [TestCase("Pipelined RISC-V")]
        public void EachProcessor_RunsAStudentsOwnProgram_AsOneStep(string sample)
        {
            WorkbenchSession session = Open(sample);
            session.Locked = true;   // the lock keeps the circuit, not what is run
            Assert.IsNotNull(session.OwnProgram);
            EditResult loaded = session.LoadProgram(Factorial);
            Assert.IsTrue(loaded.Done, loaded.Refusal);
            session.Finish();
            string said = Printed(session);
            Assert.AreEqual("YOURS", session.Choices.Single().Chosen);
            StringAssert.Contains("x10 a0   = 00000078  120", said, "5! is 120");
            StringAssert.Contains("x2  sp   = 00001000  4096", said, "the stack back where it began");
            StringAssert.Contains("000 = 00000078  120", said, "and stored, the word before the end landed");
            StringAssert.Contains("ffc = 00000008  8", said, "the first return address, at the top of memory");
            Assert.IsFalse(said.Contains("xxxxxxxx"), said);

            Assert.IsTrue(session.LoadProgram(session.OwnProgram).Done);
            Assert.IsNull(session.Replay, "the program running, loaded again, is no step and no run");
            Assert.IsTrue(session.Undo());
            session.Finish();
            StringAssert.Contains("the sum of 1 to 10: 55", Printed(session), "one step back");
        }

        [Test]
        public void TextThatIsNoProgram_ChangesNothing()
        {
            WorkbenchSession session = Open("Single-cycle RISC-V");
            Project was = session.Project;
            EditResult refused = session.LoadProgram("addi a0, zero, 5");
            Assert.IsFalse(refused.Done);
            StringAssert.StartsWith("Line 1: ", refused.Refusal);
            Assert.AreSame(was, session.Project);
            Assert.IsFalse(Open("Full adder").LoadProgram("00500513").Done, "a circuit that is no processor");
        }

        [TestCase("Single-cycle RISC-V")]
        [TestCase("Multicycle RISC-V")]
        [TestCase("Pipelined RISC-V")]
        public void AProgramThatNeverEnds_IsStopped_AndSaysHowToEndOne(string sample)
        {
            WorkbenchSession session = Open(sample);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Assert.IsTrue(session.LoadProgram("00150513\nffdff06f").Done);   // addi a0, a0, 1; jal zero, -4
            long loaded = clock.ElapsedMilliseconds;
            session.Finish();
            TestContext.Out.WriteLine($"{sample}: {loaded} ms to load, {clock.ElapsedMilliseconds} ms in all, to {session.Run.Model.End}, {System.GC.GetTotalMemory(true) >> 20} MB");
            StringAssert.Contains("TIMEOUT: still running after", Printed(session));
        }
    }
}
