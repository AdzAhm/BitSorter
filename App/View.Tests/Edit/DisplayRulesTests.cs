using System.IO;
using System.Text.RegularExpressions;
using BitSorter.View;
using NUnit.Framework;
using UnityEngine;

namespace BitSorter.EditMode.Tests
{
    /// <summary>
    /// <see cref="DisplayRules"/>: where the fullscreen switch is offered, and the window it comes
    /// back to.
    /// </summary>
    public class DisplayRulesTests
    {
        [Test]
        public void OnAnOrdinaryDisplay_TheWindowIsTheOneTheGameOpensAt()
        {
            Assert.AreEqual(DisplayRules.PreferredWindow, DisplayRules.WindowedSize(1920, 1080));
        }

        [Test]
        public void OnALargeDisplay_TheWindowIsNoLarger()
        {
            // Leaving fullscreen by the mode alone kept the display's resolution: a window the size
            // of the whole screen. Bigger displays get the same window, not a bigger one.
            Assert.AreEqual(DisplayRules.PreferredWindow, DisplayRules.WindowedSize(3840, 2160));
        }

        [TestCase(1366, 768)]
        [TestCase(1280, 720)]
        [TestCase(1024, 768)]
        public void OnASmallDisplay_TheWindowFitsAndKeepsItsShape(int width, int height)
        {
            Vector2Int window = DisplayRules.WindowedSize(width, height);

            Assert.LessOrEqual(window.x, width * DisplayRules.MostOfTheScreen + 1f, "wider than the display allows");
            Assert.LessOrEqual(window.y, height * DisplayRules.MostOfTheScreen + 1f, "taller than the display allows");

            float shape = (float)DisplayRules.PreferredWindow.x / DisplayRules.PreferredWindow.y;
            Assert.AreEqual(shape, (float)window.x / window.y, 0.01f, "the window changed shape");
        }

        [Test]
        public void ADisplayOfNoSize_GivesTheOrdinaryWindow()
        {
            Assert.AreEqual(DisplayRules.PreferredWindow, DisplayRules.WindowedSize(0, 0));
        }

        /// <summary>
        /// A browser's DISPLAY holds the FPS counter and nothing else: fullscreen and the frame rate
        /// are the browser's, and a switch for either would visibly do nothing.
        /// </summary>
        [Test]
        public void ABrowsersDisplay_IsTheCounterAlone_AndSaysNothingOfTheDesktopsSwitches()
        {
            CollectionAssert.AreEqual(new[] { SettingsPanel.CounterButton }, SettingsPanel.DisplaySwitches(false));
            CollectionAssert.AreEqual(
                new[] { SettingsPanel.FullscreenButton, SettingsPanel.VSyncButton, SettingsPanel.CounterButton },
                SettingsPanel.DisplaySwitches(true), "the desktop's switches changed");

            string browser = SettingsPanel.DisplayTextFor(false).ToLowerInvariant();

            foreach (string desktopOnly in new[] { "alt+enter", "fullscreen", "vsync", "cap" })
                StringAssert.DoesNotContain(desktopOnly, browser, $"the browser's line mentions {desktopOnly}");

            Assert.AreEqual(SettingsPanel.DisplayText, SettingsPanel.DisplayTextFor(true));
            CollectionAssert.Contains(SettingsPanel.Headings, SettingsPanel.DisplayHeading,
                "DISPLAY is missing, and with it the browser's counter");
        }
    }
}
