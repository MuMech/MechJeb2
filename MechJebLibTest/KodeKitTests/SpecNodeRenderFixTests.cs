using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    public class SpecNodeRenderFixTests
    {
        [Fact]
        public void ACharBufferIsReadyOnceItsFillIsCommitted()
        {
            var chars = new CharBuffer();
            Assert.False(chars.Ready);
            Assert.False(chars.EverReady);
            chars.Clear().Append("12");
            Assert.False(chars.Ready);
            chars.MarkReady();
            Assert.True(chars.Ready);
            Assert.True(chars.EverReady);
        }

        [Fact]
        public void AFillLeftHalfwayIsNotReady()
        {
            var chars = new CharBuffer();
            chars.Clear().Append("12");
            chars.MarkReady();
            // a fill that threw before its commit
            chars.Clear().Append("1");
            Assert.False(chars.Ready);
            Assert.True(chars.EverReady);
            chars.Clear().Append("13");
            chars.MarkReady();
            Assert.True(chars.Ready);
        }

        [Fact]
        public void AReadOutReadsItsObjectUntilAFillIsCommitted()
        {
            var spec = new WindowSpec("w");
            var chars = new CharBuffer();
            SpecNode n = SpecRecorders.Chars(spec.Root, "000", chars);
            n.ReadsChars(chars, () => "set by the view");
            chars.Clear();
            Assert.Equal("set by the view", n.Value());
            chars.Append("12");
            chars.MarkReady();
            Assert.Equal("12", n.Value());
        }

        [Fact]
        public void ANodeReadsAsAnother()
        {
            var spec = new WindowSpec("w");
            var chars = new CharBuffer();
            SpecNode inner = SpecRecorders.Chars(spec.Root, "000", chars);
            inner.ReadsChars(chars, () => "set by the view");
            SpecNode outer = spec.Root.Add(SpecKinds.Readout);
            outer.ReadsAs(inner);
            Assert.Same(chars, outer.Chars);
            Assert.Equal("set by the view", outer.Value());
        }

        [Fact]
        public void AButtonsModelIsCalledWhatItsObjectShows()
        {
            var spec = new WindowSpec("w", new CommitPath("w", () => 0), false);
            SpecNode button = SpecRecorders.Button(spec.Root, "Pause", () => { }, StyleParts.Button, out ButtonModel model);
            Assert.Equal("Pause", model.Label);
            button.ReadsShownText(() => "Resume");
            Assert.Equal("Resume", model.Label);
        }

        [Fact]
        public void AMeasureIsNoLook()
        {
            var spec = new WindowSpec("w");
            SpecNode n = spec.Root.Add(SpecKinds.Label);
            n.View = new object();
            int version = n.LooksVersion;
            n.Measure(true, 0);
            Assert.True(n.Grows);
            Assert.False(n.Grow);
            n.Measure(false, 40);
            Assert.False(n.Grows);
            Assert.Equal(40f, n.PlacedWidth);
            Assert.Equal(0f, n.Width);
            Assert.Equal(version, n.LooksVersion);
            Assert.Equal(0, spec.TouchedLooks.Count);
        }

        [Fact]
        public void WithNoMeasureAPartIsPlacedAsItsLooksSay()
        {
            SpecNode n = new WindowSpec("w").Root.Add(SpecKinds.Label);
            n.Grow = true;
            n.Width = 30;
            Assert.True(n.Grows);
            Assert.Equal(30f, n.PlacedWidth);
            // measured as flexible with no width of its own: the width its view gave stays
            n.Measure(true, 0);
            Assert.Equal(30f, n.PlacedWidth);
        }
    }
}
