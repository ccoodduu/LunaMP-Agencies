namespace LmpCommon.Aboard
{
    /// <summary>
    /// What players tell each other when one comes aboard the vessel of the other. See docs/design/fly-along.md
    /// </summary>
    public enum RideKind : byte
    {
        /// <summary>To all friends, from the pilot, or without a vessel from somebody who builds one</summary>
        Invite,
        NotNow,
        /// <summary>The friend comes when the vessel stands at the space center</summary>
        Coming,

        Ask,
        /// <summary>The game of the pilot asks its player first</summary>
        PilotDecides,
        Welcome,
        Refuse,
        /// <summary>The player left. A kerbal who took a free seat goes home if the vessel is still at the space center</summary>
        GetOut,
    }

    /// <summary>
    /// Why a player is no kerbal aboard, or does not come at all
    /// </summary>
    public enum RideRefusal : byte
    {
        None,
        NobodyFlies,
        PilotSaysNo,
        /// <summary>Nobody gets into a vessel that has left, and every kerbal aboard is a player</summary>
        HasLeft,
        NoSeat,
        NoKerbalAtHome,
        /// <summary>Where agencies pay for their designs, also what the crew carries is paid before the launch</summary>
        PaidCrew,
    }
}
