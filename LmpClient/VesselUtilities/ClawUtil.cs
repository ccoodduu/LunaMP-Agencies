using HarmonyLib;

namespace LmpClient.VesselUtilities
{
    /// <summary>
    /// The part of <see cref="ModuleGrappleNode.Release"/> that belongs to the claw itself, for a vessel that another player let go
    /// </summary>
    public static class ClawUtil
    {
        private static readonly AccessTools.FieldRef<ModuleGrappleNode, AttachNode> Node = AccessTools.FieldRefAccess<ModuleGrappleNode, AttachNode>("grappleNode");
        private static readonly AccessTools.FieldRef<ModuleGrappleNode, PartJoint> Joint = AccessTools.FieldRefAccess<ModuleGrappleNode, PartJoint>("GrappleJoint");
        private static readonly AccessTools.FieldRef<ModuleGrappleNode, KerbalFSM> Fsm = AccessTools.FieldRefAccess<ModuleGrappleNode, KerbalFSM>("fsm");
        private static readonly AccessTools.FieldRef<ModuleGrappleNode, KFSMEvent> OnUndock = AccessTools.FieldRefAccess<ModuleGrappleNode, KFSMEvent>("on_undock");

        /// <summary>
        /// The claw between a part and its parent, or null. Either of them can be the claw
        /// </summary>
        public static ModuleGrappleNode FindBetween(Part part, Part parent)
        {
            if (!part || !parent) return null;
            var claw = part.FindModuleImplementing<ModuleGrappleNode>();
            if (claw && claw.dockedPartUId == parent.flightID) return claw;
            claw = parent.FindModuleImplementing<ModuleGrappleNode>();
            return claw && claw.dockedPartUId == part.flightID ? claw : null;
        }

        public static void SetReleased(ModuleGrappleNode claw, Part one, Part other)
        {
            var node = Node(claw);
            one.attachNodes.Remove(node);
            other.attachNodes.Remove(node);
            node.attachedPart = null;
            node.owner = null;
            Joint(claw) = null;

            var fsm = Fsm(claw);
            if (fsm != null && fsm.Started) fsm.RunEvent(OnUndock(claw));
            else claw.state = "Ready"; // KSP starts in the saved state some frames after a vessel is loaded
        }
    }
}
