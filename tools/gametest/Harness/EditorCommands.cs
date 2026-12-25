using HarmonyLib;
using KSP.UI.Screens;
using LmpClient.Systems.Agency;
using LmpClient.Systems.SharedEditor;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// A player in the editor. The parts go through the states of KSP's editor as with the mouse; only the place is given.
    /// </summary>
    internal static class EditorCommands
    {
        private static EditorLogic Editor => EditorLogic.fetch;
        private static SharedEditorSystem Shared => SharedEditorSystem.Singleton;

        public static void Register(Verbs verbs)
        {
            verbs["craft"] = _ => Craft();
            verbs["craftload"] = Load;
            verbs["craftname"] = a => { Editor.shipNameField.text = string.Join(" ", a); return null; };
            verbs["craftsave"] = _ => { AccessTools.Method(typeof(EditorLogic), "saveShip", Type.EmptyTypes).Invoke(Editor, null); return null; };
            verbs["craftnew"] = _ => { AccessTools.Method(typeof(EditorLogic), "OnNewShipConfirm").Invoke(Editor, null); return null; };
            verbs["craftundo"] = _ => { AccessTools.Method(typeof(EditorLogic), "RestoreState").Invoke(Editor, new object[] { -1 }); return null; };
            verbs["craftfails"] = _ => { _nextLoadFails = true; return null; };
            verbs["partroot"] = NewRoot;
            verbs["craftlaunch"] = _ => Launch();
            verbs["closerecovery"] = _ => CloseRecovery();
            verbs["partslocked"] = a => a.Where(p => !IsInPartList(p)).ToList();
            verbs["partnew"] = NewPart;
            verbs["partput"] = Put;
            verbs["partpick"] = Pick;
            verbs["partdelete"] = _ => { Editor.DestroySelectedPart(); return null; };
            verbs["partmove"] = Move;
            verbs["partstrut"] = a => { Find(a[0]).ToggleAutoStrut(); return null; };
            verbs["partfuel"] = Fuel;
            verbs["shareopen"] = _ => { Shared.Open(); return null; };
            verbs["sharejoin"] = a => { Shared.Join(Shared.Crafts.First(c => c.Players.Contains(a[0]))); return null; };
            verbs["shareleave"] = _ => { Shared.Leave(false); return null; };
        }

        private static bool IsInPartList(string part) => ResearchAndDevelopment.PartModelPurchased(PartLoader.getPartInfoByName(part));

        /// <summary>KSP asks or refuses with a dialog.</summary>
        private static object Launch()
        {
            Editor.launchVessel();
            var refusal = UnityEngine.Object.FindObjectsOfType<PopupDialog>().Select(d => d.dialogToDisplay).FirstOrDefault(d => d?.name == "TestWarning");
            if (refusal != null) throw new InvalidOperationException($"KSP does not launch: {refusal.title}: {refusal.message}");
            return null;
        }

        /// <summary>KSP shows what a recovered craft was worth, and goes on with the launch when the player closes that. Answers how many it closed.</summary>
        private static object CloseRecovery()
        {
            var open = UnityEngine.Object.FindObjectsOfType<KSP.UI.Screens.MissionRecoveryDialog>();
            foreach (var dialog in open) AccessTools.Method(typeof(KSP.UI.Screens.MissionRecoveryDialog), "dismissDialog").Invoke(dialog, null);
            return open.Length;
        }

        /// <summary>Opens a craft from the overview, as the button for a bought design does.</summary>
        private static object Load(string[] args)
        {
            AccessTools.Method(typeof(TradeClient), "EnterEditor").Invoke(null, new object[] { KSPUtil.ApplicationRootPath + "Ships/" + args[0], "VAB" });
            return null;
        }

        private static bool _nextLoadFails;

        /// <summary>KSP throws in the middle of a craft when it cannot read a value, and leaves the parts that it has made so far.</summary>
        [HarmonyPatch(typeof(ShipConstruct), nameof(ShipConstruct.LoadShip), typeof(ConfigNode))]
        private static class FailedLoad
        {
            private static void Postfix()
            {
                if (!_nextLoadFails) return;
                _nextLoadFails = false;
                throw new FormatException("The test wants this load to fail");
            }
        }

        /// <summary>What the root tool does when the player clicks the new root, and puts the craft down again</summary>
        private static object NewRoot(string[] args)
        {
            var part = Find(args[0]);
            if (!EditorReRootUtil.MakeRoot(part, EditorLogic.RootPart)) throw new InvalidOperationException($"{args[0]} cannot be the root");
            AccessTools.Field(typeof(EditorLogic), "rootPart").SetValue(Editor, part);
            Editor.SetBackup();
            return null;
        }

        private static object Craft() => new
        {
            building = Shared.IsBuilding,
            number = Shared.Number,
            look = Math.Round(Shared.LastLook * 1000),
            shared = Shared.Crafts.Select(c => new { name = c.Name, sph = c.Sph, players = c.Players, held = c.Held }).ToList(),
            state = Editor?.currentStateName,
            name = Editor?.shipNameField.text,
            parts = Editor?.ship.parts.ToDictionary(Id, p => new
            {
                parent = p.parent == null ? null : Id(p.parent),
                position = Numbers(p.transform.position),
                rotation = Numbers(p.transform.rotation.eulerAngles),
                strut = p.autoStrutMode.ToString(),
                stage = p.inverseStage,
                nodes = p.attachNodes.Where(n => n.attachedPart != null).ToDictionary(n => n.id, n => Id(n.attachedPart)),
                fuel = p.Resources.Select(r => Math.Round(r.amount, 2)).ToList(),
            }),
            root = Editor?.ship.parts.Count > 0 ? Id(Editor.ship.parts[0].localRoot) : null,
            hand = Editor == null || EditorLogic.SelectedPart == null || Editor.ship.parts.Contains(EditorLogic.SelectedPart) ? null : Id(EditorLogic.SelectedPart),
            beside = Editor == null ? 0 : Part.allParts.Count(p => p != null && p.partInfo != null && !Editor.ship.parts.Contains(p)),
            crew = ShipConstruction.ShipManifest?.GetAllCrew(false).Where(k => k != null).Select(k => k.name).ToList(),
            files = System.IO.Directory.Exists(Folder) ? System.IO.Directory.GetFiles(Folder, "*.craft").Select(System.IO.Path.GetFileNameWithoutExtension).ToList() : null,
        };

        private static string Folder => KSPUtil.ApplicationRootPath + "saves/" + HighLogic.SaveFolder + "/Ships/VAB";

        /// <summary>A part from the list, in the hand. The first one becomes the root.</summary>
        private static object NewPart(string[] args)
        {
            if (!IsInPartList(args[0])) throw new InvalidOperationException($"{args[0]} is not in the part list, because its technology is not researched");
            var isRoot = Editor.ship.parts.Count == 0;
            Editor.SpawnPart(PartLoader.getPartInfoByName(args[0]));
            return Id(isRoot ? EditorLogic.RootPart : EditorLogic.SelectedPart);
        }

        /// <summary>
        /// Puts the part in the hand on another one: parent, node of the parent, own node. Without nodes on its surface, at an angle and a height.
        /// </summary>
        private static object Put(string[] args)
        {
            var part = EditorLogic.SelectedPart;
            var parent = Find(args[0]);
            var isOnNode = !float.TryParse(args[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var angle);
            var other = isOnNode ? parent.FindAttachNode(args[1]) : null;
            var own = isOnNode ? part.FindAttachNode(args[2]) : part.srfAttachNode;
            if (own == null || isOnNode && other == null) throw new InvalidOperationException("There is no such node");
            if (other?.attachedPart != null) throw new InvalidOperationException($"{Id(other.attachedPart)} is on this node");

            part.transform.rotation = isOnNode ? parent.transform.rotation : parent.transform.rotation * Quaternion.Euler(0, angle, 0);
            part.transform.position = isOnNode
                ? parent.transform.TransformPoint(other.position) - part.transform.rotation * own.position
                : parent.transform.position + part.transform.rotation * new Vector3(0, float.Parse(args[2], CultureInfo.InvariantCulture), -0.7f);
            part.attachMode = isOnNode ? AttachModes.STACK : AttachModes.SRF_ATTACH;

            var type = AccessTools.TypeByName("Attachment");
            var attachment = Activator.CreateInstance(type);
            void Set(string field, object value) => AccessTools.Field(type, field).SetValue(attachment, value);
            Set("possible", true);
            Set("mode", part.attachMode);
            Set("potentialParent", parent);
            Set("caller", part);
            Set("callerPartNode", own);
            Set("otherPartNode", other);
            Set("position", part.transform.position);
            Set("rotation", part.transform.rotation);
            AccessTools.Field(typeof(EditorLogic), "attachment").SetValue(Editor, attachment);
            Run("on_partAttached");
            return Id(part);
        }

        private static object Pick(string[] args)
        {
            AccessTools.Field(typeof(EditorLogic), "selectedPart").SetValue(Editor, Find(args[0]));
            Run("on_partPicked");
            return Editor.currentStateName;
        }

        /// <summary>What the offset tool does when the player lets go of it</summary>
        private static object Move(string[] args)
        {
            var part = Find(args[0]);
            part.transform.position += new Vector3(Number(args[1]), Number(args[2]), Number(args[3]));
            part.attPos = part.transform.localPosition - part.attPos0;
            Editor.SetBackup();
            return null;
        }

        /// <summary>What the slider in the menu of a part does</summary>
        private static object Fuel(string[] args)
        {
            foreach (var resource in Find(args[0]).Resources) resource.amount = resource.maxAmount * Number(args[1]);
            GameEvents.onEditorShipModified.Fire(Editor.ship);
            return null;
        }

        private static void Run(string transition) => ((KerbalFSM)AccessTools.Field(typeof(EditorLogic), "fsm").GetValue(Editor))
            .RunEvent((KFSMEvent)AccessTools.Field(typeof(EditorLogic), transition).GetValue(Editor));

        private static Part Find(string id) => Editor.ship.parts.First(p => Id(p) == id);

        private static string Id(Part part) => part.partInfo.name + "_" + part.craftID;

        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        private static double[] Numbers(Vector3 v) => new[] { Math.Round(v.x, 3), Math.Round(v.y, 3), Math.Round(v.z, 3) };
    }
}
