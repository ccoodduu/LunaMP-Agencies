using LmpCommon.Message.Data.Handshake;
using LmpCommon.Message.Server;
using LmpCommon.ModFile;
using LmpCommon.ModFile.Structure;
using LmpCommon.Xml;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.Settings.Structures;
using System;
using System.IO;
using System.Linq;

namespace Server.System
{
    public class ModFileSystem
    {
        public static ModControlStructure ModControl { get; private set; }

        public static void GenerateNewModFile()
        {
            var defaultModFile = new ModControlStructure();
            defaultModFile.SetDefaultAllowedParts();
            defaultModFile.SetDefaultAllowedResources();

            FileHandler.WriteToFile(ServerContext.ModFilePath, LunaXmlSerializer.SerializeToXml(defaultModFile));
        }

        public static void LoadModFile()
        {
            try
            {
                ModControl = LunaXmlSerializer.ReadXmlFromPath<ModControlStructure>(ServerContext.ModFilePath);
            }
            catch (Exception)
            {
                LunaLog.Error("Cannot read LMPModControl file. Will load the default one. Please regenerate it");
                ModControl = new ModControlStructure();
            }
        }

        private static (ClientStructure Client, string[] Required, string[] Optional) _asked;

        /// <summary>
        /// Asks a player for the installed mods. The answer becomes the mod control of this server, see docs/design/same-mods.md
        /// </summary>
        /// <param name="required">Mods that everybody needs, whatever they do</param>
        /// <param name="optional">Mods that nobody needs</param>
        public static void AskForMods(ClientStructure client, string[] required, string[] optional)
        {
            _asked = (client, required, optional);
            MessageQueuer.SendToClient<HandshakeSrvMsg>(client, ServerContext.ServerMessageFactory.CreateNewMessageData<HandshakeModsRequestMsgData>());
        }

        public static void TakeOverMods(ClientStructure client, string text)
        {
            var (asked, required, optional) = _asked;
            if (!ReferenceEquals(client, asked)) return;
            _asked = default;

            ModControlStructure control;
            try { control = LunaXmlSerializer.ReadXmlFromPath<ModControlStructure>(ServerContext.ModFilePath); }
            catch (Exception e)
            {
                LunaLog.Error($"Nothing changed: {ServerContext.ModFilePath} cannot be read. Correct it, or delete it and restart the server. {e.Message}");
                return;
            }

            var before = LunaXmlSerializer.SerializeToXml(control);
            var mods = ModFileParser.ReadModFileFromString(text);
            var decided = ModRequirements.Decide(control, mods, required, optional);
            ModRequirements.Apply(control, mods, decided);
            var after = LunaXmlSerializer.SerializeToXml(control);

            var oldFile = ServerContext.ModFilePath + ".bak";
            if (!File.Exists(oldFile)) File.Copy(ServerContext.ModFilePath, oldFile);
            FileHandler.WriteToFile(ServerContext.ModFilePath, after);
            var isNew = after != before || !GeneralSettings.SettingsStore.ModControl;
            ModControl = control;
            new GeneralSettings().Edit(settings => settings.ModControl = true);
            GeneralSettings.SettingsStore.ModControl = true;

            string List(bool needed) => string.Join(", ", decided.Where(mod => mod.Value == needed).Select(mod => mod.Key).DefaultIfEmpty("none"));
            LunaLog.Normal($"Wrote the mods of {client.PlayerName} to {ServerContext.ModFilePath}. The file from before the first time is there too, as .bak");
            LunaLog.Normal($"  Everybody needs, in the same version: {List(true)}");
            LunaLog.Normal($"  Up to each player: {List(false)}");
            LunaLog.Normal($"  To change that: /requiremods {client.PlayerName} +mod -mod");

            var installed = ModRequirements.InstalledMods(mods);
            foreach (var mod in required.Concat(optional).Where(mod => !decided.ContainsKey(mod))) LunaLog.Warning($"{client.PlayerName} has no mod {mod}");
            foreach (var mod in decided.Where(mod => mod.Value && !installed.Contains(mod.Key)).Select(mod => mod.Key))
                LunaLog.Warning($"The file demanded {mod} before, but {client.PlayerName} does not have it. To drop it: /requiremods {client.PlayerName} -{mod}");
            foreach (var vessel in VesselStoreSystem.CurrentVessels.Values.Where(HasPartOfAnotherMod))
                LunaLog.Warning($"Nobody can load the vessel {vessel.Fields.GetSingle("name")?.Value} now, {client.PlayerName} does not have all its parts");

            if (isNew) MessageQueuer.SendConnectionEndToAll("The host changed which mods everybody needs. Join again, and you read if something is missing");
        }

        private static bool HasPartOfAnotherMod(Vessel.Classes.Vessel vessel)
            => vessel.Parts.GetAllValues().Select(part => part.Fields.GetSingle("name").Value).Except(ModControl.AllowedParts).Any();
    }
}