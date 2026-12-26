using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace BitSorter.Board.Tests
{
    /// <summary>
    /// The automatic layout's wrap (Part 15h-6): a column far taller than the drawing is wide stands as several side by side,
    /// in its order, nothing on anything; a column short of it stands as it always did. The drawing tests hold every corpus
    /// and exercise drawing's shape; these hold the wrap itself, on columns of inputs alone.
    /// </summary>
    public class LayeredLayoutTests
    {
        [Test]
        public void AShortColumn_StandsAsOne_InItsOrder()
        {
            (Point[] at, _) = Inputs(12);
            Assert.AreEqual(1, at.Select(p => p.X).Distinct().Count(), "one column");
            for (int i = 1; i < at.Length; i++)
                Assert.Less(at[i].Y, at[i - 1].Y, "each under the one before it");
        }

        [Test]
        public void AColumnFarTallerThanTheDrawingIsWide_StandsAsSeveral_InItsOrder_NothingOnAnything()
        {
            (Point[] at, PartOutline[] outlines) = Inputs(200);
            double[] columns = at.Select(p => p.X).Distinct().OrderBy(x => x).ToArray();
            Assert.Greater(columns.Length, 1, "wrapped");

            // Read down each column and then on to the next: the parts as they were given.
            for (int i = 1; i < at.Length; i++)
            {
                if (at[i].X == at[i - 1].X)
                    Assert.Less(at[i].Y, at[i - 1].Y, $"input {i} under input {i - 1}");
                else
                    Assert.AreEqual(System.Array.IndexOf(columns, at[i - 1].X) + 1, System.Array.IndexOf(columns, at[i].X), $"input {i} heads the next column");
            }

            // About twice as wide as tall, never taller than wide, and no two inputs on one another.
            double wide = outlines.Max(o => o.Right) - outlines.Min(o => o.Left);
            double tall = outlines.Max(o => o.Top) - outlines.Min(o => o.Bottom);
            Assert.LessOrEqual(tall, wide, $"{wide} wide, {tall} tall");
            for (int a = 0; a < outlines.Length; a++)
                for (int b = a + 1; b < outlines.Length; b++)
                    Assert.IsFalse(outlines[a].Left < outlines[b].Right && outlines[b].Left < outlines[a].Right
                        && outlines[a].Bottom < outlines[b].Top && outlines[b].Bottom < outlines[a].Top, $"inputs {a} and {b} overlap");
        }

        /// <summary>
        /// Two registers with gates between them, and a clock to both: each stands past what feeds it, left to right. The second
        /// stood beside the first with its wire back round to it while every link into a register was left out (2026-12-26).
        /// </summary>
        [Test]
        public void ARegisterInNoLoop_StandsPastWhatFeedsIt_AndBeforeWhatItFeeds()
        {
            // 0 in, 1 clk, 2 register, 3 gate, 4 register, 5 gate, 6 out
            double[] x = Columns(7, new[] { (0, 2), (1, 2), (2, 3), (0, 3), (3, 4), (1, 4), (4, 5), (0, 5), (5, 6) }, new[] { 0, 1 }, 6, 2, 4);
            for (int i = 3; i < 7; i++)
                Assert.Greater(x[i], x[i - 1], $"part {i} past part {i - 1}");
        }

        /// <summary>A state machine's register feeds the logic that feeds it: it stands past that logic, and the outputs' logic past it.</summary>
        [Test]
        public void ARegisterInALoop_StandsPastItsLogic_AndWhatTheLoopFeedsPastIt()
        {
            // 0 in, 1 clk, 2 register, 3 and 4 its next state, 5 the output's gate, 6 out
            double[] x = Columns(7, new[] { (0, 3), (2, 3), (3, 4), (4, 2), (1, 2), (2, 5), (5, 6) }, new[] { 0, 1 }, 6, 2);
            Assert.Greater(x[3], x[0]);
            Assert.Greater(x[4], x[3]);
            Assert.Greater(x[2], x[4], "the register past its next state");
            Assert.Greater(x[5], x[2], "the output's gate past the register");
        }

        /// <summary>How far across each of <paramref name="count"/> parts stands: ports first and last, gates between, some of them taken for registers.</summary>
        private static double[] Columns(int count, (int From, int To)[] links, int[] first, int last, params int[] registers)
        {
            var parts = new List<Part>();
            for (int i = 0; i < count; i++)
                parts.Add(first.Contains(i) || i == last ? new PortPart { Id = i + 1, Name = "p" + i, Width = 1 } : (Part)new GatePart { Id = i + 1 });
            Placement[] placed = LayeredLayout.Arrange(Project.New("layout"), parts, links.Select(l => new LayoutLink(l.From, l.To, l.From, null, null)).ToList(),
                new HashSet<int>(first), new HashSet<int> { last }, new HashSet<int>(registers), out _);
            return placed.Select(p => p.Position.X).ToArray();
        }

        /// <summary><paramref name="count"/> one-bit inputs and nothing else, laid out: where each stands, and its outline there.</summary>
        private static (Point[] At, PartOutline[] Outlines) Inputs(int count)
        {
            Project project = Project.New("layout");
            var parts = new List<Part>();
            for (int i = 0; i < count; i++)
                parts.Add(new PortPart { Id = i + 1, Name = "in" + i, Width = 1 });
            var first = new HashSet<int>(Enumerable.Range(0, count));
            Placement[] placed = LayeredLayout.Arrange(project, parts, new List<LayoutLink>(), first, new HashSet<int>(), new HashSet<int>(), out _);
            return (placed.Select(p => p.Position).ToArray(), parts.Select((p, i) => PartGeometry.Placed(project, p, placed[i])).ToArray());
        }
    }
}
