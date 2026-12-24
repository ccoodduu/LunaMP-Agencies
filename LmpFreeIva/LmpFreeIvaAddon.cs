using LmpClient;
using LmpClient.Systems.Aboard;
using System;
using UnityEngine;

[assembly: KSPAssembly("LmpFreeIva", 1, 0)]
[assembly: KSPAssemblyDependency("LMP", 0, 30)]
[assembly: KSPAssemblyDependency("FreeIva", 0, 2)]

namespace LmpFreeIva
{
    /// <summary>
    /// Connects LMP with FreeIva: the others aboard see where this player walks, and a hatch to the outside is no cut.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class LmpFreeIvaAddon : MonoBehaviour
    {
        public void Awake()
        {
            FreeIvaWalker walker = null;
            Connect("the others will not see you walk", () =>
            {
                walker = new FreeIvaWalker();
                OthersAreTaken.Patch();
                Hatches.Patch();
                AboardSystem.Walker = walker;
            });
            if (AboardSystem.Walker != null) Connect("the view jumps when you go through a hatch", () => Passage.Patch(walker));
        }

        private static void Connect(string without, Action patch)
        {
            try
            {
                patch();
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: This version of FreeIva is not supported, {without}: {e}");
            }
        }
    }
}
