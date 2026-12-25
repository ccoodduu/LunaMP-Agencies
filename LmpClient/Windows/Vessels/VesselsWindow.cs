using LmpClient.Base;
using LmpClient.Windows.Vessels.Structures;
using LmpCommon.Enums;
using LmpCommon.Time;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Windows.Vessels
{
    public partial class VesselsWindow : Window<VesselsWindow>
    {
        #region Fields & properties

        private static bool _display;
        public override bool Display
        {
            get => base.Display && _display && MainSystem.NetworkState >= ClientState.Running && HighLogic.LoadedScene >= GameScenes.SPACECENTER;
            set => base.Display = _display = value;
        }

        private const float WindowHeight = 500;
        private const float WindowWidth = 600;

        private DateTime _lastUpdateTime = DateTime.MinValue;

        private static VesselDisplay _activeVesselDisplayStore;

        private static readonly Dictionary<Guid, VesselDisplay> VesselDisplayStore = new Dictionary<Guid, VesselDisplay>();

        private static bool _fastUpdate = false;

        private const int SlowUpdateInterval = 1000;
        private const int FastUpdateInterval = 50;

        #endregion

        public override void Update()
        {
            base.Update();
            if (Display && TimeUtil.IsInInterval(ref _lastUpdateTime, _fastUpdate ? FastUpdateInterval : SlowUpdateInterval))
            {
                if (FlightGlobals.ActiveVessel && LmpClient.Systems.Agency.VisibilityClient.CanSee(FlightGlobals.ActiveVessel))
                {
                    if (_activeVesselDisplayStore == null)
                        _activeVesselDisplayStore = new VesselDisplay(FlightGlobals.ActiveVessel.id);

                    _activeVesselDisplayStore.Update(FlightGlobals.ActiveVessel);
                }
                else
                {
                    _activeVesselDisplayStore = null;
                }

                var keysToRemove = VesselDisplayStore.Keys.Except(FlightGlobals.Vessels.Select(v => v.id)).ToList();
                for (var i = 0; i < FlightGlobals.Vessels.Count; i++)
                {
                    var vessel = FlightGlobals.Vessels[i];
                    if (FlightGlobals.ActiveVessel == vessel || !LmpClient.Systems.Agency.VisibilityClient.CanSee(vessel) || !VesselFilter.MatchesFilters(vessel))
                    {
                        keysToRemove.Add(vessel.id);
                        continue;
                    }

                    if (!VesselDisplayStore.ContainsKey(vessel.id))
                    {
                        VesselDisplayStore.Add(vessel.id, new VesselDisplay(vessel.id));
                    }

                    VesselDisplayStore[vessel.id].Update(vessel);
                }

                foreach (var key in keysToRemove)
                    VesselDisplayStore.Remove(key);
            }
        }

        protected override void DrawGui()
        {
            GUI.skin = DefaultSkin;
            WindowRect = FixWindowPos(GUILayout.Window(6725 + MainSystem.WindowOffset, WindowRect, DrawContent, "Vessels", Skin.window, LayoutOptions));
        }

        public override void SetStyles()
        {
            WindowRect = new Rect(Ui.Width - (WindowWidth + 50), Ui.Height / 2f - WindowHeight / 2f, WindowWidth, WindowHeight);
            MoveRect = new Rect(0, 0, int.MaxValue, TitleHeight);

            LayoutOptions = new GUILayoutOption[4];
            LayoutOptions[0] = GUILayout.MinWidth(WindowWidth);
            LayoutOptions[1] = GUILayout.MaxWidth(WindowWidth);
            LayoutOptions[2] = GUILayout.MinHeight(WindowHeight);
            LayoutOptions[3] = GUILayout.MaxHeight(WindowHeight);

            TextAreaOptions = new GUILayoutOption[1];
            TextAreaOptions[0] = GUILayout.ExpandWidth(true);

            VesselBaseDisplay.SetStyles();
        }

    }
}
