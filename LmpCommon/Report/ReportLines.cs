using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Report
{
    public static class ReportLines
    {
        /// <summary>
        /// A report is made when something is broken. One file that cannot be read says so, and the others are still there. What it says is cleaned as
        /// well, because an exception names the file with its whole path.
        /// </summary>
        public static IEnumerable<string> Clean(Func<IEnumerable<string>> read, Func<string, string> clean) => Guard(read).Select(clean);

        private static IEnumerable<string> Guard(Func<IEnumerable<string>> read)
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
