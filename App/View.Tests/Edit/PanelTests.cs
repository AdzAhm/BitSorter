using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace BitSorter.EditMode.Tests
{
    /// <summary>
    /// What <see cref="Panel"/> writes to the page: a change ends at U+001E, so words that hold one of their own -- a file opened, a
    /// design's $display -- must not end it early, or the rest of them would be read as changes to the page.
    /// </summary>
    public class PanelTests
    {
        private sealed class Heard : Host
        {
            internal readonly StringBuilder All = new StringBuilder();
            public override void Shell(string changes) => All.Append(changes);
        }

        [Test]
        public void WordsWithTheEndOfAChangeInThem_AreStillOneChange()
        {
            const string words = "before\u001eT1\u001fafter";
            Host was = Engine.Host;
            Panel.Flush();
            var heard = new Heard();
            var panel = new Panel();
            try
            {
                Engine.Host = heard;
                panel.Open();
                panel.visualTree.Add(new Label(words));
                var field = new TextField();
                panel.visualTree.Add(field);
                field.SetValueWithoutNotify(words);
                Panel.Flush();
                string[] changes = heard.All.ToString().Split('\u001e');
                foreach (char kind in new[] { 'T', 'V' })
                    Assert.AreEqual(1, changes.Count(c => c.Length > 0 && c[0] == kind && c.EndsWith("before\ufffdT1\u001fafter")), $"the words of a {kind}, whole");
                Assert.IsEmpty(changes.Where(c => c.StartsWith("T1\u001f")), "and none of them a change of their own");
            }
            finally
            {
                panel.Close();
                Panel.Flush();
                Engine.Host = was;
            }
        }
    }
}
