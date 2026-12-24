using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// KSP numbers a part by its place in memory, and two games can give the same number to different parts. While several players build one
    /// craft, new parts get a random number.
    /// </summary>
    [HarmonyPatch]
    public class CraftNumbers
    {
        private static readonly Random Random = new Random(Guid.NewGuid().GetHashCode());

        public static bool AreRandom { get; set; }

        [HarmonyTargetMethods]
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Part), nameof(Part.Awake));
            yield return AccessTools.Method(typeof(ShipConstruction), "OnPipelineFinished");
            yield return AccessTools.Method(typeof(ShipConstruction), nameof(ShipConstruction.SanitizeCraftIDs));
        }

        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var original = AccessTools.Method(typeof(UnityEngine.Object), nameof(UnityEngine.Object.GetInstanceID));
            foreach (var instruction in instructions)
            {
                if (instruction.operand is MethodInfo method && method == original)
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(CraftNumbers), nameof(NumberOf));
                }
                yield return instruction;
            }
        }

        private static int NumberOf(UnityEngine.Object part) => AreRandom ? Random.Next(1, int.MaxValue) : part.GetInstanceID();
    }
}
