using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace BitSorter.Ci.Tests
{
    /// <summary>
    /// How a browser tab hears of a save another writes (browser-1; <c>App/page/files.js</c>). Read as
    /// text here, since nothing but a browser runs the page's own code.
    /// </summary>
    /// <remarks>
    /// Every BitSorter build on one origin -- the site's and a candidate beside it on Pages -- tells every other through the one
    /// localStorage key, so a save is told with its path: only a save of its own build's file -- the same path -- is another
    /// window's save to hold its own for.
    /// </remarks>
    public class BrowserSaveTests
    {
        private static string Page() => File.ReadAllText(RepoRoot.Combine("App/page/files.js"));

        /// <summary>A save told to the other tabs with its path beside its stamp.</summary>
        private static readonly Regex ToldWithItsPath =
            new Regex(@"setItem\(\s*KEY\s*,\s*JSON\.stringify\(\s*\{\s*path\s*,\s*stamp\s*\}", RegexOptions.Compiled);

        /// <summary>A tab held only for a save of the path it read.</summary>
        private static readonly Regex HeldForItsOwnPathOnly = new Regex(@"\.path\s*===\s*save\.path\b", RegexOptions.Compiled);

        /// <summary>
        /// A save written by a tab of another build on the same origin holds no tab of this one: the stamp was told under one
        /// key for the origin, and a tab that heard any it did not know was told another BitSorter window had saved, its own
        /// saves refused until the page was loaded again (the browser-1 fix's review). The path goes with the stamp, and only
        /// a save of the tab's own path holds it.
        /// </summary>
        [Test]
        public void AnotherBuildsSave_HoldsNoTabOfThisOne()
        {
            string page = Page();

            StringAssert.Contains("export function tellSave(stamp, path)", page, "sanity: the page's save");
            Assert.IsTrue(ToldWithItsPath.IsMatch(page), "a save is told to the other tabs without its path, so no tab can tell its own build's");
            Assert.IsTrue(HeldForItsOwnPathOnly.IsMatch(page), "a tab is held for a save of another build's file");

            string glue = File.ReadAllText(RepoRoot.Combine("Source/View/Level/BrowserSave.cs"));
            StringAssert.Contains("BitSorterSaveRead(string stamp, string path)", glue, "the game gives the page the save's path as it reads");
            StringAssert.Contains("BitSorterSaveWritten(string stamp, string path)", glue, "and as it writes");
        }

        /// <summary>The searches find the shapes they look for, and not the ones before the fix.</summary>
        [Test]
        public void TheSearches_FindAPathToldAndHeld_WhereThereIsOne()
        {
            Assert.IsTrue(ToldWithItsPath.IsMatch("localStorage.setItem(KEY, JSON.stringify({ path, stamp }));"));
            Assert.IsFalse(ToldWithItsPath.IsMatch("localStorage.setItem(KEY, stamp);"));
            Assert.IsTrue(HeldForItsOwnPathOnly.IsMatch("if (told.path === save.path && told.stamp !== save.own)"));
            Assert.IsFalse(HeldForItsOwnPathOnly.IsMatch("if (e.key !== KEY || e.newValue === save.own)"));
        }
    }
}
