namespace LmpCommon.Message.Types
{
    public enum ReportMessageType
    {
        /// <summary>A player reports a problem</summary>
        Begin = 0,

        /// <summary>The server does not take it now</summary>
        Refused = 1,

        /// <summary>The server asks every game for its part</summary>
        Request = 2,

        /// <summary>A piece of a part, or that none will come</summary>
        Part = 3,

        /// <summary>The report stays on the server</summary>
        Stored = 4,

        /// <summary>The player does not want chat in reports</summary>
        WithoutChat = 5,
    }
}
