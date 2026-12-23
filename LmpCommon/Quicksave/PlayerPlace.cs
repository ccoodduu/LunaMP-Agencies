using System;
using System.Linq;

namespace LmpCommon.Quicksave
{
    public enum PlaceScene { SpaceCenter, TrackingStation, Flight }

    /// <summary>
    /// Where a player was at the time of a quicksave. The player comes back here after going back.
    /// </summary>
    public class PlayerPlace
    {
        public PlaceScene Scene;
        /// <summary>The vessel in flight</summary>
        public Guid VesselId;
        /// <summary>The kerbal that the player was, or empty</summary>
        public string Kerbal = "";
        /// <summary>The player had the controls of the vessel</summary>
        public bool Flies;

        /// <summary>One line, because it is one in the file of the restore point</summary>
        public override string ToString() => Scene != PlaceScene.Flight ? Scene.ToString() : $"{Scene}; {VesselId}; {(Flies ? "pilot" : "aboard")}; {Kerbal.Replace('\n', ' ').Replace('\r', ' ')}";

        /// <summary>Null when the text is something else</summary>
        public static PlayerPlace Parse(string text)
        {
            var parts = (text ?? "").Split(new[] { ';' }, 4).Select(p => p.Trim()).ToArray();
            if (!Enum.TryParse(parts[0], out PlaceScene scene) || !Enum.IsDefined(typeof(PlaceScene), scene)) return null;
            if (scene != PlaceScene.Flight) return new PlayerPlace { Scene = scene };
            return parts.Length == 4 && Guid.TryParse(parts[1], out var vessel)
                ? new PlayerPlace { Scene = scene, VesselId = vessel, Flies = parts[2] == "pilot", Kerbal = parts[3] }
                : null;
        }
    }
}
