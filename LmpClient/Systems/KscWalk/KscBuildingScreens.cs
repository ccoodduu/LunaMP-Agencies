using KSP.UI;
using KSP.UI.Screens;
using LmpCommon.Ksc;
using UnityEngine;

namespace LmpClient.Systems.KscWalk
{
    /// <summary>
    /// Mission control, R&amp;D, administration and the astronaut complex are windows that KSP only opens in the overview of the space
    /// center. What opens them there is remembered, and does the same over the flight.
    /// </summary>
    internal static class KscBuildingScreens
    {
        private static UICanvasPrefab _missionControl, _astronautComplex, _administration, _research;
        private static Cubemap _reflectionInResearch;
        private static GameObject _opener;
        private static Vector3 _sizeOfPortraits;

        /// <summary>
        /// Call it in the overview.
        /// </summary>
        internal static void Remember()
        {
            var missionControl = Object.FindObjectOfType<MCSceneSpawner>();
            if (missionControl) _missionControl = missionControl.missionControlPrefab;
            var astronautComplex = Object.FindObjectOfType<ACSceneSpawner>();
            if (astronautComplex) _astronautComplex = astronautComplex.ACScreenPrefab;
            var administration = Object.FindObjectOfType<AdministrationSceneSpawner>();
            if (administration) _administration = administration.AdministrationScreenPrefab;
            var research = Object.FindObjectOfType<RDSceneSpawner>();
            if (!research) return;
            _research = research.RDScreenPrefab;
            _reflectionInResearch = research.RDSceneReflection;
        }

        internal static void Open(KscBuilding building)
        {
            // KSP draws the faces of the crew over everything else.
            var portraits = FlightUIModeController.Instance.crew.transform;
            _sizeOfPortraits = portraits.localScale;
            portraits.localScale = Vector3.zero;

            _opener = new GameObject("LMP building");
            switch (building)
            {
                case KscBuilding.MissionControl:
                    _opener.AddComponent<MCSceneSpawner>().missionControlPrefab = _missionControl;
                    GameEvents.onGUIMissionControlSpawn.Fire();
                    break;
                case KscBuilding.AstronautComplex:
                    _opener.AddComponent<ACSceneSpawner>().ACScreenPrefab = _astronautComplex;
                    HighLogic.CurrentGame.CrewRoster.CheckRosterRespawn();
                    GameEvents.onGUIAstronautComplexSpawn.Fire();
                    break;
                case KscBuilding.Administration:
                    _opener.AddComponent<AdministrationSceneSpawner>().AdministrationScreenPrefab = _administration;
                    GameEvents.onGUIAdministrationFacilitySpawn.Fire();
                    break;
                case KscBuilding.Research:
                    var research = _opener.AddComponent<RDSceneSpawner>();
                    research.RDScreenPrefab = _research;
                    research.RDSceneReflection = _reflectionInResearch;
                    GameEvents.onGUIRnDComplexSpawn.Fire();
                    break;
            }
        }

        /// <summary>
        /// Does what the exit button of the window does.
        /// </summary>
        internal static void Close(KscBuilding building)
        {
            switch (building)
            {
                case KscBuilding.MissionControl:
                    GameEvents.onGUIMissionControlDespawn.Fire();
                    break;
                case KscBuilding.AstronautComplex:
                    GameEvents.onGUIAstronautComplexDespawn.Fire();
                    break;
                case KscBuilding.Administration:
                    GameEvents.onGUIAdministrationFacilityDespawn.Fire();
                    break;
                case KscBuilding.Research:
                    GameEvents.onGUIRnDComplexDespawn.Fire();
                    break;
            }
        }

        internal static void Closed()
        {
            if (!_opener) return;
            Object.Destroy(_opener);
            _opener = null;
            if (FlightUIModeController.Instance) FlightUIModeController.Instance.crew.transform.localScale = _sizeOfPortraits;
        }
    }
}
