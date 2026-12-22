using KodeKit.Headless;
using Xunit;

namespace MechJebLibTest.KodeKitTests
{
    public class SpecNodeLooksTests
    {
        private static SpecNode Row() => new WindowSpec("w").Root.Add(SpecKinds.Row);

        [Fact]
        public void ALookFieldSetToANewValueBumpsTheVersion()
        {
            SpecNode n = Row();
            int v = n.LooksVersion;
            n.Stretch = false;
            Assert.Equal(v + 1, n.LooksVersion);
        }

        [Fact]
        public void TheSameValueDoesNot()
        {
            SpecNode n = Row();
            n.Grow = true;
            int v = n.LooksVersion;
            n.Grow = true;
            Assert.Equal(v, n.LooksVersion);
        }

        [Fact]
        public void DefaultsAreTheKindsOwn()
        {
            SpecNode n = Row();
            Assert.True(n.Stretch);
            Assert.Equal(-1f, n.Spacing);
            Assert.Null(n.VAlign);
            Assert.Equal(0f, n.MinWidth);
        }

        [Fact]
        public void EveryLookFieldBumpsIt()
        {
            SpecNode n = Row();
            int v = n.LooksVersion;
            n.Grow = true;
            n.Align = TableAlignment.Right;
            n.Wraps = true;
            n.Width = 80;
            n.Spacing = 2;
            n.VAlign = VerticalAlign.Top;
            n.MinWidth = 40;
            Assert.Equal(v + 7, n.LooksVersion);
        }
    }
}
