using LmpCommon.Message.Data.Voice;
using LmpCommon.Message.Server;
using LmpCommon.Voice;
using Server.Client;
using Server.Context;
using Server.Server;
using Server.Settings.Structures;
using System.Collections.Generic;
using System.Linq;

namespace Server.System
{
    /// <summary>
    /// Passes on what the players say, without looking into it, writing it down or keeping it. See docs/design/voice.md
    /// </summary>
    public static class VoiceSystem
    {
        public static void SetState(ClientStructure client, VoiceStateMsgData state)
        {
            client.HasVoice = state.TakesPart && GeneralSettings.SettingsStore.Voice;
            client.VoiceOnlyInAgency = state.OnlyMyAgency;
        }

        public static void PassOn(ClientStructure client, VoiceSoundMsgData sound)
        {
            if (sound.Frames.Length == 0 || !client.HasVoice) return;
            if (!client.VoiceAllowance.TryTake(sound.Bytes, ServerContext.ServerClock.Elapsed.TotalSeconds)) return;

            sound.PlayerName = client.PlayerName;
            foreach (var listener in ListenersOf(client, ServerContext.Clients.Values)) MessageQueuer.SendToClient<VoiceSrvMsg>(listener, sound);
        }

        public static IEnumerable<ClientStructure> ListenersOf(ClientStructure speaker, IEnumerable<ClientStructure> clients) =>
            clients.Where(c => c != speaker && c.Authenticated && c.HasVoice &&
                               (c.AgencyId == speaker.AgencyId || !c.VoiceOnlyInAgency && !speaker.VoiceOnlyInAgency));
    }
}
