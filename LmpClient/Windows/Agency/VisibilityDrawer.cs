using System;
using System.Linq;
using LmpClient.Base;
using LmpClient.Extensions;
using LmpClient.Systems.Agency;
using LmpCommon.Agency;
using UnityEngine;

namespace LmpClient.Windows.Agency
{
    public partial class AgencyWindow
    {
        private static Guid visibilityCraft, visibilityAgency;
        private static int visibilityMode;
        private static string visibilitySearch = "", visibilityCraftSearch = "";
        private static Vector2 visibilityScroll, visibilityCraftScroll;
        private static GUIStyle visibilityText, visibilityHeading, visibilityButton;
        private static void DrawVisibilityTab()
        {
            if (visibilityText == null)
            {
                visibilityText = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false };
                visibilityHeading = new GUIStyle(visibilityText) { fontStyle = FontStyle.Bold };
                visibilityButton = new GUIStyle(GUI.skin.button) { wordWrap = true, richText = false };
            }
            if (!VisibilityClient.Enabled) { GUILayout.Label(Text.HidingOff, visibilityText); return; }
            if (!string.IsNullOrEmpty(VisibilityClient.DiagnosticReason)) GUILayout.Label(VisibilityClient.DiagnosticReason, visibilityText);
            if (visibilityAgency != AgencySystem.Singleton.MyAgencyId) { visibilityAgency = AgencySystem.Singleton.MyAgencyId; visibilityCraft = Guid.Empty; }
            if (!VisibilityClient.Ready) { GUILayout.Label(Text.WaitingForVisibility, visibilityText); return; }
            GUILayout.Label(Text.WhoSees, visibilityHeading);
            GUILayout.Label(Text.WhoSeesMeans, visibilityText);
            if (!string.IsNullOrEmpty(VisibilityClient.LatestStatus)) GUILayout.Label(VisibilityClient.LatestStatus, visibilityText);
            visibilityMode = GUILayout.Toolbar(visibilityMode, new[] { Text.AllCraft, Text.OneCraft });
            var owner = AgencySystem.Singleton.AmIOwnerOfMine();
            if (!owner) GUILayout.Label(Text.OnlyOwnerShares, visibilityText);
            var endpoints = VisibilityClient.GetEndpointsSnapshot();
            if (visibilityMode == 1)
            {
                GUILayout.Label(Text.ChooseOneCraft, visibilityHeading);
                visibilityCraftSearch = TextInput.Field(visibilityCraftSearch, 80);
                visibilityCraftScroll = GUILayout.BeginScrollView(visibilityCraftScroll, GUILayout.Height(110));
                var found = false;
                foreach (var endpoint in endpoints.Where(e => e.OwnerAgencyId == visibilityAgency))
                {
                    var name = VisibilityCraftName(endpoint.VesselId);
                    if (name.IndexOf(visibilityCraftSearch, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    found = true;
                    if (GUILayout.Toggle(visibilityCraft == endpoint.VesselId, name, visibilityButton)) visibilityCraft = endpoint.VesselId;
                }
                if (!found) GUILayout.Label(Text.NoOwnMatch, visibilityText);
                GUILayout.EndScrollView();
                if (!endpoints.Any(e => e.VesselId == visibilityCraft && e.OwnerAgencyId == visibilityAgency)) visibilityCraft = Guid.Empty;
                if (visibilityCraft == Guid.Empty) return;
                GUILayout.Label(VisibilityCraftName(visibilityCraft), visibilityHeading);
                GUILayout.Label(Text.RulesMean, visibilityText);
            }
            GUILayout.BeginHorizontal(); GUILayout.Label(Text.FindAgency, GUILayout.Width(88)); visibilitySearch = TextInput.Field(visibilitySearch, 80); GUILayout.EndHorizontal();
            var grants = VisibilityClient.GetAgencyGrantsSnapshot();
            var overrides = VisibilityClient.GetCraftOverridesSnapshot();
            visibilityScroll = GUILayout.BeginScrollView(visibilityScroll);
            foreach (var agency in AgencySystem.Singleton.KnownAgencies.Values.Where(a => a.Id != visibilityAgency && (a.Name ?? "").IndexOf(visibilitySearch, StringComparison.OrdinalIgnoreCase) >= 0).OrderBy(a => a.Name))
            {
                var shared = grants.Any(g => g.OwnerAgencyId == visibilityAgency && g.TargetAgencyId == agency.Id);
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label(agency.Name, visibilityHeading);
                var enabled = GUI.enabled; GUI.enabled = enabled && owner;
                if (visibilityMode == 0)
                {
                    GUILayout.Label(shared ? Text.SharesWithThem : Text.OnlyWhenDetected, visibilityText);
                    if (GUILayout.Button(shared ? Text.StopSharing : Text.ShareCraft, visibilityButton)) VisibilityClient.SetAgencyShare(agency.Id, !shared);
                }
                else
                {
                    var endpoint = endpoints.First(e => e.VesselId == visibilityCraft);
                    var entry = overrides.FirstOrDefault(o => o.Source.VesselId == visibilityCraft && o.Source.OwnerAgencyId == endpoint.OwnerAgencyId && o.Source.OwnershipRevision == endpoint.OwnershipRevision && o.TargetAgencyId == agency.Id);
                    var rule = entry?.Rule ?? VisibilityOverride.Inherit;
                    var selected = GUILayout.SelectionGrid((int)rule, _visibilityRuleLabels, 3, visibilityButton);
                    if (selected != (int)rule) VisibilityClient.SetVesselShare(visibilityCraft, agency.Id, (VisibilityOverride)selected);
                    GUILayout.Label(rule == VisibilityOverride.Inherit ? shared ? Text.DefaultIsShared : Text.DefaultIsPrivate : rule == VisibilityOverride.Allow ? Text.AlwaysShared : Text.OnlyByRange, visibilityText);
                }
                GUI.enabled = enabled;
                GUILayout.EndVertical();
            }
            GUILayout.EndScrollView();
        }
        private static string VisibilityCraftName(Guid id) => FlightGlobals.Vessels?.FirstOrDefault(v => v != null && v.id == id)?.ReadableName() ?? string.Format(Text.NotLoaded, id.ToString("N").Substring(0, 8));
    }
}
