using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using BitSorter.View;
using NUnit.Framework;
using UnityEngine;

namespace BitSorter.EditMode.Tests
{
    /// <summary>
    /// The page BitSorter opens in, App/page: what is on it before the view exists, and so what the view cannot see to. Its loading
    /// screen is drawn in the palette's colours, honours reduced motion, goes once BitSorter runs and says why where it cannot.
    /// </summary>
    public class PageTests
    {
        private static string Folder => Path.Combine(Running.Repository, "App", "page");

        private static string Read(string file) => File.ReadAllText(Path.Combine(Folder, file));

        /// <summary>The page without its comments, so a rule named in one is not taken for the rule.</summary>
        private static string Code(string page) =>
            Regex.Replace(page, @"/\*.*?\*/|<!--.*?-->|^\s*//[^\n]*", "", RegexOptions.Singleline | RegexOptions.Multiline);

        /// <summary>A function of the page's own, from its name to the brace that closes it at the line's start.</summary>
        private static string Function(string page, string name)
        {
            int start = page.IndexOf($"function {name}()", StringComparison.Ordinal);
            Assert.GreaterOrEqual(start, 0, $"sanity: the page has no {name}");
            return page.Substring(start, page.IndexOf("\n}", start, StringComparison.Ordinal) - start);
        }

        /// <summary>What a circuit's names and a failure's words are put on the page as.</summary>
        [Test]
        public void ThePage_WritesTextAsText_NeverAsMarkup()
        {
            foreach (string file in new[] { "index.html", "main.js", "shell.js", "draw.js", "files.js" })
                foreach (string markup in new[] { "innerHTML", "insertAdjacentHTML", "document.write" })
                    StringAssert.DoesNotContain(markup, Read(file), $"{file} builds markup from a string");
        }

        [Test]
        public void ThePage_CarriesNoUnityBranding()
        {
            string page = Read("index.html") + Read("style.css");
            StringAssert.Contains("id=\"bs-loading\"", page, "sanity: the page has no loading screen of its own");
            StringAssert.DoesNotContain("unity", page.ToLowerInvariant(), "the page still names Unity");
            byte[] icon = File.ReadAllBytes(Path.Combine(Folder, "favicon.ico"));
            Assert.AreEqual((0, 1), (BitConverter.ToUInt16(icon, 0), BitConverter.ToUInt16(icon, 2)), "sanity: an icon");
        }

        /// <summary>The view only leaves room for the logo, by name: the page has the drawing, and icon.svg is the same one.</summary>
        [Test]
        public void TheLogoTheViewAsksFor_IsOnThePage()
        {
            string page = Read("index.html"), shell = Read("shell.js"), picture = Read("icon.svg");
            foreach (string name in new[] { BrandView.MarkName, BrandView.LettersName })
                StringAssert.Contains($"'{name}': ['#", shell, $"nothing on the page draws what the view calls {name}");
            Match mark = Regex.Match(page, "<symbol id=\"bs-b\" viewBox=\"0 0 128 128\">(.+?)</symbol>");
            Assert.IsTrue(mark.Success, "the page has no logo");
            StringAssert.Contains(mark.Groups[1].Value, picture, "icon.svg is another drawing than the page's");
            Match letters = Regex.Match(page, "<symbol id=\"bs-wm\" viewBox=\"[-0-9]+ [-0-9]+ (\\d+) (\\d+)\"><path d=\"M");
            Assert.IsTrue(letters.Success, "the page has no name");
            Assert.AreEqual(float.Parse(letters.Groups[1].Value) / float.Parse(letters.Groups[2].Value), BrandView.LettersWidth(1f), 1e-3f,
                "the name is squeezed into another shape than its own");
        }

        /// <summary>What a chat or a search shows for a link to it.</summary>
        [Test]
        public void ALinkToThePage_SaysWhatItIs_AndShowsIt()
        {
            string page = Read("index.html");
            foreach (string tag in new[] { "name=\"description\"", "property=\"og:title\"", "property=\"og:description\"", "property=\"og:image\"",
                         "name=\"twitter:card\"" })
                StringAssert.Contains(tag, page, $"the page has no {tag}");
            StringAssert.Contains("SystemVerilog simulator", page, "and says what BitSorter is");
            StringAssert.DoesNotContain("puzzle", page.ToLowerInvariant(), "never the 4.x game's words for it");
            StringAssert.Contains("https://adzahm.github.io/BitSorter/preview.png", page, "the picture at the address the page is published at");

            byte[] picture = File.ReadAllBytes(Path.Combine(Folder, "preview.png"));
            int At(int offset) => picture[offset] << 24 | picture[offset + 1] << 16 | picture[offset + 2] << 8 | picture[offset + 3];
            Assert.AreEqual((1200, 630), (At(16), At(20)), "the size link previews draw at");
        }

