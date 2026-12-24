using LmpCommon.Locks;

namespace LmpCommon.Aboard
{
    /// <summary>
    /// Who has which part of the controls of a vessel. See docs/design/roles.md
    /// </summary>
    public enum AboardRole : byte
    {
        Pilot,
        Engineer,
        Navigator,
    }

    public static class AboardRoles
    {
        /// <summary>
        /// The roles that the pilot can give away
        /// </summary>
        public static readonly AboardRole[] ToGive = { AboardRole.Engineer, AboardRole.Navigator };

        public static bool IsRole(LockType type) => type == LockType.Engineer || type == LockType.Navigator;

        public static LockType LockOf(AboardRole role) =>
            role == AboardRole.Engineer ? LockType.Engineer : role == AboardRole.Navigator ? LockType.Navigator : LockType.Control;

        /// <summary>
        /// The pilot needs no orders, but tells the navigator about the target, and the engineer about the stages
        /// </summary>
        public static bool MayOrder(AboardRole role, OrderKind kind) => kind == OrderKind.Target ? role != AboardRole.Engineer
            : kind == OrderKind.Stage ? role != AboardRole.Navigator : role == AboardRole.Engineer;
    }
}
