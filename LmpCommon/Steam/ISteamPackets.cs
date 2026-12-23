namespace LmpCommon.Steam
{
    /// <summary>
    /// Packets to and from the game of a Steam friend. Used from the threads of the tunnel.
    /// </summary>
    public interface ISteamPackets
    {
        bool IsFriend(ulong player);

        /// <param name="length">At most <see cref="TunnelFrame.MaxSize"/></param>
        /// <param name="reliable">Steam sends it again until it arrives</param>
        void Send(ulong player, byte[] data, int length, bool reliable, int channel);

        bool TryReceive(byte[] buffer, int channel, out int length, out ulong player);

        void Close(ulong player, int channel);
    }
}
