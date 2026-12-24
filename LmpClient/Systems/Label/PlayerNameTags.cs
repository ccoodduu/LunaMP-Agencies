using LmpClient.Localization;
using LmpClient.Systems.Agency;
using LmpClient.Systems.Lock;
using LmpClient.Systems.PlayerColorSys;
using LmpClient.Systems.Status;
using LmpClient.Windows.Agency;
using LmpCommon.Enums;
using LmpCommon.Ksc;
using UnityEngine;

namespace LmpClient.Systems.Label
{
    /// <summary>
    /// The name of the player above a kerbal or vessel close by. KSP's own labels, which LMP adds the player to, only start
    /// at 150 m. The same key (F4) hides both.
    /// </summary>
    public static class PlayerNameTags
    {
        private const float HeadHeight = 0.6f;
        private const float PixelsAboveHead = 10;
        private const float PixelsAboveAgencyPlate = 52;
        private static readonly Vector2 Size = new Vector2(300, 36);

        private static GUIStyle _text, _shadow;

        internal static void Draw()
        {
            if (Event.current.type != EventType.Repaint || !AreShown()) return;

            if (_text == null)
            {
                _text = new GUIStyle(HighLogic.Skin.label)
                {
                    font = HighLogic.Skin.font, alignment = TextAnchor.LowerCenter, fontStyle = FontStyle.Bold, fontSize = 14, wordWrap = false,
                    clipping = TextClipping.Overflow, padding = new RectOffset()
                };
                _shadow = new GUIStyle(_text) { normal = { textColor = Color.black } };
            }

            foreach (var vessel in FlightGlobals.VesselsLoaded)
            {
                if (!TryGetTag(vessel, out var player, out var position)) continue;

                var text = TextOf(vessel, player);
                var place = new Rect(position.x - Size.x / 2, position.y - Size.y, Size.x, Size.y);
                GUI.Label(new Rect(place.position + Vector2.one, Size), text, _shadow);
                _text.normal.textColor = PlayerColorSystem.Singleton.GetPlayerColor(player);
                GUI.Label(place, text, _text);
            }
        }

        /// <summary>
        /// The kerbal of a player who is in a building waits at the door.
        /// </summary>
        public static string TextOf(Vessel vessel, string player)
        {
            var building = vessel.isEVA ? StatusSystem.Singleton.GetPlayerStatus(player)?.Building ?? KscBuilding.None : KscBuilding.None;
            return building == KscBuilding.None ? player : $"{player}\n{LocalizationContainer.BuildingsText.In(building)}";
        }

        public static bool AreShown()
        {
            if (MainSystem.NetworkState < ClientState.Running || !HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready) return false;
            if (!GameSettings.FLT_VESSEL_LABELS || MapView.MapIsEnabled || StockUiOverlayGate.Covered()) return false;

            var mode = CameraManager.Instance ? CameraManager.Instance.currentCameraMode : CameraManager.CameraMode.Flight;
            return mode == CameraManager.CameraMode.Flight || mode == CameraManager.CameraMode.External;
        }

        /// <summary>
        /// The player who moves the vessel and where the name goes, in pixels from the top left of the screen.
        /// </summary>
        public static bool TryGetTag(Vessel vessel, out string player, out Vector2 position)
        {
            player = null;
            position = Vector2.zero;
            if (!vessel || vessel == FlightGlobals.ActiveVessel || !FlightGlobals.ActiveVessel || !VesselLabels.Instance) return false;

            var body = vessel.isEVA ? vessel.transform.position : (Vector3)vessel.CoM;
            if ((body - FlightGlobals.ActiveVessel.transform.position).magnitude > VesselLabels.Instance.GetLabelType(vessel).minDrawDistance) return false;

            player = LockSystem.LockQuery.GetControlLockOwner(vessel.id);
            if (string.IsNullOrEmpty(player) || !VisibilityClient.CanSee(vessel)) return false;

            var camera = FlightCamera.fetch ? FlightCamera.fetch.mainCamera : null;
            if (!camera) return false;

            var center = camera.WorldToScreenPoint(body);
            if (center.z <= 0) return false;

            var head = vessel.isEVA ? camera.WorldToScreenPoint(body + (Vector3)vessel.upAxis * HeadHeight) : center;
            var height = head.y + PixelsAboveHead;
            if (AgencyNameplateOverlay.Covers(vessel)) height = Mathf.Max(height, center.y + PixelsAboveAgencyPlate);
            position = new Vector2(head.x, Screen.height - height);
            return true;
        }
    }
}
