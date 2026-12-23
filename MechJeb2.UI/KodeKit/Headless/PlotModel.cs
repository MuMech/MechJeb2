#nullable disable
using System;

// No Unity here: this folder is compiled into MechJeb2.UI and, on its own, into MechJebLibTest.
namespace KodeKit.Headless
{
    /// <summary>A picture's node: how large it is and what it is called. What it shows is its view's, drawn on the picture's own surface.</summary>
    [NotAWidget("data: a picture's size; it takes no pointer and no key")]
    public sealed class PictureModel
    {
        public PictureModel(float width, float height, string name)
        {
            Width = width;
            Height = height;
            Name = name;
        }

        public float Width { get; }
        public float Height { get; }
        public string Name { get; }
    }

    /// <summary>
    /// A plot whose points are picked with the pointer (a porkchop's texture): the pixel under it, a click that selects one, a box dragged
    /// to zoom. Places are fractions of the plot, from its bottom-left corner; points are the texture's pixels, y up. A host shows and
    /// sets what is selected through controls of its own as well, which a page has.
    /// </summary>
    [NotAWidget("what the pointer picks on a picture: the host's own controls show and set the same values")]
    public sealed class PlotModel
    {
        /// <summary>A box this many pixels wide or high, or less, is a click.</summary>
        public const int ClickSize = 5;

        readonly Action<int, int> clicked;
        readonly Action<int, int, int, int> zoomBox;

        /// <param name="clicked">Called with the pixel a click selects (null: nothing).</param>
        /// <param name="zoomBox">Called with a dragged box's edges, in pixels: left, right, bottom, top (null: nothing).</param>
        public PlotModel(Action<int, int> clicked, Action<int, int, int, int> zoomBox)
        {
            this.clicked = clicked;
            this.zoomBox = zoomBox;
        }

        int width = 1, height = 1;

        /// <summary>The texture's size in pixels.</summary>
        public void SetSize(int pixelsWide, int pixelsHigh)
        {
            width = pixelsWide;
            height = pixelsHigh;
        }

        // hovering runs every frame: one buffer (readers compare its values)
        readonly int[] hovered = new int[2];

        /// <summary>The point the pointer was over last (null: never on the plot).</summary>
        public int[] HoveredPoint { get; private set; }

        /// <summary>The point clicked last (null: none).</summary>
        public int[] SelectedPoint { get; set; }

        Func<bool> pointerOn;

        /// <summary>Tells whether the pointer is on the plot now: set by what draws it.</summary>
        internal void PointerOn(Func<bool> on) => pointerOn = on;

        /// <summary>The point under the pointer; null while the pointer is not on the plot, or nothing draws it.</summary>
        public int[] UnderPointer => pointerOn != null && pointerOn() ? HoveredPoint : null;

        /// <summary>The pointer is over the plot at (<paramref name="u"/>, <paramref name="v"/>).</summary>
        public void Hover(float u, float v) => HoveredPoint = Pixel(u, v, hovered);

        /// <summary>A button is down on the plot since (<see cref="PressX"/>, <see cref="PressY"/>).</summary>
        public bool Pressed { get; private set; }

        /// <summary>Where the button went down: the corner the dragged box starts from.</summary>
        public float PressX { get; private set; }

        /// <summary>See <see cref="PressX"/>.</summary>
        public float PressY { get; private set; }

        /// <summary>The button went down, or the pointer moved with it down (the box still starts where it went down).</summary>
        public void Press(float u, float v)
        {
            if (Pressed) return;
            Pressed = true;
            PressX = u;
            PressY = v;
        }

        /// <summary>The button went up: a zoom to the box dragged, or a click where it went up when the box is too small to be one.</summary>
        public void Release(float u, float v)
        {
            if (!Pressed) return;
            Pressed = false;
            int[] a = Pixel(PressX, PressY, new int[2]), b = Pixel(u, v, new int[2]);
            if (Math.Abs(a[0] - b[0]) > ClickSize && Math.Abs(a[1] - b[1]) > ClickSize)
                zoomBox?.Invoke(Math.Min(a[0], b[0]), Math.Max(a[0], b[0]), Math.Min(a[1], b[1]), Math.Max(a[1], b[1]));
            else
            {
                SelectedPoint = b;
                clicked?.Invoke(b[0], b[1]);
            }
        }

        int[] Pixel(float u, float v, int[] into)
        {
            into[0] = Math.Max(0, Math.Min(width - 1, (int)(u * width)));
            into[1] = Math.Max(0, Math.Min(height - 1, (int)(v * height)));
            return into;
        }
    }
}
