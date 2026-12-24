using KSP.Localization;
using System;
using System.IO;
using System.Linq;

namespace LmpClient.Systems.Revert
{
    /// <summary>
    /// All that is needed to launch the same craft once more, or to open it in the editor. The files and the universe can change meanwhile.
    /// </summary>
    public class RememberedLaunch
    {
        private const string NameOf = "ship = ", FacilityOf = "type = ";

        private readonly string _craft;
        private readonly string _flag;
        private readonly string _site;
        private readonly VesselCrewManifest _crew;
        private readonly double _time;

        public int Id { get; } = Guid.NewGuid().GetHashCode() & int.MaxValue;
        public string Name { get; }
        public Guid VesselId { get; set; }

        private EditorFacility Facility => Value(FacilityOf) == nameof(EditorFacility.SPH) ? EditorFacility.SPH : EditorFacility.VAB;

        public RememberedLaunch(string craftFile, string flag, string site, VesselCrewManifest crew)
        {
            _craft = File.ReadAllText(craftFile);
            _flag = flag;
            _site = site;
            _crew = crew;
            _time = Planetarium.GetUniversalTime();
            // The craft that come with KSP have a key here, and what it means as a comment.
            Name = Localizer.Format(Value(NameOf).Split(new[] { "//" }, StringSplitOptions.None)[0].Trim());
        }

        private string Value(string key) => _craft.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith(key))?.Substring(key.Length) ?? "";

        private void GiveCraftToKsp()
        {
            ShipConstruction.ShipConfig = ConfigNode.Parse(_craft);
            ShipConstruction.ShipType = Facility;
            ShipConstruction.ShipManifest = _crew;
        }

        /// <summary>KSP keeps every launched craft in this file. It has no name for it before the editor was open for the first time.</summary>
        private string WriteCraft()
        {
            var name = KSPUtil.SanitizeString(EditorLogic.autoShipName ?? "Auto-Saved Ship", '_', true);
            var file = $"{ShipConstruction.GetShipsPathFor(HighLogic.SaveFolder, Facility)}{name}.craft";
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, _craft);
            return file;
        }

        /// <summary>
        /// For a flight that KSP did not begin with this launch, so that its buttons work and say how long ago it was. The files stay as
        /// they are, because the last launch from the editor may be another one.
        /// </summary>
        public void TellKsp()
        {
            GiveCraftToKsp();
            FlightDriver.PreLaunchState = FlightDriver.PostInitState;
            HarmonyLib.AccessTools.PropertySetter(typeof(GameBackup), nameof(GameBackup.UniversalTime)).Invoke(FlightDriver.PostInitState, new object[] { _time });
        }

        public void Launch() => FlightDriver.StartWithNewLaunch(WriteCraft(), _flag, _site, _crew);

        public void Edit(EditorFacility facility)
        {
            GiveCraftToKsp();
            EditorDriver.StartupBehaviour = EditorDriver.StartupBehaviours.LOAD_FROM_CACHE;
            EditorDriver.StartEditor(facility);
        }
    }
}
