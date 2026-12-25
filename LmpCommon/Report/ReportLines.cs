using System;
using System.Collections.Generic;

namespace LmpCommon.Report
{
    public static class ReportLines
    {
        /// <summary>
        /// A report is made when something is broken. One file that cannot be read says so, and the others are still there.
        /// </summary>
        public static IEnumerable<string> Guard(Func<IEnumerable<string>> read)
        {
            IEnumerator<string> lines = null;
            Exception fault = null;
            try
            {
                while (true)
                {
                    try
                    {
                        lines = lines ?? read().GetEnumerator();
                        if (!lines.MoveNext()) break;
                    }
                    catch (Exception e)
                    {
                        fault = e;
                        break;
                    }

                    yield return lines.Current;
                }
            }
            finally
            {
                lines?.Dispose();
            }

            if (fault != null) yield return $"----- could not be read: {fault.GetType().Name}: {fault.Message} -----";
        }
    }
}
