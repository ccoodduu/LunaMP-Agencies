using System.Globalization;
using System.Linq;

namespace LmpCommon.Craft
{
    /// <summary>
    /// The place of a part in the editor, as a craft file has it.
    /// </summary>
    internal struct CraftPlace
    {
        private double[] _position;
        private double[] _rotation;

        public static CraftPlace Of(CraftNode part) => new CraftPlace { _position = Numbers(part["pos"], 3), _rotation = Numbers(part["rot"], 4) };

        /// <summary>
        /// Where a part gets when the one it hangs on goes from one place to another.
        /// </summary>
        public CraftPlace MovedAlong(CraftPlace from, CraftPlace to)
        {
            var turn = Multiply(to._rotation, new[] { -from._rotation[0], -from._rotation[1], -from._rotation[2], from._rotation[3] });
            var arm = Rotate(turn, _position.Zip(from._position, (a, b) => a - b).ToArray());
            return new CraftPlace { _position = arm.Zip(to._position, (a, b) => a + b).ToArray(), _rotation = Multiply(turn, _rotation) };
        }

        public bool Equals(CraftPlace other) => _position.SequenceEqual(other._position) && _rotation.SequenceEqual(other._rotation);

        public string Position => Text(_position);
        public string Rotation => Text(_rotation);

        private static double[] Numbers(string text, int count)
        {
            var numbers = (text ?? string.Empty).Split(',').Select(n => double.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : 0).ToArray();
            return numbers.Length == count ? numbers : count == 4 ? new double[] { 0, 0, 0, 1 } : new double[count];
        }

        private static string Text(double[] numbers) => string.Join(",", numbers.Select(n => ((float)n).ToString("G9", CultureInfo.InvariantCulture)));

        private static double[] Multiply(double[] a, double[] b) => new[]
        {
            a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1],
            a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
            a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3],
            a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2]
        };

        private static double[] Rotate(double[] turn, double[] v)
        {
            var rotated = Multiply(Multiply(turn, new[] { v[0], v[1], v[2], 0 }), new[] { -turn[0], -turn[1], -turn[2], turn[3] });
            return new[] { rotated[0], rotated[1], rotated[2] };
        }
    }
}
