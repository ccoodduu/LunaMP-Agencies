using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Aboard
{
    /// <summary>
    /// What the game of the pilot knows when a player asks to come aboard
    /// </summary>
    public class RideOffer
    {
        /// <summary>Whether a kerbal can walk to the vessel and get in</summary>
        public bool IsAtSpaceCenter { get; set; }

        public bool CrewIsPaid { get; set; }

        public int FreeSeats { get; set; }

        /// <summary>The kerbals aboard who are no player and promised to nobody</summary>
        public IReadOnlyList<string> FreeCrew { get; set; } = new string[0];

        /// <summary>The kerbals at the space center that nobody uses</summary>
        public IReadOnlyList<string> AtHome { get; set; } = new string[0];
    }

    /// <summary>
    /// Which kerbal a player is who comes aboard the vessel of a friend.
    /// </summary>
    public static class RidePolicy
    {
        /// <summary>
        /// Whether two players use the same kerbals and may fly the same vessels.
        /// </summary>
        public static bool AreTogether(bool sameAgency, bool agenciesOwnVessels, bool agenciesOwnKerbals) => sameAgency || !agenciesOwnVessels && !agenciesOwnKerbals;

        /// <param name="onFoot">The kerbal with whom the player walks around, or null</param>
        /// <param name="kerbal">Who the player is, or null when there is none</param>
        /// <param name="takesSeat">Whether the kerbal is not aboard yet</param>
        public static RideRefusal Choose(RideOffer offer, string onFoot, string player, AvatarMemory memory, out string kerbal, out bool takesSeat)
        {
            var canGetIn = offer.IsAtSpaceCenter && !offer.CrewIsPaid && offer.FreeSeats > 0;
            takesSeat = true;
            kerbal = canGetIn && !string.IsNullOrEmpty(onFoot) ? onFoot : null;
            if (kerbal != null) return RideRefusal.None;

            takesSeat = false;
            kerbal = AvatarPolicy.Choose(offer.FreeCrew, null, player, _ => null, memory);
            if (kerbal != null) return RideRefusal.None;

            if (!offer.IsAtSpaceCenter) return RideRefusal.HasLeft;
            if (offer.CrewIsPaid) return RideRefusal.PaidCrew;
            if (offer.FreeSeats <= 0) return RideRefusal.NoSeat;

            takesSeat = true;
            kerbal = AvatarPolicy.Choose(offer.AtHome, null, player, _ => null, memory);
            return kerbal == null ? RideRefusal.NoKerbalAtHome : RideRefusal.None;
        }
    }
}
