using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    public class SpecNodeRenderTests
    {
        [Fact]
        public void ALookTouchedOnANodeWithNoViewIsNotQueued()
        {
            var spec = new WindowSpec("w");
            SpecNode n = spec.Root.Add(SpecKinds.Row);
            n.Stretch = false;
            Assert.Equal(0, spec.TouchedLooks.Count);
        }

        [Fact]
        public void ALookTouchedOnADrawnNodeIsQueuedOnce()
        {
            var spec = new WindowSpec("w");
            SpecNode n = spec.Root.Add(SpecKinds.Row);
            n.View = new object();
            n.Stretch = false;
            n.Grow = true;
            Assert.Equal(1, spec.TouchedLooks.Count);
            Assert.Same(n, spec.TouchedLooks[0]);
        }

        [Fact]
        public void ClearingTheQueueLetsTheNodeInAgain()
        {
            var spec = new WindowSpec("w");
            SpecNode n = spec.Root.Add(SpecKinds.Row);
            n.View = new object();
            n.Stretch = false;
            spec.ClearTouchedLooks();
            Assert.Equal(0, spec.TouchedLooks.Count);
            n.Stretch = true;
            Assert.Equal(1, spec.TouchedLooks.Count);
        }

        [Fact]
        public void ACharBufferCountsItsFills()
        {
            var chars = new CharBuffer();
            Assert.Equal(0, chars.Fills);
            chars.Clear().Append("12");
            chars.Clear().Append("13");
            Assert.Equal(2, chars.Fills);
        }

        [Fact]
        public void ADrawnWindowsRecorderNamesAButtonOnItsCommitPath()
        {
            var spec = new WindowSpec("w", new CommitPath("w", () => 0), false);
            Assert.False(spec.Headless);
            SpecNode button = SpecRecorders.Button(spec.Root, "#key", () => { }, StyleParts.Button, out ButtonModel model);
            Assert.Same(model, button.Model);
            Assert.EndsWith("#key", button.Name);
        }

        [Fact]
        public void AReadOutNeverFilledReadsWhatItsObjectShows()
        {
            var spec = new WindowSpec("w");
            var chars = new CharBuffer();
            SpecNode n = SpecRecorders.Chars(spec.Root, "000", chars);
            string shown = "set by the view";
            n.ReadsChars(chars, () => shown);
            Assert.Same(chars, n.Chars);
            Assert.Equal("set by the view", n.Value());
            chars.Clear().Append("12");
            chars.MarkReady();
            Assert.Equal("12", n.Value());
        }

        [Fact]
        public void ARecorderWorksInADrawnWindowsPart()
        {
            var spec = new WindowSpec("w");
            Assert.False(spec.Headless);
            SpecNode label = SpecRecorders.Label(spec.Root, "text");
            Assert.Same(spec.Root, label.Parent);
            Assert.Equal("text", label.Text);
        }
    }
}
