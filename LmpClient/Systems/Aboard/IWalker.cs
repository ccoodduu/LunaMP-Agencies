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
        /// Whether the key does something in the cabin
        /// </summary>
        bool Uses(KeyCode key);

        /// <summary>
        /// Where the feet of the own kerbal are, relative to the interior of the part it is in. False in a seat.
        /// </summary>
        bool TryGetFeet(out Part part, out AboardPosture posture, out Vector3 position, out Quaternion rotation);

        /// <summary>
        /// Leaves the seat and goes to a place that TryGetFeet returned earlier. The camera is already in the eyes of the kerbal.
        /// </summary>
        void StandUpAt(Part part, Vector3 position, Quaternion rotation);

        /// <summary>
        /// The own kerbal is on the way from outside through a hatch, and does not stand inside yet.
        /// </summary>
        bool IsComingIn { get; }

        /// <summary>
        /// Opens or closes a hatch between two parts. Does nothing when it already is, or when the interior does not exist yet.
        /// The mod reports the hatches that the player moves to AboardSystem.HatchMoved.
        /// </summary>
        void MoveHatch(Part part, int index, bool open);

        /// <summary>
        /// The thing that this player holds: the part whose interior it belongs to, and its number there. False when the hands are empty.
        /// </summary>
        bool TryGetHeldProp(out Part part, out int index);

        /// <summary>
        /// Lets go of the thing that this player holds. Does nothing when the hands are empty.
        /// </summary>
        void LetGoOfProp();

        /// <summary>
        /// Where a thing is that nobody holds, relative to the interior of a part. The part is null when it is in none. False when the
        /// thing does not exist any more.
        /// </summary>
        bool TryGetProp(Part home, int index, out Part part, out Vector3 position, out Quaternion rotation);

        /// <summary>
        /// Shows a thing in the hands of another player's kerbal. Call it every frame.
        /// </summary>
        void HoldProp(Part home, int index, Kerbal kerbal);

        /// <summary>
        /// Moves a thing to a place that TryGetProp returned to another player, at once or smoothly. Call it until it returns true.
        /// </summary>
        bool PutProp(Part home, int index, Part part, Vector3 position, Quaternion rotation, bool atOnce);

        void RemoveProp(Part home, int index);
    }
}
