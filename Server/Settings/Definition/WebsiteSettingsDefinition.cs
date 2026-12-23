using LmpCommon.Xml;
using System;

namespace Server.Settings.Definition
{
    [Serializable]
    public class WebsiteSettingsDefinition
    {
        [XmlComment(Value = "A page that shows who is online, the vessels, the clock and the settings. With the AdminPassword of GeneralSettings.xml " +
                            "(at least 8 characters) the host can also send messages, kick, ban, save and stop there")]
        public bool EnableWebsite { get; set; } = false;

        [XmlComment(Value = "Who can open the page. 127.0.0.1: only programs on the computer of the server, at http://localhost:8900. " +
                            "0.0.0.0 or [::]: everybody who can reach this computer. What is typed on the page is not encrypted, so read docs/WEBSITE.md first")]
        public string ListenAddress { get; set; } = "127.0.0.1";

        [XmlComment(Value = "Only when the page has a name of its own, like my.name.example behind a web server with https. The page answers to this name, to " +
                            "localhost and to addresses, and to no other name")]
        public string PublicName { get; set; } = "";

        [XmlComment(Value = "TCP port of the page")]
        public int Port { get; set; } = 8900;

        [XmlComment(Value = "How often an open page asks for news")]
        public int RefreshIntervalMs { get; set; } = 5000;
    }
}
