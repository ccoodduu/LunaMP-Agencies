using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace LmpCommon.Report
{
    /// <summary>
    /// Settings for a report. A text among them can be a password or an address, also one that somebody adds to the settings next year. So a text is
    /// only shown when it is on the list of those that are harmless.
    /// </summary>
    public static class SettingsText
    {
        public static IEnumerable<string> Describe(object settings, params string[] harmless)
        {
            foreach (var property in settings.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                         .Where(p => p.CanRead && p.GetIndexParameters().Length == 0).OrderBy(p => p.Name, StringComparer.Ordinal))
                yield return $"{property.Name}: {Describe(property.GetValue(settings, null), harmless.Contains(property.Name))}";
        }

        private static string Describe(object value, bool isHarmless)
        {
            switch (value)
            {
                case null: return "(empty)";
                case string text when text.Length == 0: return "(empty)";
                case string text: return isHarmless ? text.Replace("\r", " ").Replace("\n", " ") : "(a text that is not shown here)";
                case ICollection list: return $"({list.Count} entries)";
                case IFormattable number when value.GetType().IsPrimitive || value.GetType().IsEnum: return number.ToString(null, CultureInfo.InvariantCulture);
                case bool flag: return flag ? "true" : "false";
                default: return $"({value.GetType().Name})";
            }
        }
    }
}
