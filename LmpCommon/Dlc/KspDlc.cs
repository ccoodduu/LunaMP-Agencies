using System;

namespace LmpCommon.Dlc
{
    [Flags]
    public enum KspDlc : byte
    {
        None = 0,
        MakingHistory = 1,
        BreakingGround = 2,
        All = MakingHistory | BreakingGround
    }
}
