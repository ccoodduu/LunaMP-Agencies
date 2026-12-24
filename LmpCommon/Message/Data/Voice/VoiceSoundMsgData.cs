using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;
using LmpCommon.Voice;
using System.Linq;

namespace LmpCommon.Message.Data.Voice
{
    /// <summary>
    /// What a player says, in frames of <see cref="VoiceFormat.FrameMs"/>.
    /// </summary>
    public class VoiceSoundMsgData : VoiceBaseMsgData
    {
        /// <inheritdoc />
        internal VoiceSoundMsgData() { }
        public override VoiceMessageType VoiceMessageType => VoiceMessageType.Sound;

        /// <summary>
        /// Who speaks. The server fills it in.
        /// </summary>
        public string PlayerName = string.Empty;

        /// <summary>
        /// Of the first frame
        /// </summary>
        public ushort Number;

        /// <summary>
        /// The player was silent before
        /// </summary>
        public bool SpeechBegins;

        /// <summary>
        /// Also in <see cref="VoiceStateMsgData"/>, but that one can arrive after the first words
        /// </summary>
        public bool OnlyMyAgency;

        /// <summary>
        /// None when the message is broken
        /// </summary>
        public byte[][] Frames = new byte[0][];

        public int Bytes => Frames.Sum(f => f.Length);

        public override string ClassName { get; } = nameof(VoiceSoundMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write(PlayerName);
            lidgrenMsg.Write(Number);
            lidgrenMsg.Write(SpeechBegins);
            lidgrenMsg.Write(OnlyMyAgency);
            lidgrenMsg.WritePadBits();
            lidgrenMsg.Write((byte)Frames.Length);
            foreach (var frame in Frames)
            {
                lidgrenMsg.Write((byte)frame.Length);
                lidgrenMsg.Write(frame);
            }
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            PlayerName = lidgrenMsg.ReadString();
            Number = lidgrenMsg.ReadUInt16();
            SpeechBegins = lidgrenMsg.ReadBoolean();
            OnlyMyAgency = lidgrenMsg.ReadBoolean();
            lidgrenMsg.SkipPadBits();
            Frames = ReadFrames(lidgrenMsg);
        }

        private static byte[][] ReadFrames(NetIncomingMessage lidgrenMsg)
        {
            int BytesLeft() => (int)(lidgrenMsg.LengthBits - lidgrenMsg.Position) / 8;

            var none = new byte[0][];
            var count = BytesLeft() < 1 ? 0 : lidgrenMsg.ReadByte();
            if (count > VoiceFormat.MaxFrames) return none;

            var frames = new byte[count][];
            for (var i = 0; i < count; i++)
            {
                var length = BytesLeft() < 1 ? 0 : lidgrenMsg.ReadByte();
                if (length == 0 || length > VoiceFormat.MaxFrameBytes || length > BytesLeft()) return none;
                frames[i] = lidgrenMsg.ReadBytes(length);
            }

            return frames;
        }

        internal override int InternalGetMessageSize() =>
            PlayerName.GetByteCount() + sizeof(ushort) + sizeof(byte) * (2 + Frames.Length) + Bytes;
    }
}
