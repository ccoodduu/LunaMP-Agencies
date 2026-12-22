using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Aboard
{
    /// <summary>
    /// The player asks the pilot of the vessel for the controls.
    /// </summary>
    public class AboardControlRequestMsgData : AboardBaseMsgData
    {
        /// <inheritdoc />
        internal AboardControlRequestMsgData() { }
        public override AboardMessageType AboardMessageType => AboardMessageType.ControlRequest;
        public override string ClassName { get; } = nameof(AboardControlRequestMsgData);
    }
}
