using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.Agency;
using LmpCommon.Agency;
using System;
using System.Linq;
using UnityEngine;

namespace LmpClient.Windows.Agency
{
    public partial class AgencyWindow
    {
        private static int _tab;
        private static AgencyWindowText _labelsFrom;
        private static string[] _tabLabels, _leaderboardSortLabels, _dockPolicyLabels, _visibilityRuleLabels;
        private static string _createName = "";
        private static string _renameName = "";
        private static string _lastStatusMessage = "";
        private static Vector2 _scrollPos;
        private static Vector2 _mineContentScroll;

        // Leaderboard tab state.
        private static int _leaderboardSort; // 0=firsts 1=funds 2=science 3=vessels
        private static Vector2 _leaderboardScrollPos;

        /// <summary>
        /// Another language comes with a new object.
        /// </summary>
        private static void UpdateLabels()
        {
            if (_labelsFrom == Text) return;
            _labelsFrom = Text;
            _tabLabels = new[] { Text.Mine, Text.Browse, Text.Create, Text.Leaderboard, Text.Vessels, Text.CommNet, Text.Trade, Text.Visibility, Text.Designs };
            _leaderboardSortLabels = new[] { Text.Firsts, Text.Funds, Text.Science, Text.Vessels };
            _dockPolicyLabels = new[] { Text.DockNobody, Text.DockCoOwners, Text.DockAnyone };
            _visibilityRuleLabels = new[] { Text.Inherit, Text.Share, Text.Private };
        }

        protected override void DrawWindowContent(int windowId)
        {
            UpdateLabels();
            GUILayout.BeginVertical();
            GUI.DragWindow(MoveRect);

            DrainStatusQueue();
            DrawStatusBanner();

            _tab = GUILayout.SelectionGrid(_tab, _tabLabels, Screen.width < 620 ? 3 : 4);
            GUILayout.Space(6);

            switch (_tab)
            {
                case 0:
                    _mineContentScroll = GUILayout.BeginScrollView(_mineContentScroll);
                    DrawMineTab();
                    GUILayout.EndScrollView();
                    break;
                case 1: DrawBrowseTab(); break;
                case 2: DrawCreateTab(); break;
                case 3: DrawLeaderboardTab(); break;
                case 4: DrawVesselsTab(); break;
                case 5: DrawCommNetTab(); break;
                case 6: DrawTradeTab(); break;
                case 7: DrawVisibilityTab(); break;
                case 8: DrawDesignsTab(); break;
            }

            GUILayout.EndVertical();
        }

        private static void DrainStatusQueue()
        {
            while (AgencySystem.Singleton.PendingServerMessages.TryDequeue(out var m))
            {
                _lastStatusMessage = m;
            }
        }

        private static void DrawStatusBanner()
        {
            if (string.IsNullOrEmpty(_lastStatusMessage)) return;
            GUILayout.BeginHorizontal();
            GUILayout.Label(_lastStatusMessage);
            if (GUILayout.Button("x", GUILayout.Width(24))) _lastStatusMessage = "";
            GUILayout.EndHorizontal();
        }

