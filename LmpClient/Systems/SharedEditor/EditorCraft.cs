using HarmonyLib;
using KSP.Localization;
using KSP.UI;
using LmpClient.Extensions;
using LmpClient.Localization;
using LmpCommon.Craft;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace LmpClient.Systems.SharedEditor
{
    /// <summary>
    /// The craft in KSP's editor as the text of a craft file. Another craft is put in its place the way that KSP's redo does it.
    /// </summary>
    internal static class EditorCraft
    {
        private const string LaunchLock = "EditorLogic_launchSequence", StatusWindowLock = "LMP_PlayerStatusLock";

        /// <summary>KSP asks before it overwrites a file, unless the craft was last saved under the same name. No file can have this one.</summary>
        private const string NoFileName = "/";

        private static readonly FieldInfo UndoLevel = AccessTools.Field(typeof(EditorLogic), "undoLevel");
        private static readonly FieldInfo UndoLevelAtSave = AccessTools.Field(typeof(EditorLogic), "undoIndexAtLastSave");
        private static readonly FieldInfo NameAtSave = AccessTools.Field(typeof(EditorLogic), "vesselNameAtLastSave");
        private static readonly FieldInfo FileNameAtSave = AccessTools.Field(typeof(EditorLogic), "vesselNameAtLastSave_Sanitized");
        private static readonly FieldInfo SelectedPart = AccessTools.Field(typeof(EditorLogic), "selectedPart");
        private static readonly FieldInfo Fsm = AccessTools.Field(typeof(EditorLogic), "fsm");
        private static readonly FieldInfo PartPicked = AccessTools.Field(typeof(EditorLogic), "on_partPicked");
        private static readonly MethodInfo RestoreState = AccessTools.Method(typeof(EditorLogic), "RestoreState");
        private static readonly MethodInfo DetachPart = AccessTools.Method(typeof(EditorLogic), "detachPart");

        private static EditorLogic Editor => EditorLogic.fetch;

        public static bool IsOpen => HighLogic.LoadedSceneIsEditor && Editor != null && Editor.ship != null;
        public static bool HasParts => IsOpen && Editor.ship.parts.Count > 0;
        public static bool IsSph => EditorDriver.editorFacility == EditorFacility.SPH;
        public static bool IsLoading { get; private set; }

        /// <summary>Whether the player drags something, or see <see cref="IsInUse"/></summary>
        public static bool IsBusy => Input.GetMouseButton(0) || IsInUse;

        /// <summary>
        /// Whether the player launches, or has the root in the hand: then the whole craft moves with the mouse.
        /// </summary>
        public static bool IsInUse => InputLockManager.GetControlLock(LaunchLock) != ControlTypes.None ||
                                      Editor.currentStateName == "st_place" && EditorLogic.SelectedPart != null && EditorLogic.SelectedPart == EditorLogic.RootPart;

        /// <summary>
        /// KSP allows undo at the same moments. The lock of the status window does not count: the player clicks there to join.
        /// </summary>
        public static bool CanLoad => !IsBusy && !InputLockManager.lockStack.Any(l => l.Key != StatusWindowLock && (l.Value & (ulong)ControlTypes.EDITOR_UNDO_REDO) != 0);

        public static string Save()
        {
            var ship = Editor.ship;
            ship.shipName = Editor.shipNameField.text;
            ship.shipDescription = Editor.shipDescriptionField.text;
            ship.missionFlag = EditorLogic.FlagURL;
            return Text(ship.SaveShip());
        }

        public static string Text(ConfigNode craft) => Encoding.UTF8.GetString(craft.Serialize());

        public static bool HasPart(string name) => PartLoader.getPartInfoByName(name)?.partPrefab != null;

        public static string TitleOf(string name) => PartLoader.getPartInfoByName(name)?.title ?? name;

        /// <summary>
        /// The parts in the hand, and those that lie beside the craft
        /// </summary>
        public static string[] InHand() => Beside().Select(Id).ToArray();

        private static List<Part> Beside()
        {
            var onCraft = new HashSet<Part>(Editor.ship.parts);
            return Part.allParts.Where(p => p != null && p.isActiveAndEnabled && p.partInfo != null && !onCraft.Contains(p)).ToList();
        }

        /// <summary>
        /// Puts the craft in the place of the one in the editor. KSP destroys that one first, so when it cannot load the new one, the player gets
        /// the own one again and the exception goes on.
        /// </summary>
        /// <param name="gone">Parts beside the craft that must go too, see <see cref="CraftMerge.Gone"/></param>
        public static void Load(string craft, string own, IEnumerable<string> gone)
        {
            IsLoading = true;
            var loose = new HashSet<Part>(Beside());
            try
            {
                ThrowAway(CraftCheck.PartsOf(craft).Concat(gone));
                Replace(craft);
            }
            catch (Exception)
            {
                foreach (var part in Part.allParts.Where(p => p != null && !loose.Contains(p)).ToList())
                {
                    if (part == null) continue; // It went with the one it hung on.
                    FlightGlobals.PersistentLoadedPartIds.Remove(part.persistentId);
                    UnityEngine.Object.DestroyImmediate(part.gameObject);
                }
                Editor.ship.parts.Clear();

                if (CraftCheck.HasParts(own))
                {
                    ThrowAway(CraftCheck.PartsOf(own));
                    Replace(own);
                }
                throw;
            }
            finally
            {
                IsLoading = false;
            }
        }

        /// <summary>
        /// Deletes those of the parts that are beside the craft: an old one that hung on one without a place, or that another player had put back.
        /// </summary>
        private static void ThrowAway(IEnumerable<string> parts)
        {
            var ids = new HashSet<string>(parts);
            foreach (var part in Beside().Where(p => ids.Contains(Id(p))))
            {
                if (part == null || !part.isActiveAndEnabled) continue; // It went with the one it hung on.
                var body = part.gameObject;
                if (part.parent != null) DetachPart.Invoke(Editor, new object[] { part });
                EditorLogic.DeletePart(part);
                body.SetActive(false); // Unity destroys it at the end of the frame, and KSP looks for equal numbers before.
            }
        }

        private static void Replace(string craft)
        {
            // KSP gives a part another persistent id when it knows the old one, and then robot controllers lose their parts.
            foreach (var part in Editor.ship.parts.Where(p => p != null)) FlightGlobals.PersistentLoadedPartIds.Remove(part.persistentId);
            if (ShipConstruction.ShipManifest == null) ShipConstruction.ShipManifest = new VesselCrewManifest();
            var crewed = new HashSet<uint>(ShipConstruction.ShipManifest.PartManifests.Select(m => m.PartID));

            ShipConstruction.backups.Clear();
            UndoLevel.SetValue(Editor, 0);
            var bytes = Encoding.UTF8.GetBytes(craft);
            ShipConstruction.backups.Add(bytes.DeserializeToConfigNode(bytes.Length));
            RestoreState.Invoke(Editor, new object[] { 1 });

            // KSP says nothing when it stops in the middle.
            var expected = CraftCheck.PartsOf(craft).Count;
            if (Editor.ship.parts.Count != expected) throw new InvalidDataException($"KSP loaded {Editor.ship.parts.Count} of {expected} parts");

            Editor.shipNameField.text = Localizer.Format(Editor.ship.shipName);
            Editor.shipDescriptionField.text = Localizer.Format(Editor.ship.shipDescription);
            EditorLogic.FlagURL = Editor.ship.missionFlag;
            UndoLevelAtSave.SetValue(Editor, -1);
            FillNewSeats(crewed);
        }

        /// <summary>
        /// KSP fills the seats of a pod when the player places it, but not when it comes with a loaded craft.
        /// </summary>
        private static void FillNewSeats(HashSet<uint> crewed)
        {
            var manifest = ShipConstruction.ShipManifest;
            var crew = HighLogic.CurrentGame.CrewRoster.DefaultCrewForVessel(ShipConstruction.ShipConfig, manifest, false);
            foreach (var part in crew.PartManifests.Where(m => !crewed.Contains(m.PartID) && m.GetPartCrew().Any(k => k != null)).ToList())
                manifest.UpdatePartManifest(part.PartID, part);
            if (CrewAssignmentDialog.Instance != null) CrewAssignmentDialog.Instance.RefreshCrewLists(manifest, false, false);
        }

        /// <summary>
        /// Takes a part off the craft: into the hand if that is empty, otherwise it stays beside the craft. Returns its title.
        /// </summary>
        public static string TakeOff(string id, out bool isInHand)
        {
            isInHand = false;
            var part = Editor.ship.parts.Find(p => Id(p) == id);
            if (part == null || part == EditorLogic.RootPart) return null;

            isInHand = Editor.currentStateName == "st_idle";
            if (isInHand)
            {
                IsLoading = true;
                try
                {
                    SelectedPart.SetValue(Editor, part);
                    ((KerbalFSM)Fsm.GetValue(Editor)).RunEvent((KFSMEvent)PartPicked.GetValue(Editor));
                }
                finally
                {
                    IsLoading = false;
                }
            }
            else
            {
                DetachPart.Invoke(Editor, new object[] { part });
                part.freeze();
            }
            return part.partInfo.title;
        }

        /// <summary>
        /// Saves the craft beside the others of the player, under a name that no file has. Returns the name.
        /// </summary>
        public static string SaveBeside(string craft)
        {
            var node = CraftNode.Parse(craft);
            var text = LocalizationContainer.SharedEditorText;
            var name = string.Format(text.OwnName, Editor.shipNameField.text);
            for (var number = 2; File.Exists(ShipConstruction.GetSavePath(name)); number++) name = string.Format(text.OwnNameWithNumber, Editor.shipNameField.text, number);
            node.Values[node.Values.FindIndex(v => v.Key == "ship")] = new KeyValuePair<string, string>("ship", name);
            var path = ShipConstruction.GetSavePath(name);
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? throw new InvalidOperationException(path));
            File.WriteAllText(path, node.ToString());
            return name;
        }

        /// <summary>
        /// The craft is not the one that the player saved last.
        /// </summary>
        public static void ForgetFile()
        {
            NameAtSave.SetValue(Editor, NoFileName);
            FileNameAtSave.SetValue(Editor, NoFileName);
        }

        private static string Id(Part part) => part.partInfo.name + "_" + part.craftID;
    }
}
