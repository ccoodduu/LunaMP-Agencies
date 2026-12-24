using System.Collections.Generic;
using System.Linq;
using HarmonyLib;

namespace LmpTestHarness
{
    internal static class PatchCommands
    {
        /// <summary>
        /// The methods of KSP that several mods patch, with all patches in the order in which they run.
        /// </summary>
        public static object Shared()
        {
            return Harmony.GetAllPatchedMethods().Select(method => new { method, info = Harmony.GetPatchInfo(method) })
                .Where(m => m.info != null && m.info.Owners.Count(owner => owner != "LmpTestHarness") > 1)
                .ToDictionary(m => m.method.FullDescription(), m => new Dictionary<string, List<string>>
                {
                    ["prefixes"] = Names(m.info.Prefixes), ["postfixes"] = Names(m.info.Postfixes),
                    ["transpilers"] = Names(m.info.Transpilers), ["finalizers"] = Names(m.info.Finalizers),
                }.Where(kind => kind.Value.Count > 0).ToDictionary(kind => kind.Key, kind => kind.Value));
        }

        public static object Owners() => Harmony.GetAllPatchedMethods().Select(Harmony.GetPatchInfo).Where(info => info != null)
            .SelectMany(info => info.Owners).GroupBy(owner => owner).ToDictionary(group => group.Key, group => group.Count());

        private static List<string> Names(IEnumerable<Patch> patches) => patches.OrderByDescending(patch => patch.priority).ThenBy(patch => patch.index)
            .Select(patch => $"{patch.owner}: {patch.PatchMethod.DeclaringType?.FullName}.{patch.PatchMethod.Name}").ToList();
    }
}
