using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Craft
{
    /// <summary>
    /// A craft that several players build, as the server has it. It gives the changes their order.
    /// </summary>
    public class SharedCraft
    {
        private readonly Dictionary<string, HeldParts> _builders = new Dictionary<string, HeldParts>();

        public int Number { get; private set; }
        public string Craft { get; private set; }

        /// <summary>Who made the last change</summary>
        public string Author { get; private set; }

        public string Name { get; private set; }
        public IReadOnlyCollection<string> Builders => _builders.Keys;

        public SharedCraft(string builder, string craft)
        {
            _builders.Add(builder, new HeldParts());
            Take(builder, craft);
        }

        private void Take(string author, string craft)
        {
            Number++;
            Author = author;
            Craft = craft;
            Name = CraftNode.Parse(craft)["ship"] ?? string.Empty;
        }

        public int HeldBy(string builder) => _builders[builder].Count;

        public void Join(string builder)
        {
            if (!_builders.ContainsKey(builder)) _builders.Add(builder, new HeldParts());
        }

        /// <summary>
        /// A change that was made on an older craft is not taken. Its author already has the newer one on the way, and sends the change again
        /// on top of that.
        /// </summary>
        /// <param name="inHand">The parts that the player has beside the craft</param>
        public bool Change(string builder, int number, string craft, ICollection<string> inHand)
        {
            if (number != Number || !_builders.TryGetValue(builder, out var held)) return false;
            held.Update(Craft, craft, inHand);
            Take(builder, craft);
            return true;
        }

        /// <summary>
        /// The player put parts away without a change of the craft.
        /// </summary>
        public bool Hold(string builder, ICollection<string> inHand)
        {
            if (!_builders.TryGetValue(builder, out var held)) return false;
            var count = held.Count;
            held.Update(Craft, Craft, inHand);
            return held.Count != count;
        }

        /// <summary>
        /// True when the parts that the player still held came back and changed the craft.
        /// </summary>
        /// <param name="lost">The held parts that could not come back</param>
        public bool Leave(string builder, out string[] lost)
        {
            lost = new string[0];
            if (!_builders.TryGetValue(builder, out var held)) return false;
            _builders.Remove(builder);
            if (held.Count == 0 || !_builders.Any()) return false;

            var craft = held.PutBack(Craft, out lost);
            if (craft == Craft) return false;
            Take(builder, craft);
            return true;
        }
    }
}
