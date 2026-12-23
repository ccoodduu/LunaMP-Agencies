
namespace LmpCommon.Locks
{
    /// <summary>
    /// Different types of locks
    /// </summary>
    public enum LockType
    {
        /// <summary>
        /// The contract lock is owned by only 1 player and it defines who can generate new contracts.
        /// </summary>
        Contract,

        /// <summary>
        /// The asteroid/comet lock is owned by only 1 player and it defines who spawns the asteroids
        /// </summary>
        AsteroidComet,

        /// <summary>
        /// The kerbal lock specifies if a user is the owner of a kerbal.
        /// </summary>
        Kerbal,

        /// <summary>
        /// The spectator lock specifies if a user is spectating a vessel or not.
        /// A vessel can have several spectators
        /// </summary>
        Spectator,

        /// <summary>
        /// The update lock specifies who updates the position and definition of a given vessel. 
        /// A user can have several update/UnloadedUpdate locks.
        /// You get the UnloadedUpdate lock when there are vessels far away from other players and nobody is close enought
        /// to get the "Update" lock. If a player gets close to the vessel and gets the "Update" lock, they will steal the 
        /// "UnloadedUpdate" lock from you
        /// </summary>
        UnloadedUpdate,

        /// <summary>
        /// The update lock specifies who updates the position and definition of a given vessel. 
        /// A user can have several update locks. 
        /// If you are controlling a vessel you also get the update lock.
        /// If you are in LOADING distance of a vessel that nobody controls and nobody already has the update lock you get it
        /// If you own the update lock you also own the "UnloadedUpdate" lock
        /// </summary>
        Update,

        /// <summary>
        /// The control lock specifies who controls a given vessel. 
        /// A user can have several control locks depending on the settings.
        /// </summary>
        Control,

        /// <summary>
        /// The avatar lock specifies which player is which kerbal aboard a vessel or on EVA.
        /// A kerbal is one player at most and a player is one kerbal at a time. Who decides about the kerbal is the "Kerbal" lock.
        /// </summary>
        Avatar,

        /// <summary>
        /// The engineer of a vessel has the staging, the action groups and the menus of the parts. Only the pilot gives it away, and a vessel
        /// has one at most.
        /// </summary>
        Engineer,

        /// <summary>
        /// The navigator of a vessel plans its maneuvers. Only the pilot gives it away, and a vessel has one at most.
        /// </summary>
        Navigator,
    }
}
