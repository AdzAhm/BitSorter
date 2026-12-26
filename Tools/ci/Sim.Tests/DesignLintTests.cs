using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BitSorter.SystemVerilog.Syntax;
using NUnit.Framework;

namespace BitSorter.Sim.Tests
{
    /// <summary>
    /// The design's lint (Part 14e), what ModelSim's <c>vlog</c> warns of: a signal read that nothing drives (SV0402), one
    /// set inside a block that nothing reads (SV0403), a net with drivers that cannot all let go (SV0404), and a plain value
    /// given to something narrower (SV0405). Each a warning at its line, never stopping the run; each raised by a design
    /// written here to raise it, and by none that should not.
    /// </summary>
    public class DesignLintTests
    {
        private static Elaboration Elaborate(string text)
        {
            SyntaxTree tree = SyntaxReader.ReadText(text, "lint.sv");
            Assert.IsEmpty(tree.Diagnostics, string.Join("\n", tree.Diagnostics));
            Elaboration e = Elaborator.Elaborate(tree);
            Assert.IsFalse(e.HasErrors, string.Join("\n", e.Diagnostics));
            Assert.IsNotNull(e.Design, "a warning, not an error: it still runs");
            return e;
        }

        private static Diagnostic[] Said(Elaboration e, string code) => e.Diagnostics.Where(d => d.Code == code).ToArray();

        private static readonly string[] DesignCodes =
        {
            ElaborationCodes.Undriven, ElaborationCodes.NeverRead, ElaborationCodes.SeveralDrivers, ElaborationCodes.Truncated,
            ElaborationCodes.SharedVariable, ElaborationCodes.MissingFromList, ElaborationCodes.NoEdge,
        };

