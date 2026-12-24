using System;
using System.Globalization;
using System.Linq;

namespace LmpCommon.Craft
{
    /// <summary>
    /// The place of a part in the room, as a craft file has it.
    /// </summary>
    internal struct CraftPlace
    {
        /// <summary>The same place after another game loaded and saved it. A nudge with KSP's finest step is 100 times larger.</summary>
        private const double Tolerance = 1e-4;

        private double[] _position;
        private double[] _rotation;

        public static CraftPlace Of(CraftNode part) => new CraftPlace { _position = Numbers(part["pos"], 3), _rotation = Numbers(part["rot"], 4) };

        /// <summary>
        /// Where a part gets when the one it hangs on goes from one place to another.
        /// </summary>
        public CraftPlace MovedAlong(CraftPlace from, CraftPlace to)
        {
            var turn = Multiply(to._rotation, Inverse(from._rotation));
            var arm = Rotate(turn, Minus(_position, from._position));
            return new CraftPlace { _position = arm.Zip(to._position, (a, b) => a + b).ToArray(), _rotation = Multiply(turn, _rotation) };
        }

        public bool IsNear(CraftPlace other) =>
            Minus(_position, other._position).All(d => Math.Abs(d) < Tolerance) &&
            // A rotation and its negative are the same.
            1 - Math.Abs(_rotation.Zip(other._rotation, (a, b) => a * b).Sum()) / (Length(_rotation) * Length(other._rotation)) < Tolerance * Tolerance;

        public string Position => Text(_position);
        public string Rotation => Text(_rotation);

        private static double[] Numbers(string text, int count)
        {
            var numbers = (text ?? string.Empty).Split(',')
                .Select(n => double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : double.NaN).ToArray();
            if (numbers.Length != count || numbers.Any(n => double.IsNaN(n) || double.IsInfinity(n)) || count == 4 && numbers.All(n => n == 0))
                throw new FormatException("A part without a place");
            return numbers;
        }

        private static string Text(double[] numbers) => string.Join(",", numbers.Select(n => ((float)n).ToString("G9", CultureInfo.InvariantCulture)));

        private static double Length(double[] rotation) => Math.Sqrt(rotation.Sum(n => n * n));

        private static double[] Minus(double[] a, double[] b) => a.Zip(b, (x, y) => x - y).ToArray();

        private static double[] Inverse(double[] rotation) => new[] { -rotation[0], -rotation[1], -rotation[2], rotation[3] };

        private static double[] Multiply(double[] a, double[] b) => new[]
        {
            a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1],
            a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
            a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3],
            a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2]
        };

        private static double[] Rotate(double[] turn, double[] v)
        {
            var rotated = Multiply(Multiply(turn, new[] { v[0], v[1], v[2], 0 }), Inverse(turn));
            return new[] { rotated[0], rotated[1], rotated[2] };
        }
    }
}
