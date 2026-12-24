using LmpClient.Localization.Structures;
using LmpCommon.Xml;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace LmpCommonTest
{
    /// <summary>
    /// The texts of the client: English is in the classes, and Danish must have all of them.
    /// </summary>
    [TestClass]
    public class LocalizationTest
    {
        private static IEnumerable<object[]> Texts => typeof(StatusWindowText).Assembly.GetTypes()
            .Where(type => type.IsClass && type.IsPublic && type.Namespace == typeof(StatusWindowText).Namespace).Select(type => new object[] { type });

        private static string Folder([CallerFilePath] string here = null) => Path.Combine(Path.GetDirectoryName(here), "..", "LmpClient", "Localization", "XML");

        public static string NameOfCase(System.Reflection.MethodInfo test, object[] data) => $"{test.Name} {((Type)data[0]).Name}";

        private static Dictionary<string, string> English(Type texts)
        {
            var defaults = Activator.CreateInstance(texts);
            return texts.GetProperties().ToDictionary(p => p.Name, p => (string)p.GetValue(defaults));
        }

        private static Dictionary<string, string> Read(string language, Type texts)
        {
            var file = Path.Combine(Folder(), language, texts.Name + ".xml");
            return File.Exists(file) ? XDocument.Parse(File.ReadAllText(file)).Root.Elements().ToDictionary(e => e.Name.LocalName, e => e.Value) : null;
        }

        /// <summary>{0} and {1:0.0}, and the $1 of plain LunaMultiplayer</summary>
        private static string Placeholders(string text) =>
            string.Join(" ", Regex.Matches(text, @"\{\d+[^}]*\}|\$\d").Select(m => m.Value).Distinct().OrderBy(p => p, StringComparer.Ordinal));

        [DataTestMethod]
        [DynamicData(nameof(Texts), DynamicDataDisplayName = nameof(NameOfCase))]
        public void DanishHasEveryText(Type texts)
        {
            var english = English(texts);
            var danish = Read("Danish", texts);
            Assert.IsNotNull(danish, $"There is no Danish/{texts.Name}.xml");
            CollectionAssert.AreEquivalent(english.Keys, danish.Keys);
            foreach (var name in english.Keys)
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(danish[name]), $"{name} is empty");
                Assert.AreEqual(Placeholders(english[name]), Placeholders(danish[name]), $"{name}: \"{danish[name]}\"");
            }
        }

        /// <summary>
        /// The numbers in a text belong to the values that the code gives it, and a wrong one would stop the window.
        /// </summary>
        [DataTestMethod]
        [DynamicData(nameof(Texts), DynamicDataDisplayName = nameof(NameOfCase))]
        public void EveryTextWithNumbersCanBeFilledIn(Type texts)
        {
            foreach (var text in English(texts).Concat(Read("Danish", texts)).Where(t => t.Value.Contains("{0")))
                Assert.IsNotNull(string.Format(text.Value, Enumerable.Repeat<object>(1, 9).ToArray()), text.Key);
        }

        /// <summary>
        /// The other languages have none of the texts of this fork.
        /// </summary>
        [TestMethod]
        public void AMissingTextIsInEnglish()
        {
            var texts = LunaXmlSerializer.ReadXmlFromString<VoiceText>("<VoiceText><Mute>Stumm</Mute><OfAnotherVersion>?</OfAnotherVersion></VoiceText>");
            Assert.AreEqual("Stumm", texts.Mute);
            Assert.AreEqual(new VoiceText().TakePart, texts.TakePart);
        }
    }
}
