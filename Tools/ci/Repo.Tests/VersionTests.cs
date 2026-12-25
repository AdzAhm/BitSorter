using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace BitSorter.Ci.Tests
{
    /// <summary>
    /// The version is stated once, as <c>BitSorterVersion</c> in <c>App/Carried.props</c>, and everything that shows it reads
    /// it: the start page's version line and the credits (<c>Application.version</c>). The two documents that write it out are held to it here, since nothing recompiles when
    /// a README goes stale.
    /// </summary>
    public class VersionTests
    {
        private static string CarriedVersion()
        {
            string carried = File.ReadAllText(RepoRoot.Combine("App/Carried.props"));
            Match match = Regex.Match(carried, @"<BitSorterVersion>\s*([^<\s]+)\s*</BitSorterVersion>");

            Assert.IsTrue(match.Success, "Carried.props has no BitSorterVersion");
            return match.Groups[1].Value;
        }

        [Test]
        public void TheVersion_IsAThreePartVersion()
        {
            StringAssert.IsMatch(@"^\d+\.\d+\.\d+$", CarriedVersion());
        }

        [Test]
        public void TheReadme_SaysTheVersionTheBuildCarries()
        {
            StringAssert.Contains("Version " + CarriedVersion() + ".", File.ReadAllText(RepoRoot.Combine("README.md")),
                "the README's version line is not Carried.props' BitSorterVersion");
        }

        [Test]
        public void TheDistributionNotes_NameTheVersionTheBuildCarries()
        {
            StringAssert.Contains("The current version is **" + CarriedVersion() + "**",
                File.ReadAllText(RepoRoot.Combine("Docs/distribution.md")),
                "Docs/distribution.md does not name Carried.props' BitSorterVersion as the current version");
        }

        /// <summary>
        /// Paired with the tests above, which show the documents do say the version: the places that show it to a person
        /// read the build's, and write no version of their own.
        /// </summary>
        [TestCase("Source/View/Ui/Credits.cs")]
        [TestCase("Source/View/Workbench/WorkbenchPanel.Home.cs")]
        public void WhatShowsTheVersion_ReadsTheBuilds(string file)
        {
            string code = Regex.Replace(File.ReadAllText(RepoRoot.Combine(file)), "//[^\n]*", "");

            StringAssert.Contains("Application.version", code);
            Assert.IsFalse(Regex.IsMatch(code, "\"v?\\d+\\.\\d+\\.\\d+\""), file + " writes a version out");
        }
    }
}
