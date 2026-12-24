using LmpClient.Base;
using LmpClient.Harmony;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.SettingsSys;
using LmpClient.Utilities;
using LmpCommon.Craft;
using LmpCommon.Message.Data.Editor;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.SharedEditor
{
    /// <summary>
    /// Several players build one craft: sends the own changes, and loads those of the others into KSP's editor.
    /// See docs/design/shared-editor.md
    /// </summary>
    public class SharedEditorSystem : MessageSystem<SharedEditorSystem, SharedEditorMessageSender, SharedEditorMessageHandler>
    {
        #region Fields & properties

        /// <summary>From a change to the look at the craft. A slider changes it many times a second.</summary>
        private const float AfterChange = 0.5f;

        /// <summary>KSP does not tell of every change, for example of an autostrut. Each one needs a key or a mouse button.</summary>
        private const float AfterInput = 1f;

        /// <summary>To load a craft takes as long as KSP's undo.</summary>
        private const float BetweenLoads = 2f;

        /// <summary>The modules of a loaded part start in the frames after.</summary>
        private const int FramesToSettle = 5;

        private Guid _craftId;
        private CraftSession _session;
        private bool _isJoining;
        private string _author;

        private float _lookAt = float.PositiveInfinity;
        private float _nextLoad;
        private int _settledAt;
        private string _handSent = string.Empty;

        /// <summary>All crafts that this player may join, also in the other editor, and the one it takes part in</summary>
        public IReadOnlyList<SharedCraftInfo> Crafts { get; private set; } = new SharedCraftInfo[0];

        public bool IsBuilding => _session != null;
        public int Number => _session?.Number ?? 0;

        /// <summary>How long the last look for own changes took, in seconds. The game stands still that long.</summary>
        public float LastLook { get; private set; }
        public SharedCraftInfo Current => IsBuilding ? Crafts.FirstOrDefault(c => c.Id == _craftId) : null;

        private static SharedEditorText Text => LocalizationContainer.SharedEditorText;
        private static string Me => SettingsSystem.CurrentSettings.PlayerName;

        #endregion

        #region Base overrides

        public override string SystemName { get; } = nameof(SharedEditorSystem);

        protected override void OnEnabled()
        {
            base.OnEnabled();
            GameEvents.onEditorSetBackup.Add(PlayerChangedCraft);
            GameEvents.onEditorShipModified.Add(CraftWasModified);
            GameEvents.onEditorRestart.Add(OwnCraftBegins);
            GameEvents.onEditorPodDeleted.Add(OwnCraftBegins);
            GameEvents.onGameSceneLoadRequested.Add(SceneEnds);
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, Work));
            MessageSender.SendListRequest();
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            GameEvents.onEditorSetBackup.Remove(PlayerChangedCraft);
            GameEvents.onEditorShipModified.Remove(CraftWasModified);
            GameEvents.onEditorRestart.Remove(OwnCraftBegins);
            GameEvents.onEditorPodDeleted.Remove(OwnCraftBegins);
            GameEvents.onGameSceneLoadRequested.Remove(SceneEnds);
            Stop();
            Crafts = new SharedCraftInfo[0];
        }

        #endregion

        #region Beginning and end

        /// <summary>The mouse button does not count: the player holds it while clicking.</summary>
        public static bool CanOpen => EditorCraft.HasParts && !EditorCraft.IsInUse;

        public static bool IsInSameEditor(SharedCraftInfo craft) => EditorCraft.IsOpen && EditorCraft.IsSph == craft.Sph;

        /// <summary>
        /// Lets others build along on the craft in the editor.
        /// </summary>
        public void Open()
        {
            if (IsBuilding || !CanOpen) return;
            var craft = EditorCraft.Save();
            if (!TryPack(craft, out var packed)) return;

            Start(Guid.NewGuid(), CraftSession.Opened(craft));
            MessageSender.SendOpen(_craftId, EditorCraft.IsSph, packed);
        }

        public void Join(SharedCraftInfo craft)
        {
            if (IsBuilding || !IsInSameEditor(craft)) return;
            Start(craft.Id, CraftSession.Joined());
            _isJoining = true;
            MessageSender.SendJoin(craft.Id);
        }

        /// <summary>
        /// The others keep the craft, and so does this player.
        /// </summary>
        public void Leave(bool launched)
        {
            if (!IsBuilding) return;
            MessageSender.SendLeave(_craftId, launched);
            Stop();
        }

        private void Start(Guid craftId, CraftSession session)
        {
            Stop();
            _craftId = craftId;
            _session = session;
            CraftNumbers.AreRandom = true;
        }

        private void Stop()
        {
            _session = null;
            _isJoining = false;
            _lookAt = float.PositiveInfinity;
            _nextLoad = 0;
            _settledAt = 0;
            _handSent = string.Empty;
            CraftNumbers.AreRandom = false;
        }

        /// <summary>New, Load, the other editor, or the root was thrown away</summary>
        private void OwnCraftBegins()
        {
            if (!IsBuilding || EditorCraft.IsLoading) return;
            Leave(false);
            Say(Text.Alone);
        }

        /// <summary>Who came on foot goes back to the kerbal at the door, and that is a flight, too.</summary>
        private void SceneEnds(GameScenes next) =>
            Leave(next == GameScenes.FLIGHT && FlightDriver.StartupBehaviour != FlightDriver.StartupBehaviours.RESUME_SAVED_FILE);

        #endregion

        #region News from the server

        public void ListArrived(SharedCraftInfo[] crafts)
        {
            var old = Crafts;
            Crafts = crafts;
            foreach (var craft in crafts)
            {
                var before = old.FirstOrDefault(c => c.Id == craft.Id)?.Players ?? new string[0];
                var name = CraftName(craft);
                foreach (var player in craft.Players.Except(before).Where(p => p != Me))
                    if (IsBuilding && craft.Id == _craftId) Say(string.Format(Text.BuildsWithYou, player));
                    else if (before.Length == 0) Say(string.Format(Text.BuildsThere, player, name, craft.Sph ? "SPH" : "VAB"));
            }

            if (_isJoining && Number == 0 && crafts.All(c => c.Id != _craftId))
            {
                Stop();
                Say(Text.NobodyBuilds);
            }
        }

        public void CraftArrived(Guid craftId, int number, string author, string craft)
        {
            if (!IsBuilding || craftId != _craftId) return;
            _session.Receive(number, author == Me, craft);
            if (_session.HasNews) _author = author;
            else LookIn(0);
        }

        public void BuilderLeft(Guid craftId, string player, bool launched, string[] lostParts)
        {
            if (!IsBuilding || craftId != _craftId) return;
            if (player == Me)
            {
                Stop();
                Say(Text.AloneRefused);
                return;
            }

            Say(string.Format(launched ? Text.Launched : Text.Left, player));
            if (lostParts.Length == 0) return;
            const int most = 5;
            var titles = string.Join(", ", lostParts.Take(most).Select(EditorCraft.TitleOf));
            Say(string.Format(lostParts.Length > most ? Text.MorePartsLost : Text.PartsLost, player, titles, lostParts.Length - most));
        }

        #endregion

        #region Own changes

        private void LookIn(float seconds) => _lookAt = Math.Min(_lookAt, Time.realtimeSinceStartup + seconds);

        /// <summary>One step for undo: KSP has just saved the craft.</summary>
        private void PlayerChangedCraft(ShipConstruct ship)
        {
            if (!IsBuilding || EditorCraft.IsLoading || ship.parts.Count == 0) return;
            _settledAt = 0;
            _session.Observe(EditorCraft.Text(ShipConstruction.ShipConfig));
            LookIn(AfterChange);
        }

        private void CraftWasModified(ShipConstruct ship)
        {
            if (IsBuilding && !EditorCraft.IsLoading) LookIn(AfterChange);
        }

        private void Work()
        {
            if (!IsBuilding || !EditorCraft.IsOpen) return;
            if (Input.anyKeyDown) LookIn(AfterInput);
            if (EditorCraft.IsBusy) return;

            if (_settledAt > 0 && Time.frameCount >= _settledAt)
            {
                _settledAt = 0;
                _session.Settled(EditorCraft.Save());
            }

            if (_session.HasNews)
            {
                if (Time.realtimeSinceStartup >= _nextLoad && EditorCraft.CanLoad) LoadNews();
            }
            else if (Time.realtimeSinceStartup >= _lookAt) SendChange();
        }

        private void SendChange()
        {
            _lookAt = float.PositiveInfinity;
            var began = Time.realtimeSinceStartup;
            var change = _session.TakeChange(EditorCraft.Save());
            LastLook = Time.realtimeSinceStartup - began;
            var inHand = _session.TakenOff(EditorCraft.InHand());
            if (change != null)
            {
                if (!TryPack(change, out var packed))
                {
                    Leave(false);
                    return;
                }
                MessageSender.SendCraft(_craftId, _session.Number, packed, inHand);
            }
            else if (string.Join(" ", inHand) != _handSent) MessageSender.SendHand(_craftId, inHand);
            _handSent = string.Join(" ", inHand);
        }

        private static bool TryPack(string craft, out byte[] packed)
        {
            packed = CraftText.Pack(craft);
            if (packed.Length <= CraftText.MaxPacked) return true;
            Say(Text.TooLarge);
            return false;
        }

        #endregion

        #region Loading

        private void LoadNews() => LoadOrLeave(() =>
        {
            var own = EditorCraft.Save();
            var news = _session.TakeNews(own, out var withoutPlace, out var gone);
            if (CraftCheck.FindFault(news, _ => true) is string fault)
            {
                Leave(false);
                Say(string.Format(Text.AloneBroken, fault));
                return;
            }

            var unknown = CraftCheck.PartsOf(news).Select(CraftCheck.PartName).Distinct().Where(name => !EditorCraft.HasPart(name)).ToArray();
            if (unknown.Length > 0)
            {
                Leave(false);
                Say(string.Format(Text.AloneMissingParts, string.Join(", ", unknown)));
                return;
            }

            if (_isJoining)
            {
                if (EditorCraft.HasParts) Say(string.Format(Text.OwnSaved, EditorCraft.SaveBeside(own)));
                EditorCraft.ForgetFile();
                _isJoining = false;
            }

            foreach (var id in withoutPlace)
                if (EditorCraft.TakeOff(id, out var isInHand) is string title)
                    Say(string.Format(isInHand ? Text.WasFasterInHand : Text.WasFasterBeside, _author, title));

            Load(news, own, gone);
            _nextLoad = Time.realtimeSinceStartup + BetweenLoads;
            SendChange();
        });

        /// <summary>
        /// Takes back the last own change. What others changed since then stays.
        /// </summary>
        public void Undo()
        {
            if (!EditorCraft.CanLoad) return;
            if (_session.HasNews) LoadNews();
            if (!IsBuilding) return;

            LoadOrLeave(() =>
            {
                var own = EditorCraft.Save();
                var craft = _session.Undo(own, EditorCraft.InHand());
                if (craft == null)
                {
                    Say(Text.NothingToUndo);
                    return;
                }
                Load(craft, own, new string[0]);
                LookIn(0);
            });
        }

        private void Load(string craft, string own, IEnumerable<string> gone)
        {
            var began = Time.realtimeSinceStartup;
            EditorCraft.Load(craft, own, gone);
            _session.Loaded(EditorCraft.Save());
            _settledAt = Time.frameCount + FramesToSettle;
            LunaLog.Log($"[LMP]: Loaded number {_session.Number} of the common craft in {(Time.realtimeSinceStartup - began) * 1000:0} ms");
        }

        /// <summary>
        /// Whatever goes wrong, the player keeps the craft in the editor and no longer takes part. The next news would fail as well.
        /// </summary>
        private void LoadOrLeave(Action load)
        {
            try
            {
                load();
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Could not take over the common craft: {e}");
                Leave(false);
                Say(Text.AloneNotLoaded);
            }
        }

        #endregion

        public static string CraftName(SharedCraftInfo craft) => KSP.Localization.Localizer.Format(craft.Name);

        private static void Say(string text) => LunaScreenMsg.PostScreenMessage(text, 7f, ScreenMessageStyle.UPPER_CENTER);
    }
}
