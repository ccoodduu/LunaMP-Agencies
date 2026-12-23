using HarmonyLib;
using LmpClient.Systems.Aboard;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace LmpFreeIva
{
    /// <summary>
    /// The hatches of a part have a number: their order in the interior and then in its secondary interiors.
    /// </summary>
    internal static class Hatches
    {
        private static readonly Type Hatch = FreeIvaWalker.Find("FreeIva.FreeIvaHatch");
        private static readonly Type Interior = FreeIvaWalker.Find("FreeIva.InternalModuleFreeIva");
        private static readonly MethodInfo GetForModel = FreeIvaWalker.Need(AccessTools.Method(Interior, "GetForModel"), "GetForModel");
        private static readonly FieldInfo HatchList = FreeIvaWalker.Need(AccessTools.Field(Interior, "Hatches"), "Hatches");
        private static readonly MethodInfo Secondary = FreeIvaWalker.Need(AccessTools.PropertyGetter(Interior, "SecondaryInternalModel"), "SecondaryInternalModel");
        private static readonly MethodInfo CanEva = FreeIvaWalker.Need(AccessTools.PropertyGetter(Hatch, "CanEVA"), "CanEVA");
        private static readonly MethodInfo DesiredOpen = FreeIvaWalker.Need(AccessTools.PropertyGetter(Hatch, "DesiredOpen"), "DesiredOpen");
        private static readonly MethodInfo Connected = FreeIvaWalker.Need(AccessTools.PropertyGetter(Hatch, "ConnectedHatch"), "ConnectedHatch");
        private static readonly MethodInfo HasAnimation = FreeIvaWalker.Need(AccessTools.PropertyGetter(Hatch, "HasAnimation"), "HasAnimation");
        private static readonly MethodInfo SetDesiredOpen = FreeIvaWalker.Need(AccessTools.Method(Hatch, "SetDesiredOpen"), "SetDesiredOpen");

        private static bool _movedByOther;

        public static void Patch() => new Harmony("LunaMultiplayer.FreeIva").Patch(SetDesiredOpen,
            postfix: new HarmonyMethod(typeof(Hatches), nameof(PostfixSetDesiredOpen)));

        public static void Move(Part part, int index, bool open)
        {
            var hatch = Of(part).ElementAtOrDefault(index);
            if (hatch == null || IsOpen(hatch) == open || LeadsOutside(hatch)) return;

            _movedByOther = true;
            try
            {
                SetDesiredOpen.Invoke(hatch, new object[] { open });
            }
            finally
            {
                _movedByOther = false;
            }
        }

        private static void PostfixSetDesiredOpen(InternalModule __instance)
        {
            if (_movedByOther || LeadsOutside(__instance)) return;

            Report(__instance);
            // FreeIva moves the hatch on the other side along when neither has an animation.
            var otherSide = (InternalModule)Connected.Invoke(__instance, null);
            if (otherSide != null && !(bool)HasAnimation.Invoke(__instance, null) && !(bool)HasAnimation.Invoke(otherSide, null)) Report(otherSide);
        }

        private static void Report(InternalModule hatch)
        {
            var index = Of(hatch.part).IndexOf(hatch);
            if (index >= 0) AboardSystem.Singleton.HatchMoved(hatch.part, index, IsOpen(hatch));
        }

        private static bool IsOpen(object hatch) => (bool)DesiredOpen.Invoke(hatch, null);

        /// <summary>
        /// Opening such a hatch is an EVA
        /// </summary>
        private static bool LeadsOutside(object hatch) => (bool)CanEva.Invoke(hatch, null);

        private static List<InternalModule> Of(Part part) =>
            ModulesOf(part).SelectMany(interior => ((IEnumerable)HatchList.GetValue(interior)).Cast<InternalModule>()).ToList();

        /// <summary>
        /// FreeIva's module of the interior and of its secondary interiors
        /// </summary>
        internal static IEnumerable<InternalModule> ModulesOf(Part part)
        {
            var model = part.internalModel;
            while (model != null && GetForModel.Invoke(null, new object[] { model }) is InternalModule interior && interior != null)
            {
                yield return interior;
                model = (InternalModel)Secondary.Invoke(interior, null);
            }
        }
    }
}