        [Test]
        public void TheLoadingScreen_HonoursReducedMotion()
        {
            string page = Code(Read("index.html"));
            StringAssert.IsMatch(@"@media\s*\(\s*prefers-reduced-motion\s*:\s*reduce\s*\)\s*\{[^\n]*#bs-loading \*\s*\{\s*animation\s*:\s*none", page,
                "the loading screen's CSS animations run whatever the reader asked for");
            StringAssert.IsMatch(@"still = matchMedia\('\(prefers-reduced-motion: reduce\)'\)\.matches", page,
                "the loading screen's script never asks whether the reader wants reduced motion");
            StringAssert.IsMatch(@"if \(still\) \{ a\.pause\(\);", page, "the loading screen's Web Animations run whatever the reader asked for");
        }

        /// <summary>
        /// Every colour the page declares is the palette's, and there is none it is not asked for: the page is drawn before BitSorter
        /// exists and cannot ask, so this is the one copy of a fact that is written down on purpose.
        /// </summary>
        [Test]
        public void TheLoadingScreensColours_AreThePalettes()
        {
            SchematicPalette palette = SchematicPalette.Dark;
            var expected = new Dictionary<string, Color>
            {
                ["--ground"] = palette.Ground, ["--grid"] = palette.Grid, ["--chip"] = palette.Chip,
                ["--edge"] = palette.CardEdge, ["--outline"] = palette.Outline, ["--text"] = palette.Text,
                ["--dim"] = palette.TextDim, ["--muted"] = palette.Muted, ["--accent"] = palette.Accent,
                ["--v0"] = palette.Zero, ["--v1"] = palette.One, ["--vx"] = palette.Unknown, ["--vz"] = palette.HighZ,
                ["--bus"] = palette.Bus, ["--playhead"] = palette.Playhead, ["--cursor"] = palette.Cursor,
                ["--sel"] = palette.Selection,
            };

            Match root = Regex.Match(Read("index.html"), @":root\s*\{([^}]*)\}");
            Assert.IsTrue(root.Success, "sanity: the page declares no colours of its own");
            var declared = new Dictionary<string, string>();
            foreach (Match colour in Regex.Matches(root.Groups[1].Value, @"(--[\w-]+)\s*:\s*(#[0-9A-Fa-f]+)"))
                declared[colour.Groups[1].Value] = colour.Groups[2].Value.ToUpperInvariant();

            CollectionAssert.AreEquivalent(expected.Keys, declared.Keys, "the page declares a colour the palette is not asked for, or leaves one out");
            foreach (KeyValuePair<string, Color> colour in expected)
                Assert.AreEqual("#" + ColorUtility.ToHtmlStringRGB(colour.Value), declared[colour.Key], $"the page's {colour.Key} is not the palette's");
        }

        [Test]
        public void TheLoadingScreen_IsRemovedOnceBitSorterIsRunning()
        {
            string page = Code(Read("index.html"));
            StringAssert.IsMatch(@"done: \(\) => \{ window\.finishLoading\(\);", page, "the page's done leaves the loading screen up");
            StringAssert.Contains("loading.done()", Read("main.js"), "the page is never told BitSorter is running");

            string body = Function(page, "finishLoading");
            StringAssert.Contains("L.parentNode.removeChild(L)", body, "the loading screen is never taken out of the page");
            StringAssert.Contains("a.cancel()", body, "the loading screen's animations outlive it");
            StringAssert.Contains("timers.forEach(clearTimeout)", body, "the loading screen's timers outlive it");
        }

        [Test]
        public void AFailedLoad_StopsTheLoadingScreen_AndStillSaysWhy()
        {
            string page = Code(Read("index.html"));
            StringAssert.IsMatch(@"failed: \(why\) => \{ window\.stopLoading\(\);[^\n]*f\.hidden = false; f\.textContent = [^\n]*why", page,
                "a failed load leaves the loading screen moving, or says nothing");
            StringAssert.Contains("start().catch(fail)", Read("main.js"), "a failure while starting reaches nobody");
            StringAssert.Contains("timers.forEach(clearTimeout)", Function(page, "stopLoading"), "the loading screen goes on after it failed");
        }
    }
}
