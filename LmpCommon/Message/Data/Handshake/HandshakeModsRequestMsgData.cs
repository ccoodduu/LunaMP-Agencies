using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Handshake
{
    /// <summary>The server asks a player for the installed mods</summary>
    public class HandshakeModsRequestMsgData : HandshakeBaseMsgData
    {
        /// <inheritdoc />
        internal HandshakeModsRequestMsgData() { }
        public override HandshakeMessageType HandshakeMessageType => HandshakeMessageType.ModsRequest;

        public override string ClassName { get; } = nameof(HandshakeModsRequestMsgData);
    }
}
