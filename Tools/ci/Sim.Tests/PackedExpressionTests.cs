using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BitSorter.SystemVerilog;
using BitSorter.SystemVerilog.Syntax;
using NUnit.Framework;

namespace BitSorter.Sim.Tests
{
    /// <summary>
    /// The engine works most expressions out as a list of steps on pairs of words and the rest as a tree of
    /// <see cref="LogicVec"/>s (Source/Sim/Packed.cs): the two must give one answer, unknown bits and all.
    /// </summary>
    /// <remarks>
    /// A function's call keeps the expression it is in a tree, so <c>assign a = {e}</c> is worked out in steps and
    /// <c>assign b = same({e})</c>, of the same random <c>e</c>, as a tree, in one run on the same random inputs.
    /// </remarks>
    public class PackedExpressionTests
    {
        private static readonly int[] Widths = { 1, 1, 2, 3, 4, 7, 8, 16, 31, 32, 33, 63, 64 };

        private sealed class Maker
        {
            private readonly Random _r;
            public readonly List<(string Name, int Width, bool Signed)> Inputs = new List<(string, int, bool)>();

            public Maker(int seed)
            {
                _r = new Random(seed);
                for (int i = 0; i < 7; i++)
                    Inputs.Add(($"i{i}", Pick(Widths), _r.Next(5) < 2));
                Inputs.Add(("wide", 130, false));
            }

            private T Pick<T>(params T[] of) => of[_r.Next(of.Length)];

            public string Bits(int width)
            {
                int kind = _r.Next(10);
                var b = new StringBuilder();
                for (int i = 0; i < width; i++)
                    b.Append(kind == 0 ? '0' : kind == 1 ? '1' : kind < 5 && _r.Next(kind == 2 ? 2 : 12) == 0 ? Pick('x', 'z') : Pick('0', '1'));
                return $"{width}'b{b}";
            }

            private string Leaf()
            {
                if (_r.Next(6) == 0)
                    return _r.Next(3) == 0 ? "32'sd" + _r.Next(70) : Bits(Pick(Widths)).Replace("'b", Pick("'b", "'sb"));
                (string name, int width, _) = Inputs[_r.Next(Inputs.Count)];
                string at = Inputs[_r.Next(7)].Name;
                switch (_r.Next(name == "wide" ? 3 : 8))
                {
                    case 0: return width == 1 ? name : $"{name}[{_r.Next(width)}]";
                    case 1: return width == 1 ? name : $"{name}[{at}]";
                    case 2:
                    {
                        if (width == 1)
                            return name;
                        int low = _r.Next(width), high = Math.Min(width - 1, low + _r.Next(64));
                        return _r.Next(2) == 0 ? $"{name}[{high}:{low}]" : $"{name}[{at} {Pick("+:", "-:")} {1 + _r.Next(Math.Min(width, 64))}]";
                    }
                    case 3: return $"mem[{at}]";
                    default: return name;
                }
            }

            public string Expression(int depth)
            {
                if (depth == 0 || _r.Next(8) == 0)
                    return Leaf();
                string E() => Expression(depth - 1);
                switch (_r.Next(16))
                {
                    case 0: case 1: case 2: case 3: return $"({E()} {Pick("+", "-", "*", "/", "%", "&", "|", "^", "~^")} {E()})";
                    case 4: case 5: return $"({E()} {Pick("<<", ">>", "<<<", ">>>")} {(_r.Next(2) == 0 ? _r.Next(70).ToString() : E())})";
                    case 6: case 7: return $"({E()} {Pick("==", "!=", "===", "!==", "==?", "!=?", "<", "<=", ">", ">=")} {E()})";
                    case 8: return $"({E()} {Pick("&&", "||")} {E()})";
                    case 9: case 10: return $"({Pick("~", "-", "!", "&", "|", "^", "~&", "~|", "~^", "+")} {E()})";
                    case 11: case 12: return $"({E()} ? {E()} : {E()})";
                    case 13: return Pick($"{{{Inputs[_r.Next(7)].Name}, {Leaf()}}}", $"{{{1 + _r.Next(5)}{{{Inputs[_r.Next(7)].Name}}}}}");
                    case 14: return $"{Pick("$countones", "$onehot", "$onehot0", "$isunknown")}({E()})";
                    default: return $"{Pick("$signed", "$unsigned")}({E()})";
                }
            }
        }

        [Test]
        public void AnExpressionInSteps_IsWorkedOutAsItsTreeIs()
        {
            const int designs = 150, expressions = 16, moments = 24;
            int compared = 0, unknown = 0;
            for (int seed = 0; seed < designs; seed++)
            {
                var make = new Maker(seed);
                var text = new StringBuilder("module tb;\n");
                foreach ((string name, int width, bool signed) in make.Inputs)
                    text.Append($"logic {(signed ? "signed " : "")}[{width - 1}:0] {name};\n");
                text.Append("logic [32:0] mem [0:4];\n");
                text.Append("function automatic logic [63:0] same(input logic [63:0] a); same = a; endfunction\n");
                var written = new List<string>();
                for (int e = 0; e < expressions; e++)
                {
                    written.Add(make.Expression(3));
                    text.Append($"wire [63:0] a{e}, b{e};\nassign a{e} = {{{written[e]}}};\nassign b{e} = same({{{written[e]}}});\n");
                }

                text.Append("initial begin\n");
                for (int m = 0; m < moments; m++)
                {
                    foreach ((string name, int width, _) in make.Inputs)
                        text.Append($"{name} = {make.Bits(width)}; ");
                    text.Append($"mem[{m % 5}] = {make.Bits(33)}; #1;\n");
                }

                text.Append("end\nendmodule\n");
                SyntaxTree tree = SyntaxReader.ReadText(text.ToString(), "tb.sv");
                Elaboration elaborated = Elaborator.Elaborate(tree, "tb");
                Assert.IsNotNull(elaborated.Design, $"seed {seed}: {elaborated.Diagnostics.FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error)}");

                var sim = new Simulator(elaborated.Design);
                for (int m = 0; m < moments; m++)
                {
                    sim.RunTo(m);
                    for (int e = 0; e < expressions; e++)
                    {
                        LogicVec steps = sim.Value(elaborated.Design.Find($"tb.a{e}")), whole = sim.Value(elaborated.Design.Find($"tb.b{e}"));
                        if (!steps.Equals(whole))
                            Assert.Fail($"seed {seed} at {m}: {written[e]}\nin steps {steps}\nas a tree {whole}\nof " + string.Join(", ",
                                make.Inputs.Select(i => $"{i.Name} = {sim.Value(elaborated.Design.Find("tb." + i.Name))}")));
                        compared++;
                        if (!steps.IsKnown)
                            unknown++;
                    }
                }
            }

            Assert.Greater(unknown, compared / 20, "sanity: many of the answers have unknown bits");
            Assert.Greater(compared - unknown, compared / 5, "and many are known");
        }
    }
}
