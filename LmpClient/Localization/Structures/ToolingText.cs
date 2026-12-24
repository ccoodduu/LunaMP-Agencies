namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// {0} is a price, a design, a craft or a number of units.
    /// </summary>
    public class ToolingText
    {
        public string WindowTitle { get; set; } = "Agency design";
        public string CheckingAllowance { get; set; } = "Checking purchased-design allowance...";
        public string LaunchBroken { get; set; } = "Launch hooks unavailable: {0}";
        public string NoFundsCharged { get; set; } = "No funds are charged in this game mode.";
        public string WaitingForPricing { get; set; } = "Waiting for agency pricing…";
        public string LaunchCosts { get; set; } = "Launch  {0}";
        public string VoucherApplies { get; set; } = "One free launch from {0} applies: you pay {1} (inventory/extra only).";
        public string StockApplies { get; set; } = "Using 1 of {0} stock (built by you): you pay {1} (inventory/extra only).";
        public string BoughtStockApplies { get; set; } = "Using 1 of {0} stock (bought from {2}): you pay {1} (inventory/extra only).";
        public string ShowDetails { get; set; } = "Show tooling details";
        public string UseVoucher { get; set; } = "Use free launch voucher";
        public string VoucherKept { get; set; } = "The voucher stays unspent. This launch is charged the normal price.";
        public string UseStock { get; set; } = "Use stock";
        public string StockKept { get; set; } = "Stock stays unspent; this launch is charged the normal price.";
        public string SlotsFullForUse { get; set; } = "Lot slots are full, so only a 1-unit lot can be used. Launch or sell stock to free a slot.";
        public string IsTooled { get; set; } = "This exact design is tooled for your agency.";
        public string IsNotTooled { get; set; } = "This design is not tooled. Launching it as is costs {0} its part price (science parts and inventory stay 1x), or you can purchase tooling once.";
        public string ScienceParts { get; set; } = "Science parts · full price  {0}";
        public string Inventory { get; set; } = "Inventory · full price  {0}";
        public string ToolCosts { get; set; } = "Tool this design  {0}";
        public string LaunchAfterTooling { get; set; } = "Launch after tooling  {0}";
        public string ToolingMeans { get; set; } = "Tooling discounts future launches of this exact part list. Layout changes are fine; changing parts needs new tooling.";
        public string NoReuse { get; set; } = "Tooling priced without reuse (craft too complex to match saved designs).";
        public string Reuses { get; set; } = "{0} × existing subassembly";
        public string ReusesForFee { get; set; } = "{0} × existing subassembly · combine fee {1}";
        public string BuyTooling { get; set; } = "Purchase tooling…";
        public string ConfirmSpend { get; set; } = "Spend {0} from agency funds?";
        public string ConfirmFree { get; set; } = "Register this tooling for your agency at no charge?";
        public string Confirm { get; set; } = "Confirm";
        public string Cancel { get; set; } = "Cancel";
        public string SaveCraft { get; set; } = "Save craft to tooling (free)";
        public string SavingCraft { get; set; } = "Saving craft to tooling…";
        public string SaveCraftMeans { get; set; } = "Saves this craft with your tooling so the Designs tab can load it.";
        public string ServerConfirmsPrices { get; set; } = "Prices are confirmed by the server before launch.";
        public string Collapse { get; set; } = "Collapse";
        public string FundsAmount { get; set; } = "{0} funds";

        public string SlotsFullForSale { get; set; } = "Lot slots are full: the server may refuse a new offer. Sell a whole lot or launch stock to free a slot.";
        public string IsOff { get; set; } = "Tooling is off on this server.";
        public string Syncing { get; set; } = "Syncing tooled designs…";
        public string Search { get; set; } = "Search";
        public string SortedByStock { get; set; } = "Stock ▼";
        public string SortedByName { get; set; } = "Name ▲";
        public string Showing { get; set; } = "Showing {0} of {1} designs";
        public string ShowingBought { get; set; } = "Showing {0} of {1} designs · {2} of {3} bought stock";
        public string NoDesigns { get; set; } = "No tooled designs yet. Tool a design in the editor, then build stock of it here.";
        public string NoMatch { get; set; } = "No designs match \"{0}\".";
        public string BoughtStock { get; set; } = "Bought stock";
        public string PartsOf { get; set; } = "{0} parts: {1}";
        public string StockIs { get; set; } = "Stock: {0} available";
        public string StockIsOffered { get; set; } = "Stock: {0} available · {1} offered";
        public string BoughtFrom { get; set; } = "{0} · bought from {1}";
        public string Quantity { get; set; } = "Quantity";
        public string WaitingForPrice { get; set; } = "Waiting for pricing…";
        public string Price { get; set; } = "{0} × {1} each = {2} ({3}% volume discount; a tooled launch is {4} each)";
        public string FreeUnits { get; set; } = "{0} units, no funds charged in this game mode.";
        public string FullDiscount { get; set; } = "Build {0}+ for {1}% off";
        public string NotEnoughFunds { get; set; } = "Not enough funds.";
        public string StockLimit { get; set; } = "Stock limit is {0} units per design.";
        public string Building { get; set; } = "Building…";
        public string OtherBuild { get; set; } = "Another stock build is in progress.";
        public string ConfirmPaidBuild { get; set; } = "Spend {0} to build {1}? Stock is paid now and cannot be refunded.";
        public string ConfirmFreeBuild { get; set; } = "Build {0} units at no charge?";
        public string ConfirmBuild { get; set; } = "Confirm build";
        public string Build { get; set; } = "Build…";
        public string NotBuilt { get; set; } = "Could not build: {0}";
        public string ReplaceCraft { get; set; } = "Replace current editor craft? Unsaved changes are lost.";
        public string Replace { get; set; } = "Replace";
        public string Load { get; set; } = "Load";
        public string LoadIn { get; set; } = "Load ({0})";
        public string SaveCraftFirst { get; set; } = "Open this craft in the editor and press Save craft to tooling (free).";
        public string OtherIsLoading { get; set; } = "Another design is still loading.";
        public string GoToSpaceCenter { get; set; } = "Return to the Space Center to load a design.";
        public string NotLoadedBecause { get; set; } = "Could not load: {0}";
        public string OwnerSells { get; set; } = "Your agency owner sells stock.";
        public string Sell { get; set; } = "Sell…";
        public string LoadingReplaces { get; set; } = "Loading replaces the current editor craft. Save any changes you want to keep first.";
        public string ReplaceAndLoad { get; set; } = "Replace and load design";
        public string LoadInEditor { get; set; } = "Load in editor";
        public string LockedPartsRemoved { get; set; } = "Turn on Use stock (or research the parts) before loading: locked parts are removed on load.";
        public string FileIsMissing { get; set; } = "Craft file missing from your library.";
        public string Loaded { get; set; } = "Loaded {0}.";
        public string NotLoaded { get; set; } = "Could not load the design.";

        public string WaitingForSession { get; set; } = "Waiting for economy session.";
        public string QuoteChanged { get; set; } = "Craft changed or tooling is still syncing. Review the updated quote.";
        public string Buying { get; set; } = "Purchasing tooling...";
        public string BuyingWithoutCraft { get; set; } = "Purchasing tooling without the saved craft. {0}";
        public string CraftTooLarge { get; set; } = "This craft is {0} KB; saved crafts are limited to {1} KB, so it cannot be saved to tooling.";
        public string SyncingDesigns { get; set; } = "Syncing tooled designs...";
        public string WaitingForEconomy { get; set; } = "Waiting for agency economy.";
        public string BuildInProgress { get; set; } = "A stock build is already in progress.";
        public string PriceChanged { get; set; } = "Price changed; review the new quote.";
        public string BuildingUnits { get; set; } = "Building {0} stock...";
        public string ToolFirst { get; set; } = "Tool this design first; saving the craft is free once it is tooled.";
        public string AlreadySaving { get; set; } = "The craft is already being saved to tooling.";
        public string NotCaptured { get; set; } = "The craft could not be captured; check that its parts match the tooled design.";
        public string SavingToTooling { get; set; } = "Saving craft to tooling...";
        public string Fetching { get; set; } = "Fetching saved craft...";
        public string NotAvailable { get; set; } = "Saved craft unavailable.";
        public string NotValid { get; set; } = "Saved craft failed validation.";
        public string NotValidBecause { get; set; } = "Saved craft failed validation: {0}";
        public string MissingParts { get; set; } = "Missing parts: {0} (install the mods or re-save the craft).";
        public string MoreMissingParts { get; set; } = "Missing parts: {0} and {1} more (install the mods or re-save the craft).";
        public string LoadingCraft { get; set; } = "Loading {0}...";
        public string SomeDesign { get; set; } = "design";
        public string LoadedInto { get; set; } = "Loaded {0} ({1}).";
        public string CraftNotLoaded { get; set; } = "Could not load the saved craft: {0}";
        public string Reserving { get; set; } = "Reserving launch funds...";
        public string InvalidPartNumbers { get; set; } = "Craft part identifiers are invalid.";
        public string RevertOff { get; set; } = "Reverting is disabled by the server.";
        public string NothingToRevert { get; set; } = "This craft has no single eligible launch to revert.";
        public string CheckingRevert { get; set; } = "Checking revert eligibility...";
        public string SplitTimedOut { get; set; } = "Split confirmation timed out.";
        public string SettlementTimedOut { get; set; } = "Economy settlement timed out. Reconnect to reload authoritative state.";
        public string CraftDidNotArrive { get; set; } = "The saved craft did not arrive. Try again.";
        public string BuildNoAnswer { get; set; } = "The stock build result did not arrive. Check your stock before building again.";
        public string SaveNoAnswer { get; set; } = "Saving the craft to tooling got no answer. Try again.";
        public string RevertDone { get; set; } = "Revert completed. Reconnect to load the authoritative saved state.";
        public string UsingStock { get; set; } = "Using 1 of {0} stock.";
        public string UsingStockForPrice { get; set; } = "Using 1 of {0} stock; you pay {1} (inventory/extra only).";
        public string LaunchChanged { get; set; } = "Launch changed while awaiting confirmation.";
        public string LaunchNotRegistered { get; set; } = "Launch registration failed. Reconnect to reload authoritative state.";
        public string RecoveryNeeded { get; set; } = "Economy recovery required.";

        public string NotReadable { get; set; } = "Saved craft is unreadable.";
        public string CraftFileName { get; set; } = "Tooled craft";

        public string NoCraft { get; set; } = "No craft is loaded.";
        public string PartNotAvailable { get; set; } = "A craft part is unavailable.";
        public string NoCraftFile { get; set; } = "Craft file is unavailable.";
        public string PartIsMissing { get; set; } = "Missing part: {0}";
        public string CargoIsMissing { get; set; } = "Missing cargo: {0}";
        public string PartWithoutName { get; set; } = "Part has no name.";

        public string WaitingForLicenses { get; set; } = "Waiting for purchased design permissions.";
        public string CargoIsLocked { get; set; } = "Inventory contains an unresearched or unpurchased part.";
        public string PartsAreLocked { get; set; } = "Locked parts require the complete purchased design. Restore its part list or research the missing parts.";
    }
}
