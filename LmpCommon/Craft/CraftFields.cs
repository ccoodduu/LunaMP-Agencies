using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LmpCommon.Craft
{
    /// <summary>
    /// The values that KSP turns into numbers and words of its own when it reads a craft. It stops at the first one that it cannot read.
    /// </summary>
    internal static class CraftFields
    {
        private static readonly Dictionary<string, Func<string, bool>> OfCraft = new Dictionary<string, Func<string, bool>>
        {
            ["type"] = OneOf("None", "VAB", "SPH"),
            ["size"] = AreNumbers,
            ["rot"] = AreNumbers,
            ["persistentId"] = IsId,
            ["steamPublishedFileId"] = value => ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _),
            ["vesselType"] = OneOf("Debris", "SpaceObject", "Unknown", "Probe", "Relay", "Rover", "Lander", "Ship", "Plane", "Station", "Base", "EVA", "Flag",
                "DeployedScienceController", "DeployedSciencePart", "DroppedPart", "DeployedGroundPart"),
        };

        private static readonly Dictionary<string, Func<string, bool>> OfPart = new Dictionary<string, Func<string, bool>>
        {
            ["persistentId"] = IsId,
            ["pos"] = AreNumbers,
            ["attPos"] = AreNumbers,
            ["attPos0"] = AreNumbers,
            ["rot"] = AreNumbers,
            ["attRot"] = AreNumbers,
            ["attRot0"] = AreNumbers,
            ["mir"] = AreNumbers,
            ["symMethod"] = OneOf("Radial", "Mirror"),
            ["autostrutMode"] = OneOf("Off", "Root", "Heaviest", "Grandparent", "ForceRoot", "ForceHeaviest", "ForceGrandparent"),
            ["rigidAttachment"] = IsBoolean,
            ["sameVesselCollision"] = IsBoolean,
            ["istg"] = IsInteger,
            ["dstg"] = IsInteger,
            ["sidx"] = IsInteger,
            ["sqor"] = IsInteger,
            ["sepI"] = IsInteger,
            ["resPri"] = IsInteger,
            ["attm"] = IsInteger,
            [CraftParts.StackNode] = IsConnection,
            [CraftParts.SurfaceNode] = IsConnection,
        };

        /// <summary>The first value that KSP cannot read, or null</summary>
        public static string FindFault(CraftNode craft) =>
            Unreadable(craft, OfCraft) ?? craft.Nodes.Where(n => n.Name == CraftParts.Part).Select(part => Unreadable(part, OfPart)).FirstOrDefault(fault => fault != null);

        private static string Unreadable(CraftNode node, Dictionary<string, Func<string, bool>> fields) =>
            node.Values.Where(v => fields.TryGetValue(v.Key, out var isReadable) && !isReadable(v.Value)).Select(v => $"{v.Key} = {v.Value}").FirstOrDefault();

        private static Func<string, bool> OneOf(params string[] words) => words.Contains;

        private static bool IsBoolean(string value) => bool.TryParse(value, out _);
        private static bool IsInteger(string value) => int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _);
        private static bool IsId(string value) => uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _);

        private static bool AreNumbers(string value) =>
            value.Split(',', '|').All(n => float.TryParse(n, NumberStyles.Float, CultureInfo.InvariantCulture, out _));

        // bottom,fuelTank_4294392496 or bottom,Null_0_0|-0.4|0_... or srfAttach,fuelTank_4294392496,mesh,0|0|0,...
        private static bool IsConnection(string value)
        {
            var values = value.Split(',');
            var words = values.Length < 2 ? new string[0] : values[1].Split('_');
            return words.Length > 1 && IsId(words[1]) && words.Skip(2).Concat(values.Skip(3)).All(AreNumbers) && (values.Length < 4 || values.Length > 5);
        }
    }
}
