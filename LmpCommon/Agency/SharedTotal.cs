using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Agency
{
    /// <summary>
    /// Funds, science or reputation of an agency in the game of one member: the last total of the server, and the own changes that are not in
    /// it yet. See docs/design/shared-funds.md.
    /// </summary>
    public class SharedTotal
    {
        private readonly Queue<double> _underWay = new Queue<double>();
        private double _total;
        private int _counted;

        /// <summary>The server has said the total at least once</summary>
        public bool IsKnown { get; private set; }

        public double Value => _total + _underWay.Sum();

        /// <summary>Call it when the change is sent to the server</summary>
        public void Change(double change) => _underWay.Enqueue(change);

        /// <param name="total">The total of the agency</param>
        /// <param name="counted">How many changes of this member are in it</param>
        public void Answer(double total, int counted)
        {
            for (; _counted < counted && _underWay.Count > 0; _counted++) _underWay.Dequeue();
            _total = total;
            IsKnown = true;
        }
    }
}