        [Test]
        public void ASignalReadThatNothingDrives_IsSaid_AtItsDeclaration_WithWhatItReads()
        {
            Elaboration e = Elaborate(@"module top (input logic a, output logic y, z);
    wire w;
    logic v;
    assign y = a & w;
    assign z = a | v;
endmodule");

            Diagnostic net = Said(e, ElaborationCodes.Undriven).Single(d => d.Message.StartsWith("w "));
            Assert.AreEqual("w is read, but nothing drives or sets it, so it reads z.", net.Message);
            Assert.AreEqual(2, net.Location.Line, "where it is declared");
            Assert.AreEqual(DiagnosticSeverity.Warning, net.Severity);
            StringAssert.EndsWith("so it reads x.", Said(e, ElaborationCodes.Undriven).Single(d => d.Message.StartsWith("v ")).Message, "a variable reads x");
        }

        [Test]
        public void ASignalSetThatNothingReads_IsSaidInsideABlock_ButNotOnTheTop_WhoseSignalsAreWatched()
        {
            Elaboration e = Elaborate(@"module half (input logic a, b, output logic s);
    logic spare;
    assign spare = a & b;
    assign s = a ^ b;
endmodule

module top (input logic a, b, output logic s);
    logic seen;
    assign seen = a | b;
    half h1 (.a(a), .b(b), .s(s));
    half h2 (.a(b), .b(a), .s());
endmodule");

            Diagnostic spare = Said(e, ElaborationCodes.NeverRead).Single();
            Assert.AreEqual("spare is set, but nothing reads it.", spare.Message, "once, though placed twice");
            Assert.AreEqual(2, spare.Location.Line);
        }

        [Test]
        public void SeveralDriversOnANet_AreSaid_UnlessEveryOneCanLetGo()
        {
            Elaboration clash = Elaborate(@"module top (input logic a, b, output wire y);
    wire w;
    assign w = a;
    assign w = b;
    assign y = w;
endmodule");
            Diagnostic said = Said(clash, ElaborationCodes.SeveralDrivers).Single();
            StringAssert.StartsWith("w has 2 drivers on the same bits", said.Message);
            StringAssert.Contains("bufif1", said.Message, "and says the way a bus is driven");

            Assert.IsEmpty(Said(Elaborate(@"module top (input logic a, b, en, output wire y);
    bufif1 g1 (y, a, en);
    bufif0 g2 (y, b, en);
endmodule"), ElaborationCodes.SeveralDrivers), "two tri-state gates");

            Assert.IsEmpty(Said(Elaborate(@"module top (input logic a, b, en, output wire y);
    assign y = en ? a : 1'bz;
    assign y = en ? 1'bz : b;
endmodule"), ElaborationCodes.SeveralDrivers), "two assignments that let go");

            Assert.IsEmpty(Said(Elaborate(@"module top (input logic a, b, output wire [1:0] y);
    assign y[0] = a;
    assign y[1] = b;
endmodule"), ElaborationCodes.SeveralDrivers), "each on bits of its own");
        }

        /// <summary>
        /// A bus driven the course's way through a module and a net between (the 14e review): a tri-state block placed twice
        /// on one wire, a net that lets go passed on, a z replicated -- each lets go, so nothing is said.
        /// </summary>
        [Test]
        public void ABusDrivenThroughAPortOrANetBetween_IsSaidNothingOf()
        {
            Assert.IsEmpty(Said(Elaborate(@"module tri_buf (input logic a, en, output wire y);
    assign y = en ? a : 1'bz;
endmodule

module top (input logic a, b, ea, eb, output wire bus);
    tri_buf ta (.a(a), .en(ea), .y(bus));
    tri_buf tb (.a(b), .en(eb), .y(bus));
endmodule"), ElaborationCodes.SeveralDrivers), "through a port");

            Assert.IsEmpty(Said(Elaborate(@"module top (input logic a, b, ea, eb, output wire bus);
    wire ya, yb;
    assign ya = ea ? a : 1'bz;
    bufif1 g (yb, b, eb);
    assign bus = ya;
    assign bus = yb;
endmodule"), ElaborationCodes.SeveralDrivers), "through a net between");

            Assert.IsEmpty(Said(Elaborate(@"module top (input logic [7:0] a, b, input logic ea, eb, output wire [7:0] bus);
    assign bus = ea ? a : {8{1'bz}};
    assign bus = eb ? b : {4'bz, 4'bz};
endmodule"), ElaborationCodes.SeveralDrivers), "a z replicated, or joined");

            Assert.IsNotEmpty(Said(Elaborate(@"module top (input logic a, b, output wire bus);
    wire ya;
    assign ya = a;
    assign bus = ya;
    assign bus = b;
endmodule"), ElaborationCodes.SeveralDrivers), "a net passed on that cannot let go is still said");
        }

        /// <summary>A signal read only inside a function a continuous assignment calls is read (the 14e review).</summary>
        [Test]
        public void ASignalReadInAFunctionAnAssignmentCalls_IsRead()
        {
            Assert.IsEmpty(Said(Elaborate(@"module sub (input logic [3:0] a, output logic [3:0] y);
    logic [3:0] mask;
    function automatic logic [3:0] f(input logic [3:0] v);
        return v & mask;
    endfunction
    assign mask = 4'hA;
    assign y = f(a);
endmodule

module top (input logic [3:0] a, output logic [3:0] y);
    sub s (.a(a), .y(y));
endmodule"), ElaborationCodes.NeverRead));
        }

        /// <summary>A forced net is set; a 2-state variable never set reads 0, not x (the 14e review).</summary>
        [Test]
        public void AForceSets_AndATwoStateVariableReadsZero()
        {
            Elaboration e = Elaborate(@"module top (output logic y, z);
    wire w;
    bit flag;
    initial force w = 1'b1;
    assign y = w;
    assign z = flag;
endmodule");

            Diagnostic undriven = Said(e, ElaborationCodes.Undriven).Single();
            Assert.AreEqual("flag is read, but nothing drives or sets it, so it reads 0.", undriven.Message, "and not w, which is forced");
        }

        /// <summary>Thirty thousand one-bit drivers of one bus, a generate loop's, are checked in a moment (the 14e review).</summary>
        [Test]
        public void ManyDriversOfOneBus_AreCheckedInAMoment()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Elaboration e = Elaborate(@"module top (input logic [29999:0] a, output wire [29999:0] w);
    genvar i;
    for (i = 0; i < 30000; i++) begin : bit_
        assign w[i] = a[i];
    end
endmodule");
            Assert.IsEmpty(Said(e, ElaborationCodes.SeveralDrivers));
            Assert.Less(watch.ElapsedMilliseconds, 5000, "a sweep, not every pair");
        }

        [Test]
        public void APlainValueGivenToSomethingNarrower_IsSaidTruncated_ButNotASumNorANumberNorAnInt()
        {
            Elaboration e = Elaborate(@"module top (input logic [3:0] x, output logic [1:0] n, m, k, c);
    localparam LONG = 32'h2;
    assign n = x;
    assign m = x + 4'd1;
    assign k = 4'd3;
    assign c = LONG;
    logic [1:0] w;
    always_comb begin
        w = 2'd0;
        for (int i = 0; i < 3; i++)
            w = i;
    end
endmodule");

            Assert.AreEqual(1, Said(e, ElaborationCodes.Truncated).Length,
                string.Join(" | ", Said(e, ElaborationCodes.Truncated).Select(d => d.Location.Line + ": " + d.Message)));
            Diagnostic cut = Said(e, ElaborationCodes.Truncated).Single();
            Assert.AreEqual("n is 2 bits, and x is 4: its top 2 bits are dropped.", cut.Message, "and nothing of a named constant that fits");
            Assert.AreEqual(3, cut.Location.Line);
        }

        [Test]
        public void ATruncationInAProcess_IsSaidToo()
        {
            Elaboration e = Elaborate(@"module top (input logic clk, input logic [7:0] d, output logic [3:0] q);
    always_ff @(posedge clk) q <= {d[7], d[2:0], d[0]};
endmodule");

            StringAssert.StartsWith("q is 4 bits, and {d[7], d[2:0], d[0]} is 5: its top 1 bit is dropped.", Said(e, ElaborationCodes.Truncated).Single().Message);
        }

        /// <summary>A register set in one block and reset in another, a student's usual way to it, and what is no such thing.</summary>
        [Test]
        public void AVariableTwoAlwaysBlocksWrite_IsSaid_AtTheSecond_NamingTheFirst()
        {
            Elaboration e = Elaborate(@"module top (input logic clk, rst, d, output logic q);
    always_ff @(posedge clk) q <= d;
    always_ff @(posedge rst) q <= 1'b0;
endmodule");
            Diagnostic said = Said(e, ElaborationCodes.SharedVariable).Single();
            Assert.AreEqual(3, said.Location.Line);
            StringAssert.StartsWith("q is written here and by the always_ff on line 2 too.", said.Message);
            Assert.IsNotNull(e.Design, "a warning: it still runs");

            Assert.AreEqual(1, Said(Elaborate(@"module top (input logic clk, input logic [1:0] a, b, input logic [7:0] d, output logic [7:0] q);
    logic [7:0] m [0:3];
    always_ff @(posedge clk) m[a] <= d;
    always @(posedge clk) m[b] <= ~d;
    assign q = m[a];
endmodule"), ElaborationCodes.SharedVariable).Length, "a memory, once and not a word at a time");

            Assert.AreEqual(1, Said(Elaborate(@"module top (input logic clk, input logic [2:0] i, input logic d, output logic [7:0] q);
    always_ff @(posedge clk) q[i] <= d;
    always_ff @(negedge clk) q[7] <= d;
endmodule"), ElaborationCodes.SharedVariable).Length, "a bit picked as it runs may be the other's");
        }

        [Test]
        public void BitsApart_AFirstValue_AndTwoPlainAlways_AreNotSaidShared()
        {
            foreach (string body in new[]
            {
                "always_ff @(posedge clk) q[3:0] <= d[3:0];\n always_ff @(posedge clk) q[7:4] <= d[7:4];",
                "for (genvar i = 0; i < 8; i++) begin : g always_ff @(posedge clk) q[i] <= d[i]; end",
                "initial q = 0;\n always_ff @(posedge clk) q <= d;",
                "always @(posedge clk) q <= d;\n always @(negedge clk) q <= ~d;",
                "always_ff @(posedge clk) begin q <= d; if (d[0]) q <= 0; end",
            })
                Assert.IsEmpty(Said(Elaborate("module top (input logic clk, input logic [7:0] d, output logic [7:0] q);\n " + body + "\nendmodule"),
                    ElaborationCodes.SharedVariable), body);
        }

        [Test]
        public void AListThatLeavesOutWhatIsRead_IsSaid_ButNotAFullOne_NorATestbenchs()
        {
            Diagnostic said = Said(Elaborate(@"module top (input logic a, b, c, output logic y);
    always @(a) y = a & b | c;
endmodule"), ElaborationCodes.MissingFromList).Single();
            StringAssert.StartsWith("This always reads b and c, which are not in its list", said.Message);

            foreach (string body in new[]
            {
                "always @(a or b or c) y = a & b | c;", "always @(a, b, c) y = a & b | c;", "always @* y = a & b | c;",
                "always @(a) $display(\"%b %b\", a, b);", "always @(a) begin #1 y = b; end", "always @(posedge a) y = b;",
                "always @(a) y = ~y;",
            })
                Assert.IsEmpty(Said(Elaborate("module top (input logic a, b, c, output logic y);\n " + body + "\nendmodule"), ElaborationCodes.MissingFromList), body);
        }

        [Test]
        public void AResetWithNoEdge_InAClockedList_IsSaid()
        {
            Diagnostic said = Said(Elaborate(@"module top (input logic clk, rst, d, output logic q);
    always_ff @(posedge clk or rst) if (rst) q <= 0; else q <= d;
endmodule"), ElaborationCodes.NoEdge).Single();
            Assert.AreEqual(2, said.Location.Line);
            StringAssert.StartsWith("rst has no edge here", said.Message);

            Assert.IsEmpty(Said(Elaborate(@"module top (input logic clk, rst, d, output logic q);
    always_ff @(posedge clk or posedge rst) if (rst) q <= 0; else q <= d;
endmodule"), ElaborationCodes.NoEdge));
        }

        /// <summary>
        /// The oracle's corpus -- gates, behaviour, the processor and its testbenches -- raises none of these: every one of
        /// its signals is driven, read, driven once and sized to fit, as the course's style has them.
        /// </summary>
        [Test]
        public void TheCorpus_RaisesNone()
        {
            string root = Ci.RepoRoot.Combine("Tools/ci/Oracle/corpus");
            var corpus = new MemorySourceFiles();
            foreach (string path in Directory.GetFiles(root, "*.sv*", SearchOption.AllDirectories))
                corpus.Add(Path.GetRelativePath(root, path).Replace('\\', '/'), File.ReadAllText(path));

            // Each file read alone, but an imported project's folder, whose files are read together as an import reads them:
            // alu_tb.sv alone names an alu that is in alu.sv, and stopped at SV0302.
            string imports = Path.Combine(root, "import");
            var units = new List<(string Name, SyntaxTree Tree)>();
            foreach (string path in Directory.GetFiles(root, "*.sv", SearchOption.AllDirectories))
                if (!path.StartsWith(imports + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    units.Add((Relative(root, path), SyntaxReader.Read(Relative(root, path), corpus)));
            foreach (string folder in Directory.GetDirectories(imports))
            {
                IEnumerable<string> files = Directory.GetFiles(folder, "*.sv").Select(p => Relative(root, p)).OrderBy(p => p, StringComparer.Ordinal);
                units.Add((Relative(root, folder), SyntaxReader.ReadAll(files, corpus)));
            }

            // Every top each has, each its own design: mcpu.sv's two testbenches and a library of cells, named none, stopped at
            // SV0301, and nothing was linted (the Part 16d sweep).
            int linted = 0;
            foreach ((string name, SyntaxTree tree) in units)
            {
                Assert.IsFalse(tree.HasErrors, name + " reads: " + string.Join("\n", tree.Diagnostics));
                foreach ((string top, Elaboration e) in CorpusTops.Elaborated(tree))
                {
                    Assert.IsNotNull(e.Design, name + " was linted, not only read: " + string.Join("\n", e.Diagnostics));
                    string[] said = e.Diagnostics.Where(d => DesignCodes.Contains(d.Code)).Select(d => d.Location.Line + ": " + d.Message).ToArray();
                    Assert.IsEmpty(said, name + ", from " + top);
                    linted++;
                }
            }

            Assert.Greater(linted, units.Count, "every file and folder linted, and the files with more than one top each of them");
        }

        private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');
    }
}
