using System;

namespace LmpCommon.Windows
{
    /// <summary>
    /// A rectangle on the screen in pixels, from the top left corner
    /// </summary>
    public struct Area
    {
        public readonly float X, Y, Width, Height;

        public Area(float x, float y, float width, float height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public Area At(float x, float y) => new Area(x, y, Width, Height);

        /// <summary>How many square pixels the two share</summary>
        public float Overlap(Area other) => Math.Max(0, Math.Min(X + Width, other.X + other.Width) - Math.Max(X, other.X)) *
                                            Math.Max(0, Math.Min(Y + Height, other.Y + other.Height) - Math.Max(Y, other.Y));

        public override string ToString() => $"{X:0},{Y:0} {Width:0}x{Height:0}";
    }
}
