using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.Agency;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Agency;
using LmpCommon.Enums;
using System;
using System.Globalization;
using UnityEngine;

namespace LmpClient.Windows.Agency
{
    /// <summary>Always-visible editor quote, with an optional compact summary.</summary>
    public sealed class ToolingEditorWindow : Window<ToolingEditorWindow>
    {
        private static ToolingText ToolingText => LocalizationContainer.ToolingText;
        private bool compact;
        private string confirmFingerprint;
        private double confirmCost;
        private GUIStyle text, heading, button;
        private Vector2 scroll;
        public override bool Display
        {
            get => HighLogic.LoadedSceneIsEditor && (ToolingClient.Enabled || TradeClient.Enabled) && MainSystem.NetworkState >= ClientState.Running && MainSystem.ToolbarShowGui && SettingsSystem.CurrentSettings.DisclaimerAccepted;
            set { compact = !value; }
        }
        public override void SetStyles()
        {
            WindowRect = new Rect(Mathf.Max(8, Screen.width - 360), 90, Mathf.Min(340, Screen.width - 16), 360);
            MoveRect = new Rect(0, 0, int.MaxValue, TitleHeight);
        }
        protected override void DrawGui()
        {
            if (text == null)
            {
                text = new GUIStyle(GUI.skin.label) { wordWrap = true };
                heading = new GUIStyle(text) { fontStyle = FontStyle.Bold, fontSize = 14 };
                button = new GUIStyle(GUI.skin.button) { wordWrap = true };
            }
            WindowRect.width = Mathf.Min(340, Screen.width - 16);
            WindowRect.height = Mathf.Min(compact ? (ToolingClient.EditorVoucher != null || ToolingClient.EditorStock != null ? 150 : 112) : 420, Screen.height - 32);
            WindowRect = FixWindowPos(GUILayout.Window(6812 + MainSystem.WindowOffset, WindowRect, DrawContent, ToolingText.WindowTitle,
                GUILayout.Width(WindowRect.width), GUILayout.Height(WindowRect.height)));
        }
        protected override void OnCloseButton() { compact = true; confirmFingerprint = null; }
        protected override void DrawWindowContent(int id)
        {
            GUI.DragWindow(MoveRect);
            if (TradeClient.Enabled) GUILayout.Label(TradeClient.EditorAllowanceStatus ?? ToolingText.CheckingAllowance, text);
            if (!ToolingClient.Enabled) return;
            var quote = ToolingClient.EditorQuote;
            if (!LmpClient.Harmony.AgencyTooling.Ready)
                GUILayout.Label(string.Format(ToolingText.LaunchBroken, LmpClient.Harmony.AgencyTooling.DiagnosticReason), text);
            var usesFunds = SettingsSystem.ServerSettings.GameMode == GameMode.Career;
            if (!usesFunds) GUILayout.Label(ToolingText.NoFundsCharged, text);
            if (!ToolingClient.Ready || quote == null)
            {
                GUILayout.Label(ToolingText.WaitingForPricing, text);
                GUILayout.Label(ToolingClient.LatestStatus ?? string.Empty, text);
                return;
            }
            if (!quote.Success) { GUILayout.Label(quote.Reason, text); return; }
            GUILayout.Label(string.Format(ToolingText.LaunchCosts, Money(quote.LaunchCost)), heading);
            var voucher = ToolingClient.EditorVoucher;
            if (voucher != null)
                GUILayout.Label(string.Format(ToolingText.VoucherApplies, SellerName(voucher.SellerAgencyId), Money(quote.LaunchCost)), text);
            var stock = ToolingClient.EditorStock;
            if (stock != null)
            {
                GUILayout.Label(string.Format(stock.SourceAgencyId == Guid.Empty ? ToolingText.StockApplies : ToolingText.BoughtStockApplies,
                    Math.Max(stock.Units, StockUi.Available(stock.Fingerprint)), Money(quote.LaunchCost), SellerName(stock.SourceAgencyId)), text);
            }
            if (compact)
            {
                if (GUILayout.Button(ToolingText.ShowDetails, button)) compact = false;
                return;
            }
            scroll = GUILayout.BeginScrollView(scroll);
            if (TradeClient.Ready && TradeClient.HasUnusedVoucher(quote.Fingerprint))
            {
                // Draw this pass from the value it started with; the toggle applies afterwards, so the label count never changes mid-event.
                var useVoucher = TradeClient.UseVoucher;
                var voucherToggled = GUILayout.Toggle(useVoucher, ToolingText.UseVoucher, button);
                if (!useVoucher) GUILayout.Label(ToolingText.VoucherKept, text);
                if (voucherToggled != useVoucher) TradeClient.UseVoucher = voucherToggled;
            }
            if (stock != null || StockUi.Available(quote.Fingerprint) > 0)
            {
                var useStock = ToolingClient.UseStock;
                var stockToggled = GUILayout.Toggle(useStock, ToolingText.UseStock, button);
                if (!useStock) GUILayout.Label(ToolingText.StockKept, text);
                else if (stock == null && StockUi.LotSlotsFull) GUILayout.Label(ToolingText.SlotsFullForUse, text);
                if (stockToggled != useStock) ToolingClient.UseStock = stockToggled;
            }
            GUILayout.Label(quote.AlreadyTooled ? ToolingText.IsTooled : string.Format(ToolingText.IsNotTooled, Multiplier(ToolingClient.Rates().UntooledLaunch)), text);
            CostRow(ToolingText.ScienceParts, quote.ScienceCost);
            CostRow(ToolingText.Inventory, quote.CargoCost);
            if (!quote.AlreadyTooled)
            {
                GUILayout.Space(6);
                GUILayout.Label(string.Format(ToolingText.ToolCosts, Money(quote.ToolingCost)), heading);
                GUILayout.Label(string.Format(ToolingText.LaunchAfterTooling, Money(ToolingPolicy.LaunchCost(quote.ScienceCost, quote.CargoCost, quote.NonScienceCost, true, ToolingClient.Rates()))), text);
                GUILayout.Label(ToolingText.ToolingMeans, text);
                if (quote.CoverSearchExhausted) GUILayout.Label(ToolingText.NoReuse, text);
                foreach (var match in quote.Matches)
                    GUILayout.Label(string.Format(match.CombineCost > 0 ? ToolingText.ReusesForFee : ToolingText.Reuses, match.Count, Money(match.CombineCost)), text);
                if (confirmFingerprint != null && (confirmFingerprint != quote.Fingerprint || confirmCost != quote.ToolingCost)) confirmFingerprint = null;
                if (confirmFingerprint == null)
                {
                    if (GUILayout.Button(ToolingText.BuyTooling, button)) { confirmFingerprint = quote.Fingerprint; confirmCost = quote.ToolingCost; }
                }
                else
                {
                    GUILayout.Label(usesFunds ? string.Format(ToolingText.ConfirmSpend, Money(confirmCost)) : ToolingText.ConfirmFree, text);
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button(ToolingText.Confirm, button)) { ToolingClient.PurchaseTooling(); confirmFingerprint = null; }
                    if (GUILayout.Button(ToolingText.Cancel, button)) confirmFingerprint = null;
                    GUILayout.EndHorizontal();
                }
            }
            else
            {
                confirmFingerprint = null;
                if (ToolingClient.EditorBlueprintOversizeBytes > 0)
                    GUILayout.Label(ToolingClient.BlueprintTooLargeText(ToolingClient.EditorBlueprintOversizeBytes), text);
                else if (ToolingClient.EditorBlueprintNeedsSave)
                {
                    // Disabled (not hidden) while saving, so the click never changes the control count mid-event.
                    var saving = ToolingClient.SaveBlueprintPending;
                    var enabled = GUI.enabled;
                    GUI.enabled = enabled && !saving;
                    if (GUILayout.Button(ToolingText.SaveCraft, button))
                    {
                        try { ToolingClient.SaveBlueprintToTooling(); }
                        catch (Exception) { }
                    }
                    GUI.enabled = enabled;
                    GUILayout.Label(saving ? ToolingText.SavingCraft : ToolingText.SaveCraftMeans, text);
                }
            }
            GUILayout.Space(6);
            GUILayout.Label(ToolingClient.LatestStatus ?? ToolingText.ServerConfirmsPrices, text);
            GUILayout.EndScrollView();
            if (GUILayout.Button(ToolingText.Collapse, button)) compact = true;
        }
        private static string SellerName(Guid id) => AgencySystem.Singleton.KnownAgencies.TryGetValue(id, out var agency) ? agency.Name : id.ToString("N").Substring(0, 8);
        private static string Money(double value) => string.Format(ToolingText.FundsAmount, value.ToString("N1"));
        private static string Multiplier(double value) => value.ToString("0.##", CultureInfo.InvariantCulture) + "x";
        private void CostRow(string label, double amount)
        {
            GUILayout.Label(string.Format(label, Money(amount)), text, GUILayout.Width(Mathf.Max(180, WindowRect.width - 50)));
        }
        public override void CheckWindowLock()
        {
            var point = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            if (Display && WindowRect.Contains(point))
            {
                if (!IsWindowLocked) { InputLockManager.SetControlLock(ControlTypes.ALLBUTCAMERAS, "LMP_Tooling"); IsWindowLocked = true; }
            }
            else RemoveWindowLock();
        }
        public override void RemoveWindowLock()
        {
            if (!IsWindowLocked) return;
            InputLockManager.RemoveControlLock("LMP_Tooling"); IsWindowLocked = false;
        }
    }
}
