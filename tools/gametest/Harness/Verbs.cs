using System;
using System.Collections.Generic;

namespace LmpTestHarness
{
    /// <summary>The commands that a scenario can send. Two commands with one name are an error; otherwise the later one wins unseen.</summary>
    internal sealed class Verbs
    {
        private readonly Dictionary<string, Func<string[], object>> _verbs = new Dictionary<string, Func<string[], object>>();

        public Func<string[], object> this[string name]
        {
            get => _verbs.TryGetValue(name, out var verb) ? verb : throw new ArgumentException($"There is no verb {name}");
            set
            {
                if (_verbs.ContainsKey(name)) throw new ArgumentException($"Two verbs have the name {name}");
                _verbs[name] = value;
            }
        }
    }
}
