namespace LmpCommon.Aboard
{
    /// <summary>
    /// Where a thing in a cabin is that a player took into the hands.
    /// </summary>
    public enum PropState : byte
    {
        Held = 0,
        Loose = 1,
        Gone = 2,
    }
}
