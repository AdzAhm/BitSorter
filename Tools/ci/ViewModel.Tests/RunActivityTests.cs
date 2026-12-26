using System.Linq;
using NUnit.Framework;

namespace BitSorter.ViewModel.Tests
{
    /// <summary>The time slider's bars (2026-12-26): how busy each stretch of a run is, counted from the run's own changes.</summary>
    public class RunActivityTests
    {
        private static WorkbenchModel Counter()
        {
            RunSession run = RunSession.Open(WorkbenchSamples.Counter(), () => 0);
            run.Finish();
            return run.Model;
        }

        [Test]
        public void AStretch_IsMarked_ExactlyWhereSomethingChangesInIt()
        {
            WorkbenchModel model = Counter();
            var into = new float[50];
            RunActivity.Fill(model, into);

            var changed = new bool[into.Length];
            for (int signal = 0; signal < model.SignalCount; signal++)
                for (int i = 1; model.TrackOf(signal) != null && i < model.TrackOf(signal).Count; i++)
                    if (model.TrackOf(signal)[i].Time <= model.End)
                        changed[System.Math.Min(into.Length - 1, (int)(model.TrackOf(signal)[i].Time / (double)model.End * into.Length))] = true;

            Assert.IsTrue(changed.Contains(true) && changed.Contains(false), "sanity: the counter has busy stretches and quiet ones");
            for (int i = 0; i < into.Length; i++)
                Assert.AreEqual(changed[i], into[i] > 0f, $"stretch {i}");
        }

        [Test]
        public void TheBusiestStretch_IsOne_AndTheLeastBusyIsStillSeen()
        {
            var into = new float[50];
            RunActivity.Fill(Counter(), into);
            Assert.AreEqual(1f, into.Max(), 1e-6f);
            Assert.GreaterOrEqual(into.Where(x => x > 0f).Min(), RunActivity.Least);
        }

        [Test]
        public void NoRun_AndNoStretches_AreNothing()
        {
            var into = new[] { 1f, 1f };
            RunActivity.Fill(null, into);
            Assert.AreEqual(new[] { 0f, 0f }, into, "what was there is cleared");
            RunActivity.Fill(Counter(), new float[0]);
        }
    }
}
