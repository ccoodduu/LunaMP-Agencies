using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;
using System;

namespace LmpCommon.Message.Data.Editor
{
    /// <summary>
    /// From a player: the question for the crafts that others build. From the server: all that this player may join, whenever it changes.
    /// </summary>
    public class EditorListMsgData : EditorBaseMsgData
    {
        /// <inheritdoc />
        internal EditorListMsgData() { }
        public override EditorMessageType EditorMessageType => EditorMessageType.List;

        public SharedCraftInfo[] Crafts = new SharedCraftInfo[0];

        public override string ClassName { get; } = nameof(EditorListMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write((ushort)Crafts.Length);
            foreach (var craft in Crafts) craft.Serialize(lidgrenMsg);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            Crafts = new SharedCraftInfo[lidgrenMsg.ReadUInt16()];
            for (var i = 0; i < Crafts.Length; i++)
            {
                Crafts[i] = new SharedCraftInfo();
                Crafts[i].Deserialize(lidgrenMsg);
            }
        }

        internal override int InternalGetMessageSize()
        {
            var size = base.InternalGetMessageSize() + sizeof(ushort);
            foreach (var craft in Crafts) size += craft.GetByteCount();
            return size;
        }
    }

    public class SharedCraftInfo
    {
        public Guid Id;
        public string Name = string.Empty;
        public bool Sph;
        public string[] Players = new string[0];

        /// <summary>How many parts of the craft each player has in the hand</summary>
        public int[] Held = new int[0];

        public void Serialize(NetOutgoingMessage lidgrenMsg)
        {
            GuidUtil.Serialize(Id, lidgrenMsg);
            lidgrenMsg.Write(Name);
            lidgrenMsg.Write(Sph);
            lidgrenMsg.Write((ushort)Players.Length);
            for (var i = 0; i < Players.Length; i++)
            {
                lidgrenMsg.Write(Players[i]);
                lidgrenMsg.Write(Held[i]);
            }
        }

        public void Deserialize(NetIncomingMessage lidgrenMsg)
        {
            Id = GuidUtil.Deserialize(lidgrenMsg);
            Name = lidgrenMsg.ReadString();
            Sph = lidgrenMsg.ReadBoolean();
            Players = new string[lidgrenMsg.ReadUInt16()];
            Held = new int[Players.Length];
            for (var i = 0; i < Players.Length; i++)
            {
                Players[i] = lidgrenMsg.ReadString();
                Held[i] = lidgrenMsg.ReadInt32();
            }
        }

        public int GetByteCount()
        {
            var size = GuidUtil.ByteSize + Name.GetByteCount() + sizeof(bool) + sizeof(ushort);
            foreach (var player in Players) size += player.GetByteCount() + sizeof(int);
            return size;
        }
    }
}
