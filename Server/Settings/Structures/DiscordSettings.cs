using Server.Settings.Base;
using Server.Settings.Definition;

namespace Server.Settings.Structures
{
    public class DiscordSettings : SettingsBase<DiscordSettingsDefinition>
    {
        protected override string Filename => "DiscordSettings.xml";
    }
}
