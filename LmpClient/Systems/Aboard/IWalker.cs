using LmpCommon.Aboard;
using UnityEngine;

namespace LmpClient.Systems.Aboard
{
    /// <summary>
    /// The mod that lets the player leave the seat. LmpFreeIva sets it when FreeIva is installed.
    /// </summary>
    public interface IWalker
    {
        /// <summary>
        /// Where the feet of the own kerbal are, relative to the interior of the part it is in. False in a seat.
        /// </summary>
        bool TryGetFeet(out Part part, out AboardPosture posture, out Vector3 position, out Quaternion rotation);

        /// <summary>
        /// Leaves the seat and goes to a place that TryGetFeet returned earlier. The camera is already in the eyes of the kerbal.
        /// </summary>
        void StandUpAt(Part part, Vector3 position, Quaternion rotation);

        /// <summary>
        /// Opens or closes a hatch between two parts. Does nothing when it already is, or when the interior does not exist yet.
        /// The mod reports the hatches that the player moves to AboardSystem.HatchMoved.
        /// </summary>
        void MoveHatch(Part part, int index, bool open);
    }
}
