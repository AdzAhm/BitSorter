using System.Linq;
using NUnit.Framework;

namespace BitSorter.ViewModel.Tests
{
    /// <summary>What a sample's card on the start page is drawn from.</summary>
    public class SamplePictureTests
    {
        [Test]
        public void EverySampleButTheProcessors_HasItsPicture_WithAValueForEveryWire()
        {
            foreach (var sample in WorkbenchSamples.All.Where(s => !s.Name.EndsWith("RISC-V")))
            {
                SamplePicture picture = SamplePicture.Of(sample.Build());
                Assert.That(picture.Layout.Parts, Is.Not.Empty, sample.Name);
                Assert.That(picture.Values, Has.Count.EqualTo(picture.Layout.Nets.Count), sample.Name);
                Assert.That(picture.Values.Any(v => v.ToString().Contains("1")), Is.True, sample.Name + ": a moment with something on");
                Assert.That(picture.Values.Any(v => v.ToString().Contains("x")), Is.False, sample.Name + ": out of reset by then");
            }
        }
    }
}