        private static void DrawMineTab()
        {
            var mine = AgencySystem.Singleton.GetMyAgency();
            if (mine == null)
            {
                GUILayout.Label(Text.NoAgency);
                return;
            }

            DrawIdentityLabel(mine.Id, string.Format(Text.AgencyIs, mine.Name));
            DrawIdentityEditor(mine);
            GUILayout.Label(string.Format(Text.OwnerIs, mine.OwnerDisplayName));
            GUILayout.Label(string.Format(Text.MemberCount, mine.MemberDisplayNames?.Length ?? 0));
            GUILayout.Label(string.Format(Text.FundsAre, mine.Funds));
            GUILayout.Label(string.Format(Text.ScienceIs, mine.Science));
            GUILayout.Label(string.Format(Text.ReputationIs, mine.Reputation));
            GUILayout.Label(string.Format(Text.TechCount, mine.UnlockedTechCount));
            GUILayout.Label(mine.IsSolo ? Text.IsSolo : Text.IsNotSolo);
            DrawLaunchSitesSummary(mine.Id);

            GUILayout.Space(8);
            GUILayout.Label(Text.Members);
            _scrollPos = GUILayout.BeginScrollView(_scrollPos, GUILayout.Height(140));
            if (mine.MemberDisplayNames != null)
            {
                for (int i = 0; i < mine.MemberDisplayNames.Length; i++)
                {
                    var name = mine.MemberDisplayNames[i];
                    var uid = mine.MemberUniqueIds != null && i < mine.MemberUniqueIds.Length
                        ? mine.MemberUniqueIds[i] : "";

                    GUILayout.BeginHorizontal();
                    GUILayout.Label(name);
                    if (AgencySystem.Singleton.AmIOwnerOfMine() && uid != mine.OwnerUniqueId)
                    {
                        if (GUILayout.Button(Text.Kick, GUILayout.Width(60)))
                            AgencySystem.Singleton.MessageSender.SendKick(mine.Id, uid);
                        if (GUILayout.Button(Text.TransferOwnership, GUILayout.Width(80)))
                            AgencySystem.Singleton.MessageSender.SendTransferOwner(mine.Id, uid);
                    }
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndScrollView();

            if (AgencySystem.Singleton.AmIOwnerOfMine() && !mine.IsSolo)
            {
                GUILayout.Space(8);
                GUILayout.Label(Text.PendingRequests);
                JoinRequestInfo[] requests;
                lock (AgencySystem.Singleton.RequestsLock)
                    requests = AgencySystem.Singleton.PendingIncomingRequests
                        .Where(r => r.AgencyId == mine.Id).ToArray();

                if (requests.Length == 0)
                {
                    GUILayout.Label(Text.None);
                }
                else
                {
                    foreach (var r in requests)
                    {
                        GUILayout.BeginHorizontal();
                        GUILayout.Label(r.PlayerDisplayName);
                        if (GUILayout.Button(Text.Approve, GUILayout.Width(80)))
                            AgencySystem.Singleton.MessageSender.SendApproveJoin(mine.Id, r.PlayerUniqueId);
                        if (GUILayout.Button(Text.Reject, GUILayout.Width(80)))
                            AgencySystem.Singleton.MessageSender.SendRejectJoin(mine.Id, r.PlayerUniqueId);
                        GUILayout.EndHorizontal();
                    }
                }

                GUILayout.Space(6);
                GUILayout.Label(Text.RenameAgency);
                GUILayout.BeginHorizontal();
                _renameName = TextInput.Field(_renameName ?? string.Empty);
                if (GUILayout.Button(Text.Rename, GUILayout.Width(80)) && !string.IsNullOrWhiteSpace(_renameName))
                {
                    AgencySystem.Singleton.MessageSender.SendRename(mine.Id, _renameName.Trim());
                    _renameName = "";
                }
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(8);
            if (!mine.IsSolo)
            {
                if (GUILayout.Button(Text.Leave))
                    AgencySystem.Singleton.MessageSender.SendLeave();
            }

            DrawTransferSection(mine);
        }

        // Transfer UI state — kept at file scope so the drawer doesn't reset
        // the selection every frame.
        private static int _transferTargetIdx;
        private static string _transferAmountText = "1000";
        private static LmpCommon.Message.Types.AgencyAdminOp _unused; // ensure using directive sticks

        private static void DrawTransferSection(LmpCommon.Agency.AgencyInfo mine)
        {
            GUILayout.Space(10);
            GUILayout.Label(Text.SendResources);

            var targets = AgencySystem.Singleton.KnownAgencies.Values
                .Where(a => a.Id != mine.Id && !a.IsSolo)
                .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (targets.Length == 0)
            {
                GUILayout.Label(Text.NoOtherAgencies);
                return;
            }

            var labels = targets.Select(a => a.Name).ToArray();
            if (_transferTargetIdx >= labels.Length) _transferTargetIdx = 0;
            _transferTargetIdx = GUILayout.SelectionGrid(_transferTargetIdx, labels, System.Math.Min(labels.Length, 3));

            GUILayout.BeginHorizontal();
            GUILayout.Label(Text.Amount, GUILayout.Width(60));
            _transferAmountText = TextInput.Field(_transferAmountText ?? string.Empty, GUILayout.Width(120));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Text.SendFunds))
            {
                if (double.TryParse(_transferAmountText, out var amt) && amt > 0)
                    AgencySystem.Singleton.MessageSender.SendTransferResources(
                        mine.Id, targets[_transferTargetIdx].Id,
                        LmpCommon.Agency.ResourceKind.Funds, amt);
            }
            if (GUILayout.Button(Text.SendScience))
            {
                if (double.TryParse(_transferAmountText, out var amt) && amt > 0)
                    AgencySystem.Singleton.MessageSender.SendTransferResources(
                        mine.Id, targets[_transferTargetIdx].Id,
                        LmpCommon.Agency.ResourceKind.Science, amt);
            }
            GUILayout.EndHorizontal();
        }

        private static void DrawBrowseTab()
        {
            GUILayout.Label(Text.AllAgencies);

            _scrollPos = GUILayout.BeginScrollView(_scrollPos);

            var list = AgencySystem.Singleton.KnownAgencies.Values
                .Where(a => !a.IsSolo)
                .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (list.Length == 0)
            {
                GUILayout.Label(Text.None);
            }
            else
            {
                foreach (var a in list)
                {
                    GUILayout.BeginHorizontal();
                    DrawIdentityLabel(a.Id, string.Format(Text.AgencyWithMembers, a.Name, a.MemberUniqueIds?.Length ?? 0));
                    GUILayout.FlexibleSpace();
                    if (a.Id == AgencySystem.Singleton.MyAgencyId)
                    {
                        GUILayout.Label(Text.IsYours);
                    }
                    else
                    {
                        if (GUILayout.Button(Text.RequestToJoin, GUILayout.Width(140)))
                            AgencySystem.Singleton.MessageSender.SendJoinRequest(a.Id);
                    }
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndScrollView();
        }

        private static void DrawCreateTab()
        {
            GUILayout.Label(Text.CreateMeans);
            GUILayout.Label(Text.CreateLeaves);
            GUILayout.Space(4);
            GUILayout.Label(Text.AgencyName);
            _createName = TextInput.Field(_createName ?? string.Empty);

            GUILayout.Space(4);
            if (GUILayout.Button(Text.Create))
            {
                if (!string.IsNullOrWhiteSpace(_createName))
                {
                    AgencySystem.Singleton.MessageSender.SendCreate(_createName.Trim());
                    _createName = "";
                }
                else
                {
                    _lastStatusMessage = Text.NameIsEmpty;
                }
            }
        }

    }
}
