using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace LmpCommon.Report
{
    public static class LogEnd
    {
        /// <summary>
        /// The last lines of a file that another program or thread may be writing. None when there is no such file.
        /// </summary>
        public static IEnumerable<string> Read(string path, long bytes)
        {
            if (!File.Exists(path)) yield break;
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var leftOut = Math.Max(0, file.Length - bytes);
                file.Seek(leftOut, SeekOrigin.Begin);
                using (var reader = new StreamReader(file, Encoding.UTF8))
                {
                    if (leftOut > 0)
                    {
                        reader.ReadLine();
                        yield return $"----- {leftOut >> 10} KB of the log are left out here -----";
                    }

                    for (var line = reader.ReadLine(); line != null; line = reader.ReadLine()) yield return line;
                }
            }
        }
    }
}
