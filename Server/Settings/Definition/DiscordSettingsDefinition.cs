using LmpCommon.Xml;
using System;

namespace Server.Settings.Definition
{
    [Serializable]
    public class DiscordSettingsDefinition
    {
        [XmlComment(Value = "Messages in a Discord channel. In Discord: settings of the channel, Integrations, Webhooks, New Webhook, Copy Webhook URL. " +
                            "Paste that address here and restart the server. Keep it secret: whoever has it can write in the channel. Empty = off")]
        public string WebhookUrl { get; set; } = "";

        [XmlComment(Value = "Tell who comes and leaves")]
        public bool TellPlayers { get; set; } = true;

        [XmlComment(Value = "Tell when two players dock, about the first landing on a body and about records")]
        public bool TellMissions { get; set; } = true;

        [XmlComment(Value = "A player who is back within this time did not leave")]
        public int SecondsUntilLeft { get; set; } = 30;
    }
}
