using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Locks
{
    /// <summary>
    /// Class that retrieve locks
    /// </summary>
    public partial class LockQuery
    {
        private LockStore LockStore { get; }

        public LockQuery(LockStore lockStore) => LockStore = lockStore;

        /// <summary>
        /// True when somebody else controls the vessel, or updates it while nobody controls it. That player's game decides about it
        /// </summary>
        public bool VesselBelongsToAnotherPlayer(Guid vesselId, string playerName)
        {
            var owner = GetControlLockOwner(vesselId) ?? GetUpdateLockOwner(vesselId);
            return owner != null && owner != playerName;
        }

        /// <summary>
        /// Checks if the vessel based lock belongs to player
        /// </summary>
        public bool LockBelongsToPlayer(LockType type, Guid vesselId, string kerbalName, string playerName)
        {
            switch (type)
            {
                case LockType.Spectator:
                    return SpectatorLockExists(playerName);
                case LockType.Avatar:
                    return GetAvatarPlayer(kerbalName) == playerName;
                case LockType.Engineer:
                case LockType.Navigator:
                    return GetRolePlayer(type, vesselId) == playerName;
                case LockType.AsteroidComet:
                    return LockStore.AsteroidCometLock?.PlayerName == playerName;
                case LockType.Kerbal:
                    if (LockStore.KerbalLocks.TryGetValue(kerbalName, out var kerbalLock))
                        return kerbalLock.Type == LockType.Kerbal && kerbalLock.KerbalName == kerbalName && kerbalLock.PlayerName == playerName;
                    break;
                case LockType.Control:
                    if (LockStore.ControlLocks.TryGetValue(vesselId, out var controlLock))
                        return controlLock.Type == LockType.Control && controlLock.VesselId == vesselId && controlLock.PlayerName == playerName;
                    break;
                case LockType.Update:
                    if (LockStore.UpdateLocks.TryGetValue(vesselId, out var updateLock))
                        return updateLock.Type == LockType.Update && updateLock.VesselId == vesselId && updateLock.PlayerName == playerName;
                    break;
                case LockType.UnloadedUpdate:
                    if (LockStore.UnloadedUpdateLocks.TryGetValue(vesselId, out var unloadedUpdateLock))
                        return unloadedUpdateLock.Type == LockType.UnloadedUpdate && unloadedUpdateLock.VesselId == vesselId && unloadedUpdateLock.PlayerName == playerName;
                    break;
                case LockType.Contract:
                    return LockStore.ContractLock?.PlayerName == playerName;
                default:
                    throw new ArgumentOutOfRangeException(nameof(type), type, null);
            }

            return false;
        }

        /// <summary>
        /// Checks if the vessel based lock exists
        /// </summary>
        public bool LockExists(LockType type, Guid vesselId, string kerbalName)
        {
            switch (type)
            {
                case LockType.AsteroidComet:
                    return LockStore.AsteroidCometLock != null;
                case LockType.Kerbal:
                    return LockStore.KerbalLocks.ContainsKey(kerbalName);
                case LockType.Avatar:
                    return LockStore.AvatarLocks.ContainsKey(kerbalName);
                case LockType.Engineer:
                case LockType.Navigator:
                    return GetRolePlayer(type, vesselId) != null;
                case LockType.Control:
                    return LockStore.ControlLocks.ContainsKey(vesselId);
                case LockType.Update:
                    return LockStore.UpdateLocks.ContainsKey(vesselId);
                case LockType.UnloadedUpdate:
                    return LockStore.UnloadedUpdateLocks.ContainsKey(vesselId);
                case LockType.Contract:
                    return LockStore.ContractLock != null;
                default:
                    throw new ArgumentOutOfRangeException(nameof(type), type, null);
            }
        }

        /// <summary>
        /// Get the vessel based lock owner
        /// </summary>
        private string GetLockOwner(LockType type, Guid vesselId, string kerbalName)
        {
            switch (type)
            {
                case LockType.AsteroidComet:
                    return LockStore.AsteroidCometLock?.PlayerName;
                case LockType.Kerbal:
                    if (LockStore.KerbalLocks.TryGetValue(kerbalName, out var kerbalLock))
                        return kerbalLock.PlayerName;
                    break;
                case LockType.Control:
                    if (LockStore.ControlLocks.TryGetValue(vesselId, out var controlLock))
                        return controlLock.PlayerName;
                    break;
                case LockType.Update:
                    if (LockStore.UpdateLocks.TryGetValue(vesselId, out var updateLock))
                        return updateLock.PlayerName;
                    break;
                case LockType.UnloadedUpdate:
                    if (LockStore.UnloadedUpdateLocks.TryGetValue(vesselId, out var unloadedUpdateLock))
                        return unloadedUpdateLock.PlayerName;
                    break;
                case LockType.Contract:
                    return LockStore.ContractLock?.PlayerName;
                default:
                    throw new ArgumentOutOfRangeException(nameof(type), type, null);
            }

            return null;
        }

        /// <summary>
        /// Who tells the others where a vessel is. Its pilot does that at once, also when somebody else has the update lock for a moment longer.
        /// </summary>
        public string GetPositionSender(Guid vesselId) => GetControlLockOwner(vesselId) ?? GetUpdateLockOwner(vesselId);

        /// <summary>
        /// Whether the vessel moves in the game of this player, so what others send of it does not count there. The lock for unloaded vessels
        /// only says so while nobody has the update lock: two players can get one of them each when a vessel is new.
        /// </summary>
        public bool PlayerUpdatesVessel(Guid vesselId, string playerName) =>
            ControlLockBelongsToPlayer(vesselId, playerName) || UpdateLockBelongsToPlayer(vesselId, playerName) ||
            UnloadedUpdateLockBelongsToPlayer(vesselId, playerName) && !UpdateLockExists(vesselId);

        /// <summary>
        /// Get all the locks of a player
        /// </summary>
        public IEnumerable<LockDefinition> GetAllPlayerLocks(string playerName)
        {
            var locks = new List<LockDefinition>();
            locks.AddRange(GetAllKerbalLocks(playerName));
            locks.AddRange(GetAllControlLocks(playerName));
            locks.AddRange(GetAllUpdateLocks(playerName));
            locks.AddRange(GetAllUnloadedUpdateLocks(playerName));
            locks.AddRange(LockStore.AvatarLocks.Values.Where(l => l.PlayerName == playerName));
            locks.AddRange(GetAllRoleLocks().Where(l => l.PlayerName == playerName));

            if (LockStore.SpectatorLocks.TryGetValue(playerName, out var spectatorLock))
                locks.Add(spectatorLock);

            if (AsteroidCometLockBelongsToPlayer(playerName))
                locks.Add(LockStore.AsteroidCometLock);

            if (ContractLockBelongsToPlayer(playerName))
                locks.Add(LockStore.ContractLock);

            return locks;
        }

        /// <summary>
        /// Get all the locks in the dictionaries
        /// </summary>
        public IEnumerable<LockDefinition> GetAllLocks()
        {
            var locks = new List<LockDefinition>();
            locks.AddRange(GetAllKerbalLocks());
            locks.AddRange(GetAllControlLocks());
            locks.AddRange(GetAllUpdateLocks());
            locks.AddRange(GetAllUnloadedUpdateLocks());
            locks.AddRange(LockStore.SpectatorLocks.Values);
            locks.AddRange(LockStore.AvatarLocks.Values);
            locks.AddRange(GetAllRoleLocks());

            if (LockStore.AsteroidCometLock != null)
                locks.Add(LockStore.AsteroidCometLock);

            if (LockStore.ContractLock != null)
                locks.Add(LockStore.ContractLock);

            return locks;
        }

        /// <summary>
        /// Checks if the given lock exists
        /// </summary>
        public bool LockExists(LockDefinition lockDefinition)
        {
            switch (lockDefinition.Type)
            {
                case LockType.AsteroidComet:
                    return LockStore.AsteroidCometLock != null;
                case LockType.Update:
                    return LockStore.UpdateLocks.ContainsKey(lockDefinition.VesselId);
                case LockType.UnloadedUpdate:
                    return LockStore.UnloadedUpdateLocks.ContainsKey(lockDefinition.VesselId);
                case LockType.Control:
                    return LockStore.ControlLocks.ContainsKey(lockDefinition.VesselId);
                case LockType.Spectator:
                    return LockStore.SpectatorLocks.ContainsKey(lockDefinition.PlayerName);
                case LockType.Kerbal:
                    return LockStore.SpectatorLocks.ContainsKey(lockDefinition.KerbalName);
                case LockType.Avatar:
                    return LockStore.AvatarLocks.ContainsKey(lockDefinition.KerbalName);
                case LockType.Engineer:
                case LockType.Navigator:
                    return GetRolePlayer(lockDefinition.Type, lockDefinition.VesselId) != null;
                case LockType.Contract:
                    return LockStore.ContractLock != null;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        /// <summary>
        /// Retrieves a lock from the dictionary based on the given lock
        /// </summary>
        public LockDefinition GetLock(LockType lockType, string playerName, Guid vesselId, string kerbalName)
        {
            LockDefinition existingLock;
            switch (lockType)
            {
                case LockType.AsteroidComet:
                    return LockStore.AsteroidCometLock;
                case LockType.Update:
                    LockStore.UpdateLocks.TryGetValue(vesselId, out existingLock);
                    break;
                case LockType.UnloadedUpdate:
                    LockStore.UnloadedUpdateLocks.TryGetValue(vesselId, out existingLock);
                    break;
                case LockType.Control:
                    LockStore.ControlLocks.TryGetValue(vesselId, out existingLock);
                    break;
                case LockType.Kerbal:
                    LockStore.KerbalLocks.TryGetValue(kerbalName, out existingLock);
                    break;
                case LockType.Avatar:
                    LockStore.AvatarLocks.TryGetValue(kerbalName, out existingLock);
                    break;
                case LockType.Engineer:
                case LockType.Navigator:
                    RoleLocks(lockType).TryGetValue(vesselId, out existingLock);
                    break;
                case LockType.Spectator:
                    LockStore.SpectatorLocks.TryGetValue(playerName, out existingLock);
                    break;
                case LockType.Contract:
                    return LockStore.ContractLock;
                default:
                    throw new ArgumentOutOfRangeException();
            }
            return existingLock;
        }

        /// <summary>
        /// Check if player can remove the vessel from a terminated/recovered state
        /// </summary>
        public bool CanRecoverOrTerminateTheVessel(Guid vesselId, string playerName)
        {
            return !ControlLockExists(vesselId) || ControlLockBelongsToPlayer(vesselId, playerName);
        }
    }
}
