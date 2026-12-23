using LmpClient.Base;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Aboard;
using LmpCommon.Message.Data.Aboard;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Aboard
{
    /// <summary>
    /// The things in a cabin that a player can take into the hands. Who touched one last tells the others where it is.
    /// </summary>
    public class AboardProps : SubSystem<AboardSystem>
    {
        /// <summary>
        /// A thing that moved less since the last report did not move
        /// </summary>
        private const float SmallestMove = 0.005f;
        private const float SmallestTurn = 3f;

        /// <summary>
        /// Not every cabin has walls that hold a thrown thing. Nobody gets it back from this far, and it would never lie still.
        /// </summary>
        private const float LostAt = 100f;

        private class Place
        {
            public string Player;
            public PropState State;
            public uint Part;
            public Vector3 Position;
            public Quaternion Rotation;

            /// <summary>
            /// The interior in which this was shown. A rebuild of the vessel makes a new one, with everything in its first place.
            /// </summary>
            public InternalModel ShownIn;
            public bool IsShown;
        }

        /// <summary>
        /// Everything that somebody touched, by the part it belongs to and its number there
        /// </summary>
        private readonly Dictionary<KeyValuePair<uint, int>, Place> _places = new Dictionary<KeyValuePair<uint, int>, Place>();
        private KeyValuePair<uint, int>? _held;
        private Guid _vessel;

        private static string Me => SettingsSystem.CurrentSettings.PlayerName;

        public void Clear()
        {
            _places.Clear();
            _held = null;
        }

        /// <summary>
        /// A thing in the hands hangs on the camera. It would stay there when the interior it belongs to is built again, or when the player goes outside.
        /// </summary>
        public void LetGo(Vessel vessel, IWalker walker)
        {
            walker.LetGoOfProp();
            Report(vessel, walker);
        }

        /// <summary>
        /// Tells the others what this player holds, and where the things are that this player let go
        /// </summary>
        public void Report(Vessel vessel, IWalker walker)
        {
            if (_vessel != vessel.id) Clear();
            _vessel = vessel.id;

            var held = walker.TryGetHeldProp(out var part, out var index) && part.vessel == vessel ? new KeyValuePair<uint, int>(part.flightID, index) : (KeyValuePair<uint, int>?)null;
            if (held != null && !held.Equals(_held))
            {
                _places[held.Value] = new Place { Player = Me, State = PropState.Held };
                Send(held.Value);
            }

            _held = held;
            foreach (var entry in _places.Where(p => p.Value.Player == Me && p.Value.State != PropState.Gone && !p.Key.Equals(held)).ToList())
                ReportLoose(vessel, walker, entry.Key, entry.Value);
        }

        private void ReportLoose(Vessel vessel, IWalker walker, KeyValuePair<uint, int> prop, Place place)
        {
            var home = CrewSeats.FindPart(vessel, prop.Key);
            if (home == null || home.internalModel == null || place.State == PropState.Loose && place.ShownIn != home.internalModel) return;

            if (!walker.TryGetProp(home, prop.Value, out var part, out var position, out var rotation) || position.magnitude > LostAt)
            {
                place.State = PropState.Gone;
                place.IsShown = false;
                Send(prop);
                return;
            }

            if (part == null || place.State == PropState.Loose && part.flightID == place.Part && Vector3.Distance(position, place.Position) < SmallestMove &&
                Quaternion.Angle(rotation, place.Rotation) < SmallestTurn) return;

            SetLoose(place, part, position, rotation);
            place.ShownIn = home.internalModel;
            place.IsShown = true;
            Send(prop);
        }

        private static void SetLoose(Place place, Part part, Vector3 position, Quaternion rotation)
        {
            place.State = PropState.Loose;
            place.Part = part.flightID;
            place.Position = position;
            place.Rotation = rotation;
        }

        public void WasMoved(AboardPropMsgData prop)
        {
            var key = new KeyValuePair<uint, int>(prop.PartFlightId, prop.Index);
            // Both took it at the same moment. It is where the one leaves it who lets it go last.
            if (key.Equals(_held)) return;

            if (_vessel != prop.VesselId) Clear();
            _vessel = prop.VesselId;
            _places.TryGetValue(key, out var before);
            _places[key] = new Place
            {
                Player = prop.PlayerName,
                State = prop.State,
                Part = prop.AtPartFlightId,
                Position = new Vector3(prop.Position[0], prop.Position[1], prop.Position[2]),
                Rotation = new Quaternion(prop.Rotation[0], prop.Rotation[1], prop.Rotation[2], prop.Rotation[3]),
                ShownIn = before?.ShownIn
            };
        }

        /// <summary>
        /// Every frame, after the bodies of the others moved
        /// </summary>
        public void Show(Vessel vessel, IWalker walker)
        {
            if (_vessel != vessel.id) return;

            foreach (var entry in _places)
            {
                var place = entry.Value;
                var home = CrewSeats.FindPart(vessel, entry.Key.Key);
                if (entry.Key.Equals(_held) || home == null || home.internalModel == null || place.IsShown && place.ShownIn == home.internalModel) continue;

                var isRebuilt = place.ShownIn != home.internalModel;
                place.ShownIn = home.internalModel;
                if (place.State == PropState.Held && place.Player != Me)
                {
                    if (System.Others.TryGetValue(place.Player, out var player))
                        walker.HoldProp(home, entry.Key.Value, vessel.GetVesselCrew().Find(k => k.name == player.KerbalName)?.KerbalRef);
                    else if (walker.TryGetProp(home, entry.Key.Value, out var part, out var position, out var rotation) && part != null)
                        SetLoose(place, part, position, rotation);
                }
                else if (place.State == PropState.Loose)
                {
                    var at = CrewSeats.FindPart(vessel, place.Part);
                    if (at != null && at.internalModel != null) place.IsShown = walker.PutProp(home, entry.Key.Value, at, place.Position, place.Rotation, isRebuilt);
                }
                else if (place.State == PropState.Gone)
                {
                    walker.RemoveProp(home, entry.Key.Value);
                    place.IsShown = true;
                }
            }
        }

        /// <summary>
        /// Somebody came aboard and sees everything in its first place. Each player tells about the own things, the pilot also about
        /// those of players who are gone.
        /// </summary>
        public void SendAll()
        {
            foreach (var entry in _places)
                if (entry.Value.Player == Me || System.IsPilot && !System.Others.ContainsKey(entry.Value.Player))
                    Send(entry.Key);
        }

        private void Send(KeyValuePair<uint, int> prop)
        {
            var place = _places[prop];
            System.MessageSender.SendProp(_vessel, prop.Key, prop.Value, place.State, place.Part, place.Position, place.Rotation);
        }
    }
}
