using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Locks
{
    /// <summary>
    /// Class that retrieve locks specific for the roles aboard a vessel
    /// </summary>
    public partial class LockQuery
    {
        /// <summary>
        /// The player who has the role in the given vessel, otherwise null
        /// </summary>
        public string GetRolePlayer(LockType role, Guid vesselId) => RoleLocks(role).TryGetValue(vesselId, out var roleLock) ? roleLock.PlayerName : null;

        private IEnumerable<LockDefinition> GetAllRoleLocks() => LockStore.EngineerLocks.Values.Concat(LockStore.NavigatorLocks.Values);

        private ConcurrentDictionary<Guid, LockDefinition> RoleLocks(LockType role) => role == LockType.Engineer ? LockStore.EngineerLocks : LockStore.NavigatorLocks;
    }
}
