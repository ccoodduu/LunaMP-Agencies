using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace LmpCommon.Craft
{
    /// <summary>
    /// A node of a craft file as KSP writes it: values and nodes in their order, and a name can occur more than once.
    /// </summary>
    public class CraftNode
    {
        /// <summary>
        /// A few bytes can hold a text with nodes in nodes a hundred thousand deep, and whoever reads it ends. A pocket in a pocket is 10 deep.
        /// </summary>
        private const int MaxDepth = 50;

        public string Name = string.Empty;
        public List<KeyValuePair<string, string>> Values = new List<KeyValuePair<string, string>>();
        public List<CraftNode> Nodes = new List<CraftNode>();

        public string this[string key] => Values.FirstOrDefault(v => v.Key == key).Value;

        public IEnumerable<string> All(string key) => Values.Where(v => v.Key == key).Select(v => v.Value);

        public static CraftNode Parse(string text)
        {
            var root = new CraftNode();
            var open = new Stack<CraftNode>();
            open.Push(root);
            var name = string.Empty;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                if (line == "{")
                {
                    if (open.Count > MaxDepth) throw new FormatException("It has too many nodes in nodes");
                    var node = new CraftNode { Name = name };
                    open.Peek().Nodes.Add(node);
                    open.Push(node);
                }
                else if (line == "}")
                {
                    if (open.Count == 1) throw new FormatException("A node ends that did not begin");
                    open.Pop();
                }
                else
                {
                    var equals = line.IndexOf('=');
                    if (equals < 0) name = line;
                    else open.Peek().Values.Add(new KeyValuePair<string, string>(line.Substring(0, equals).Trim(), line.Substring(equals + 1).Trim()));
                }
            }

            if (open.Count != 1) throw new FormatException("A node does not end");
            return root;
        }

        public override string ToString()
        {
            var text = new StringBuilder();
            WriteContent(text, 0);
            return text.ToString();
        }

        private void WriteContent(StringBuilder text, int depth)
        {
            foreach (var value in Values) text.Append('\t', depth).Append(value.Key).Append(" = ").Append(value.Value).Append('\n');
            foreach (var node in Nodes)
            {
                text.Append('\t', depth).Append(node.Name).Append('\n').Append('\t', depth).Append("{\n");
                node.WriteContent(text, depth + 1);
                text.Append('\t', depth).Append("}\n");
            }
        }
    }
}
