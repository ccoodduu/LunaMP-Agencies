using System;
using System.Globalization;
using System.Linq;
using LmpClient.Base;
using LmpClient.Extensions;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.Agency;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Agency;
using UnityEngine;
using KSP.UI.Screens;

namespace LmpClient.Windows.Agency
{
    public partial class AgencyWindow
    {
        private static TradeText TradeText => LocalizationContainer.TradeText;

        private static int tradeTab;
        private static Guid tradeBuyer, tradeVessel, tradeConfirm, tradeLoadConfirm, tradeAgency;
        private static long tradeConfirmRevision;
        private static string tradeSearch = "", tradeError, tradeDraftVesselName;
        private static string giveFunds = "0", giveScience = "0", receiveFunds = "0", receiveScience = "0";
        private static int tradeDesignSource, tradeDesignMode;
        private static string tradeStockFingerprint, tradeStockUnits = "1";
        private static ToolingManifest tradeInfoManifest, tradeDraftManifest;
        private static string tradeInfoKey, tradeInfoError;
        private static float tradeInfoRefresh;
        private static double tradeDraftPrepay, tradeDraftRate;
        private static bool tradeDraftTooled;
        private static string tradeSave, tradeBlueprintPath, tradeBlueprintLabel;
        private static CraftBrowserDialog tradeBrowser;
        private static Vector2 tradeScroll, tradeBuyerScroll, tradeVesselScroll;
        private static TradeCommand tradeDraft;
        private static GUIStyle tradeText, tradeHeading, tradeButton;

        private static void DrawTradeTab()
        {
            if (tradeText == null)
            {
                tradeText = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = false };
                tradeHeading = new GUIStyle(tradeText) { fontStyle = FontStyle.Bold };
                tradeButton = new GUIStyle(GUI.skin.button) { wordWrap = true, richText = false };
            }
            if (!TradeClient.Enabled) { GUILayout.Label(TradeText.IsOff, tradeText); return; }
            if (tradeAgency != AgencySystem.Singleton.MyAgencyId || tradeSave != HighLogic.SaveFolder)
            {
                tradeAgency = AgencySystem.Singleton.MyAgencyId;
                tradeSave = HighLogic.SaveFolder;
                tradeBuyer = tradeVessel = tradeConfirm = tradeLoadConfirm = Guid.Empty;
                tradeDraft = null; tradeError = null;
                tradeDesignSource = tradeDesignMode = 0; tradeStockFingerprint = null; tradeStockUnits = "1"; tradeBlueprintPath = tradeBlueprintLabel = null;
                tradeInfoManifest = tradeDraftManifest = null; tradeInfoKey = tradeInfoError = null;
                if (tradeBrowser != null) tradeBrowser.Dismiss();
                tradeBrowser = null;
            }
            if (!TradeClient.Ready) { GUILayout.Label(TradeText.Syncing, tradeText); return; }
            tradeTab = GUILayout.Toolbar(tradeTab, new[] { TradeText.Offers, TradeText.NewOffer, TradeText.ReceivedDesigns });
            if (!string.IsNullOrEmpty(TradeClient.LatestStatus)) GUILayout.Label(TradeClient.LatestStatus, tradeText);
            if (!string.IsNullOrEmpty(tradeError)) GUILayout.Label(tradeError, tradeText);
            tradeScroll = GUILayout.BeginScrollView(tradeScroll);
            if (tradeTab == 0) DrawTradeOffers();
            else if (tradeTab == 1) DrawNewTrade();
            else DrawReceivedTrades();
            GUILayout.EndScrollView();
        }

        private static string TradeAgencyName(Guid id) => AgencySystem.Singleton.KnownAgencies.TryGetValue(id, out var agency) ? agency.Name : id.ToString("N").Substring(0, 8);
        private static string Funds(double value) => string.Format(ToolingText.FundsAmount, value.ToString("N1", CultureInfo.CurrentCulture));
        private static void DrawTradeTerms(double funds, double science) => GUILayout.Label(string.Format(TradeText.Terms, funds.ToString("R", CultureInfo.CurrentCulture), science.ToString("R", CultureInfo.CurrentCulture)), tradeText);

        private static string NameOf(TradeOfferStatus status)
        {
            switch (status)
            {
                case TradeOfferStatus.Open: return TradeText.Open;
                case TradeOfferStatus.Accepted: return TradeText.Accepted;
                case TradeOfferStatus.Declined: return TradeText.Declined;
                case TradeOfferStatus.Cancelled: return TradeText.Cancelled;
                case TradeOfferStatus.Expired: return TradeText.Expired;
                default: return TradeText.Invalidated;
            }
        }

