using BitSorter.View;
using BitSorter.ViewModel;
using NUnit.Framework;
using UnityEngine;

namespace BitSorter.EditMode.Tests
{
    /// <summary>
    /// The parts of the 5.0 workbench that need Unity: its colours, and the claim the view-model's
    /// arithmetic rests on.
    /// </summary>
    /// <remarks>
    /// The view-model itself -- the run read at a moment, the routes, pan and zoom, pointing at a
    /// wire, the chunking -- is tested under <c>dotnet test</c> (<c>Tools/ci/ViewModel.Tests</c>),
    /// where twenty-three of these tests went when it left Unity in Part 9, and where the docked
    /// layout that replaced the stage fitted to a window is (<c>ShellLayoutTests</c>, Part 11b).
    /// </remarks>
    public class WorkbenchTests
    {
        // -----------------------------------------------------------------
        // Colours
        // -----------------------------------------------------------------

        // Every look's canvas colours answer the brief in LookBriefTests, which holds them all.

        [Test]
        public void AFaintColour_TakesLessAlphaInLinearSpace_ThanABrowserWould()
        {
            SchematicPalette p = SchematicPalette.Dark;

            Assert.AreEqual(0f, p.Over(p.One, 0f).a, 1e-4f);
            Assert.AreEqual(1f, p.Over(p.One, 1f).a, 1e-4f);
            Assert.Less(p.Over(p.One, 0.35f).a, 0.35f,
                "a light colour over a dark ground blends brighter in linear space, so it needs less alpha to look the same");
            Assert.Greater(p.Over(p.One, 0.35f).a, 0f);
        }

        // -----------------------------------------------------------------
        // The view-model's arithmetic is Unity's
        // -----------------------------------------------------------------

        private static float Next(System.Random random) =>
            random.Next(10) == 0 ? random.Next(-3, 4) : (float)(random.NextDouble() * 2000 - 1000);

        private static bool Same(Vector2 u, Vec2 v) => Bits(u.x, v.x) && Bits(u.y, v.y);

        private static bool Bits(float a, float b) =>
            System.BitConverter.SingleToInt32Bits(a) == System.BitConverter.SingleToInt32Bits(b);
    }
}
