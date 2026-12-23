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
    /// Connects LMP with FreeIva: the others aboard see where this player walks.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Instantly, true)]
    public class LmpFreeIvaAddon : MonoBehaviour
    {
        public void Awake()
        {
            try
            {
                var walker = new FreeIvaWalker();
                AboardSystem.Walker = walker;
                OthersAreTaken.Patch();
                Hatches.Patch();
                Passage.Patch(walker);
            }
            catch (Exception e)
            {
                AboardSystem.Walker = null;
                LunaLog.LogError($"[LMP]: This version of FreeIva is not supported, the others will not see you walk: {e}");
            }
        }
    }
}
