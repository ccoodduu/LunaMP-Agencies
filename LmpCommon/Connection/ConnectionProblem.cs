namespace LmpCommon.Connection
{
    /// <summary>
    /// Why a connection does not begin or ends, as far as a player can do something about it
    /// </summary>
    public enum ConnectionProblem
    {
        /// <summary>The reason already says it in its own words</summary>
        Other,
        /// <summary>The player wanted it</summary>
        None,
        NoAnswer,
        NoSuchAddress,
        WrongPassword,
        ServerFull,
        NameTaken,
        NameNotAllowed,
        NameReserved,
        NameTooLong,
        StillConnected,
        Banned,
        Kicked,
        OtherVersion,
        ConnectionLost,
        ServerStopped,
        ServerRestarts,
        /// <summary>The host changed which mods everybody needs</summary>
        OtherMods,
        AgencyJoined,
        /// <summary>By the host</summary>
        MovedToAgency,
        AgencyLeft,
        AgencyKickedYou,
        AgencyDissolved,
    }
}
