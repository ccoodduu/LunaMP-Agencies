using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Enums;
using UnityEngine;

namespace LmpClient.Windows.Options
{
    public partial class OptionsWindow : Window<OptionsWindow>
    {
        #region Fields

        private const float WindowHeight = 480;
        private const float WindowWidth = 390;
        private const float UniverseConverterWindowHeight = 300;
        private const float UniverseConverterWindowWidth = 200;

        private static Color _tempColor = new Color(1f, 1f, 1f, 1f);

        private static GUIStyle _tempColorLabelStyle;
        private static bool _showGeneralSettings;
        private static bool _showBadNetworkSimulationSettings;
        private static bool _showAdvancedNetworkSettings;
        private static bool _showClockOffsetSettings;
        private static bool _infiniteTimeout;

        private static Rect _universeConverterWindowRect;
        private static GUILayoutOption[] _universeConverterLayoutOptions;

        private static bool _displayUniverseConverterDialog;

        private static bool _display;
        public override bool Display
        {
            get => base.Display && _display;
            set
            {
                if (!_display && value)
                {
                    _tempColor = SettingsSystem.CurrentSettings.PlayerColor;
                }

                base.Display = _display = value;
            }
        }

        #endregion

        private readonly GUILayoutOption[] _smallOption = { GUILayout.Width(20), GUILayout.ExpandWidth(false) };

        protected override void DrawGui()
        {
            WindowRect = FixWindowPos(GUILayout.Window(6711 + MainSystem.WindowOffset, WindowRect, DrawContent,
                LocalizationContainer.OptionsWindowText.Title, LayoutOptions));

            if (_displayUniverseConverterDialog)
            {
                _universeConverterWindowRect = FixWindowPos(GUILayout.Window(6712 + MainSystem.WindowOffset,
                    _universeConverterWindowRect, DrawUniverseConverterDialog, LocalizationContainer.OptionsWindowText.GenerateUniverse, _universeConverterLayoutOptions));
            }
        }

        public override void SetStyles()
        {
            WindowRect = new Rect(Ui.Width / 2f - WindowWidth / 2f, Ui.Height / 2f - WindowHeight / 2f, WindowWidth, WindowHeight);
            _universeConverterWindowRect = new Rect(Ui.Width * 0.025f, Ui.Height * 0.025f, WindowWidth, WindowHeight);

            MoveRect = new Rect(0, 0, int.MaxValue, TitleHeight);

            LayoutOptions = new[] { GUILayout.Width(WindowWidth), GUILayout.Height(WindowHeight) };

            _universeConverterLayoutOptions = new GUILayoutOption[4];
            _universeConverterLayoutOptions[0] = GUILayout.Width(UniverseConverterWindowWidth);
            _universeConverterLayoutOptions[1] = GUILayout.Height(UniverseConverterWindowHeight);
            _universeConverterLayoutOptions[2] = GUILayout.ExpandWidth(true);
            _universeConverterLayoutOptions[3] = GUILayout.ExpandHeight(true);

            _tempColor = new Color();
            _tempColorLabelStyle = new GUIStyle(GUI.skin.label);
        }

    }
}