        private static string Question(TradeOffer offer)
        {
            var hasDesign = !string.IsNullOrEmpty(offer.DesignFingerprint);
            if (hasDesign && offer.DesignMode == TradeDesignMode.SingleLaunch) return TradeText.ConfirmExchange + " " + string.Format(TradeText.ConfirmPrepayment, Funds(offer.PrepaidLaunchFunds));
            if (hasDesign && offer.DesignMode == TradeDesignMode.Stock) return TradeText.ConfirmExchange + " " + string.Format(TradeText.ConfirmStock, offer.StockUnits);
            return TradeText.ConfirmExchange;
        }

        private static void DrawTradeOffers()
        {
            var offers = TradeClient.GetOffersSnapshot().OrderByDescending(o => o.Status == TradeOfferStatus.Open).ThenByDescending(o => o.Revision).ToArray();
            if (offers.Length == 0) GUILayout.Label(TradeText.NoOffers, tradeText);
            foreach (var offer in offers)
            {
                var incoming = offer.BuyerAgencyId == tradeAgency;
                GUILayout.BeginVertical(GUI.skin.box);
                var counterparty = incoming ? offer.SellerAgencyId : offer.BuyerAgencyId;
                GUILayout.BeginHorizontal();
                if (SettingsSystem.CurrentSettings.AgencyWindowFlags) AgencyBadge.DrawFlag(counterparty, 32, 20);
                GUILayout.Label(string.Format(incoming ? TradeText.From : TradeText.To, TradeAgencyName(counterparty), NameOf(offer.Status)), tradeHeading);
                GUILayout.EndHorizontal();
                if (offer.VesselId != Guid.Empty) GUILayout.Label(string.Format(TradeText.Craft, offer.VesselName), tradeText);
                if (!string.IsNullOrEmpty(offer.DesignFingerprint))
                {
                    if (offer.DesignMode == TradeDesignMode.SingleLaunch)
                    {
                        GUILayout.Label(string.Format(TradeText.FreeLaunchOf, offer.BlueprintName, offer.Editor), tradeText);
                        GUILayout.Label(string.Format(incoming ? TradeText.SellerPrepays : TradeText.YouPrepay, Funds(offer.PrepaidLaunchFunds)), tradeText);
                    }
                    else if (offer.DesignMode == TradeDesignMode.Stock)
                    {
                        GUILayout.Label(string.Format(TradeText.StockOf, offer.StockUnits, offer.BlueprintName, Funds(offer.StockPrepaidTotal)), tradeText);
                        GUILayout.Label(incoming ? TradeText.StockForYou : TradeText.StockFromYou, tradeText);
                    }
                    else GUILayout.Label(string.Format(TradeText.TooledDesign, offer.BlueprintName, offer.Editor), tradeText);
                }
                GUILayout.Label(TradeText.YouGive, tradeHeading);
                DrawTradeTerms(incoming ? offer.BuyerFunds : offer.SellerFunds, incoming ? offer.BuyerScience : offer.SellerScience);
                GUILayout.Label(incoming && (offer.VesselId != Guid.Empty || !string.IsNullOrEmpty(offer.DesignFingerprint)) ? TradeText.YouReceivePlus : TradeText.YouReceive, tradeHeading);
                DrawTradeTerms(incoming ? offer.SellerFunds : offer.BuyerFunds, incoming ? offer.SellerScience : offer.BuyerScience);
                if (offer.Status == TradeOfferStatus.Open)
                {
                    GUILayout.Label(string.Format(TradeText.Expires, new DateTime(offer.ExpiresUtcTicks, DateTimeKind.Utc).ToLocalTime().ToString("g")), tradeText);
                    if (AgencySystem.Singleton.AmIOwnerOfMine())
                    {
                        if (incoming)
                        {
                            var confirming = tradeConfirm == offer.OfferId && tradeConfirmRevision == offer.Revision;
                            if (confirming) GUILayout.Label(Question(offer), tradeText);
                            GUILayout.BeginHorizontal();
                            if (GUILayout.Button(confirming ? TradeText.Exchange : TradeText.Review, tradeButton))
                            {
                                if (confirming) { TradeClient.RespondOffer(offer.OfferId, offer.Revision, true); tradeConfirm = Guid.Empty; }
                                else { tradeConfirm = offer.OfferId; tradeConfirmRevision = offer.Revision; }
                            }
                            if (GUILayout.Button(confirming ? TradeText.Back : TradeText.Decline, tradeButton))
                            {
                                if (confirming) tradeConfirm = Guid.Empty;
                                else TradeClient.RespondOffer(offer.OfferId, offer.Revision, false);
                            }
                            GUILayout.EndHorizontal();
                        }
                        else if (GUILayout.Button(TradeText.Withdraw, tradeButton)) TradeClient.CancelOffer(offer.OfferId, offer.Revision);
                    }
                    else GUILayout.Label(TradeText.OwnerManages, tradeText);
                }
                GUILayout.EndVertical();
            }
        }

        private static void DrawNewTrade()
        {
            if (!AgencySystem.Singleton.AmIOwnerOfMine()) { GUILayout.Label(TradeText.OwnerCreates, tradeText); return; }
            if (tradeDraft != null)
            {
                GUILayout.Label(string.Format(TradeText.ReviewOfferTo, TradeAgencyName(tradeDraft.BuyerAgencyId)), tradeHeading);
                if (tradeDraft.VesselId != Guid.Empty) GUILayout.Label(string.Format(TradeText.TransfersCraft, tradeDraftVesselName), tradeText);
                if (tradeDraft.BlueprintData.Length > 0)
                {
                    if (tradeDraft.DesignMode == TradeDesignMode.Stock)
                        GUILayout.Label(string.Format(TradeText.GivesStock, tradeDraft.StockUnits, tradeDraft.BlueprintName), tradeText);
                    else if (tradeDraft.DesignMode == TradeDesignMode.SingleLaunch)
                    {
                        GUILayout.Label(string.Format(TradeText.GivesLaunch, tradeDraft.BlueprintName, tradeDraft.Editor), tradeText);
                        GUILayout.Label(string.Format(tradeDraftTooled ? TradeText.PrepaysTooled : TradeText.PrepaysUntooled, Funds(tradeDraftPrepay), tradeDraftRate.ToString("0.##", CultureInfo.InvariantCulture)), tradeText);
                    }
                    else GUILayout.Label(string.Format(TradeText.GivesTooling, tradeDraft.BlueprintName, tradeDraft.Editor), tradeText);
                }
                GUILayout.Label(TradeText.YouGive, tradeHeading); DrawTradeTerms(tradeDraft.SellerFunds, tradeDraft.SellerScience);
                GUILayout.Label(TradeText.YouReceive, tradeHeading); DrawTradeTerms(tradeDraft.BuyerFunds, tradeDraft.BuyerScience);
                GUILayout.Label(TradeText.NothingYet, tradeText);
                if (GUILayout.Button(TradeText.Send, tradeButton))
                {
                    TradeClient.CreateOffer(tradeDraft, tradeDraftManifest);
                    tradeDraft = null; tradeDraftManifest = null; tradeTab = 0;
                    // The Designs tab's Sell preselection is spent; a later offer must not inherit it.
                    tradeStockFingerprint = null; tradeStockUnits = "1";
                }
                if (GUILayout.Button(TradeText.BackToEdit, tradeButton)) tradeDraft = null;
                return;
            }
            GUILayout.Label(TradeText.ChooseBuyer, tradeHeading);
            tradeSearch = TextInput.Field(tradeSearch, 80);
            tradeBuyerScroll = GUILayout.BeginScrollView(tradeBuyerScroll, GUILayout.Height(90));
            foreach (var agency in AgencySystem.Singleton.KnownAgencies.Values.Where(a => a.Id != tradeAgency && (a.Name ?? "").IndexOf(tradeSearch, StringComparison.OrdinalIgnoreCase) >= 0).OrderBy(a => a.Name))
            {
                GUILayout.BeginHorizontal();
                if (SettingsSystem.CurrentSettings.AgencyWindowFlags) AgencyBadge.DrawFlag(agency.Id, 32, 20, true, tradeButton);
                if (GUILayout.Toggle(tradeBuyer == agency.Id, agency.Name, tradeButton)) tradeBuyer = agency.Id;
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.Label(TradeText.ChooseItems, tradeHeading);
            if (GUILayout.Toggle(tradeVessel == Guid.Empty, TradeText.NoCraft, tradeButton)) tradeVessel = Guid.Empty;
            tradeVesselScroll = GUILayout.BeginScrollView(tradeVesselScroll, GUILayout.Height(80));
            if (FlightGlobals.Vessels != null)
                foreach (var vessel in FlightGlobals.Vessels.Where(v => v != null && AgencySystem.Singleton.GetVesselAgency(v.id) == tradeAgency).OrderBy(v => v.ReadableName()))
                    if (GUILayout.Toggle(tradeVessel == vessel.id, vessel.ReadableName(), tradeButton)) tradeVessel = vessel.id;
            GUILayout.EndScrollView();
            GUILayout.Label(TradeText.Design, tradeHeading);
            if (!ToolingClient.Enabled)
            {
                tradeDesignSource = 0;
                GUILayout.Label(TradeText.NeedsTooling, tradeText);
            }
            else
            {
                // Choosing another source drops the Designs tab's Sell preselection (it named a specific craft's design).
                if (GUILayout.Toggle(tradeDesignSource == 0, TradeText.NoDesign, tradeButton) && tradeDesignSource != 0) { tradeDesignSource = 0; tradeStockFingerprint = null; }
                if (HighLogic.LoadedSceneIsEditor)
                {
                    if (GUILayout.Toggle(tradeDesignSource == 1, TradeText.EditorCraft, tradeButton) && tradeDesignSource != 1) { tradeDesignSource = 1; tradeStockFingerprint = null; }
                }
                else if (tradeDesignSource == 1) tradeDesignSource = 0;
                if (GUILayout.Toggle(tradeDesignSource == 2, TradeText.SavedCraft, tradeButton)) tradeDesignSource = 2;
                if (tradeDesignSource == 2)
                {
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button(TradeText.ChooseVab, tradeButton)) BrowseTradeBlueprint(EditorFacility.VAB);
                    if (GUILayout.Button(TradeText.ChooseSph, tradeButton)) BrowseTradeBlueprint(EditorFacility.SPH);
                    GUILayout.EndHorizontal();
                    GUILayout.Label(tradeBlueprintLabel ?? TradeText.ChooseFromLibrary, tradeText);
                }
                RefreshTradeDesignInfo();
                if (tradeDesignSource != 0) DrawTradeDesignMode();
            }
            GUILayout.Label(TradeText.SetBothSides, tradeHeading);
            GUILayout.Label(TradeText.YouGive, tradeText); AmountInputs(ref giveFunds, ref giveScience);
            GUILayout.Label(TradeText.TheyGive, tradeText); AmountInputs(ref receiveFunds, ref receiveScience);
            var enabled = GUI.enabled; GUI.enabled = enabled && tradeBuyer != Guid.Empty;
            if (GUILayout.Button(TradeText.ReviewOffer, tradeButton))
            {
                try
                {
                    ToolingManifest manifest = null;
                    var draft = tradeDesignSource == 1 ? TradeClient.CaptureCurrentDesign(out manifest) : tradeDesignSource == 2 ? TradeClient.CaptureBlueprint(tradeBlueprintPath, out manifest) : new TradeCommand();
                    if (tradeDesignSource != 0)
                    {
                        draft.DesignMode = (TradeDesignMode)tradeDesignMode;
                        if (draft.DesignMode == TradeDesignMode.ToolingAndDesign && !ToolingClient.HasTooling(draft.DesignFingerprint)) throw new InvalidOperationException(TradeText.ToolFirst);
                        if (draft.DesignMode == TradeDesignMode.Stock)
                        {
                            if (!string.IsNullOrEmpty(tradeStockFingerprint) && draft.DesignFingerprint != tradeStockFingerprint) throw new InvalidOperationException(TradeText.WrongDesign);
                            var available = StockUi.Available(draft.DesignFingerprint);
                            if (available < 1) throw new InvalidOperationException(TradeText.NoStock);
                            draft.StockUnits = StockUi.ParseUnits(tradeStockUnits, available);
                        }
                        tradeDraftPrepay = TradeClient.EstimatePrepay(manifest, out tradeDraftRate, out tradeDraftTooled);
                    }
                    tradeDraftManifest = manifest;
                    draft.BuyerAgencyId = tradeBuyer; draft.VesselId = tradeVessel;
                    draft.SellerFunds = ParseTradeAmount(giveFunds); draft.SellerScience = ParseTradeAmount(giveScience);
                    draft.BuyerFunds = ParseTradeAmount(receiveFunds); draft.BuyerScience = ParseTradeAmount(receiveScience);
                    tradeDraftVesselName = FlightGlobals.Vessels?.FirstOrDefault(v => v != null && v.id == tradeVessel)?.ReadableName() ?? tradeVessel.ToString();
                    tradeDraft = draft; tradeError = null;
                }
                catch (Exception e) { tradeError = e.Message; }
            }
            GUI.enabled = enabled;
        }

        private static void RefreshTradeDesignInfo()
        {
            if (tradeDesignSource == 0) { tradeInfoManifest = null; tradeInfoError = null; tradeInfoKey = null; return; }
            var key = tradeDesignSource == 1 ? "editor" : tradeBlueprintPath ?? "";
            // The editor craft is re-read about once a second; a saved craft only when the choice changes.
            if (key == tradeInfoKey && (tradeDesignSource == 2 || Time.realtimeSinceStartup < tradeInfoRefresh)) return;
            tradeInfoKey = key; tradeInfoRefresh = Time.realtimeSinceStartup + 1f;
            try
            {
                if (tradeDesignSource == 2 && string.IsNullOrEmpty(tradeBlueprintPath)) { tradeInfoManifest = null; tradeInfoError = TradeText.ChooseCraftFirst; return; }
                ToolingManifest manifest;
                if (tradeDesignSource == 1) TradeClient.CaptureCurrentDesign(out manifest); else TradeClient.CaptureBlueprint(tradeBlueprintPath, out manifest);
                tradeInfoManifest = manifest; tradeInfoError = null;
            }
            catch (Exception e) { tradeInfoManifest = null; tradeInfoError = e.Message; }
        }

        private static void DrawTradeDesignMode()
        {
            GUILayout.Label(TradeText.BuyerGets, tradeHeading);
            if (tradeInfoManifest == null) { GUILayout.Label(tradeInfoError ?? TradeText.ChooseCraftFirst, tradeText); return; }
            var tooled = ToolingClient.HasTooling(ToolingPolicy.Fingerprint(tradeInfoManifest));
            var prepay = TradeClient.EstimatePrepay(tradeInfoManifest, out var rate, out _);
            var stockAvailable = StockUi.Available(ToolingPolicy.Fingerprint(tradeInfoManifest));
            // Stock ran out while Sell stock was selected: fall back to the one-launch sale, never to selling tooling.
            if (tradeDesignMode == (int)TradeDesignMode.Stock && stockAvailable <= 0) tradeDesignMode = (int)TradeDesignMode.SingleLaunch;
            if (!tooled && tradeDesignMode == (int)TradeDesignMode.ToolingAndDesign) tradeDesignMode = (int)TradeDesignMode.SingleLaunch;
            // Draw this pass from the mode it started with and apply a new choice afterwards, so the Units row never appears mid-event.
            var mode = tradeDesignMode;
            var picked = mode;
            var enabled = GUI.enabled;
            GUI.enabled = enabled && tooled;
            if (GUILayout.Toggle(mode == (int)TradeDesignMode.ToolingAndDesign, TradeText.SellTooling, tradeButton)) picked = (int)TradeDesignMode.ToolingAndDesign;
            GUI.enabled = enabled;
            if (!tooled) GUILayout.Label(TradeText.ToolToSell, tradeText);
            if (GUILayout.Toggle(mode == (int)TradeDesignMode.SingleLaunch, string.Format(tooled ? TradeText.SellLaunchTooled : TradeText.SellLaunchUntooled, Funds(prepay), rate.ToString("0.##", CultureInfo.InvariantCulture)), tradeButton) && mode != (int)TradeDesignMode.SingleLaunch) picked = (int)TradeDesignMode.SingleLaunch;
            GUI.enabled = enabled && stockAvailable > 0;
            var stockLabel = string.Format(stockAvailable <= 0 ? TradeText.SellNoStock : mode == (int)TradeDesignMode.Stock ? TradeText.SellStock : TradeText.SellStockUpTo,
                StockUi.ParseUnits(tradeStockUnits, stockAvailable), stockAvailable);
            if (GUILayout.Toggle(mode == (int)TradeDesignMode.Stock, stockLabel, tradeButton) && mode != (int)TradeDesignMode.Stock) picked = (int)TradeDesignMode.Stock;
            GUI.enabled = enabled;
            if (stockAvailable <= 0) GUILayout.Label(TradeText.BuildFirst, tradeText);
            else if (mode == (int)TradeDesignMode.Stock)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(TradeText.Units, GUILayout.Width(48));
                tradeStockUnits = TextInput.Field(tradeStockUnits ?? "1", 4, GUILayout.Width(56));
                StockUi.Digits(tradeStockUnits, out tradeStockUnits);
                GUILayout.Label(string.Format(TradeText.OfAvailable, stockAvailable), GUILayout.Width(60));
                GUILayout.EndHorizontal();
                if (StockUi.LotSlotsFull) GUILayout.Label(StockUi.SlotsFullSellText, tradeText);
            }
            tradeDesignMode = picked;
        }

        private static void BrowseTradeBlueprint(EditorFacility facility)
        {
            if (tradeBrowser != null) return;
            var selectedAgency = tradeAgency;
            var selectedSave = tradeSave;
            try
            {
                tradeBrowser = CraftBrowserDialog.Spawn(facility, selectedSave,
                    (CraftBrowserDialog.SelectFileCallback)((path, loadType) =>
                    {
                        tradeBrowser = null;
                        if (!TradeClient.Ready || selectedAgency != AgencySystem.Singleton.MyAgencyId || selectedSave != HighLogic.SaveFolder) return;
                        try
                        {
                            var design = TradeClient.CaptureBlueprint(path, out _);
                            // A craft of another design replaces the Designs tab's Sell preselection instead of failing at review.
                            if (tradeStockFingerprint != null && design.DesignFingerprint != tradeStockFingerprint) tradeStockFingerprint = null;
                            tradeBlueprintPath = path;
                            tradeBlueprintLabel = design.BlueprintName + " (" + design.Editor + ")";
                            tradeDesignSource = 2;
                            tradeError = null;
                        }
                        catch (Exception e) { tradeError = e.Message; }
                    }), () => { tradeBrowser = null; }, false);
            }
            catch (Exception e) { tradeBrowser = null; tradeError = string.Format(TradeText.LibraryNotOpened, e.Message); }
        }

        private static void AmountInputs(ref string funds, ref string science)
        {
            GUILayout.BeginHorizontal(); GUILayout.Label(TradeText.Funds, GUILayout.Width(48)); funds = TextInput.Field(funds, 20);
            GUILayout.Label(TradeText.Science, GUILayout.Width(58)); science = TextInput.Field(science, 20); GUILayout.EndHorizontal();
        }
        private static double ParseTradeAmount(string text)
        {
            if (!double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) || !ToolingPolicy.FiniteNonNegative(value))
                throw new ArgumentException(TradeText.WrongAmount);
            return value;
        }
        private static void DrawReceivedTrades()
        {
            var designs = TradeClient.GetReceivedDesignsSnapshot();
            if (designs.Count == 0) GUILayout.Label(TradeText.NothingReceived, tradeText);
            foreach (var design in designs)
            {
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label(design.Name, tradeHeading);
                GUILayout.BeginHorizontal();
                if (SettingsSystem.CurrentSettings.AgencyWindowFlags) AgencyBadge.DrawFlag(design.SellerAgencyId, 32, 20);
                GUILayout.Label(string.Format(TradeText.From, TradeAgencyName(design.SellerAgencyId), design.Editor), tradeText);
                GUILayout.EndHorizontal();
                if (design.Kind == TradeEntitlementKind.SingleLaunch)
                    GUILayout.Label(string.Format(design.Redeemed ? TradeText.FreeLaunchUsed : design.Reserved ? TradeText.FreeLaunchReserved : TradeText.FreeLaunchAvailable, Funds(design.PrepaidFunds)), tradeText);
                else if (design.Kind == TradeEntitlementKind.StockDesign)
                    GUILayout.Label(string.Format(design.StockUnits > StockUi.Available(design.Fingerprint) ? TradeText.StockHeld : TradeText.StockAvailable, StockUi.Available(design.Fingerprint), design.StockUnits), tradeText);
                else if (design.VesselId == Guid.Empty && !string.IsNullOrEmpty(design.LocalPath)) GUILayout.Label(TradeText.Unlimited, tradeText);
                GUILayout.Label(design.DeliveryStatus, tradeText);
                if (!string.IsNullOrEmpty(design.LocalPath))
                {
                    var confirming = tradeLoadConfirm == design.Id;
                    if (confirming) GUILayout.Label(TradeText.LoadingReplaces, tradeText);
                    if (GUILayout.Button(confirming ? TradeText.ReplaceAndLoad : TradeText.LoadInEditor, tradeButton))
                    {
                        if (confirming) { TradeClient.LoadDesign(design.Id, true); tradeLoadConfirm = Guid.Empty; }
                        else tradeLoadConfirm = design.Id;
                    }
                    if (confirming && GUILayout.Button(TradeText.Cancel, tradeButton)) tradeLoadConfirm = Guid.Empty;
                }
                GUILayout.EndVertical();
            }
        }
    }
}
