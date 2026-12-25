using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace LmpCommon.Report
{
    /// <summary>
    /// The log of this session of the game and of the one before. KSP empties its own log when it starts, so after a crash nothing would be left of
    /// it, and it keeps up to 20 lines for itself, which are the interesting ones when it hangs.
    /// The beginning stays, and of the rest the last part: a mod that writes an error in every frame must not fill the disk.
    /// </summary>
    public sealed class SessionLog
    {
        private const int MostWaiting = 50000;
        private const string First = "session.log", Middle = "session-middle.log", End = "session-end.log", Open = "session.open", Last = "last-";
        private const string Title = "LMP's copy of KSP.log. ", TimeFormat = "yyyy-MM-dd HH:mm:ss zzz";

        private readonly string _folder;
        private readonly long _beginBytes, _endBytes;
        private readonly ConcurrentQueue<Entry> _waiting = new ConcurrentQueue<Entry>();
        private long _said, _written;
        private int _leftOut, _part = 1;
        private StreamWriter _file;

        /// <summary>
        /// Held until the game ends, so that a second one from the same folder does not take the files away
        /// </summary>
        private FileStream _open;

        /// <summary>
        /// The game crashed the last time, or somebody ended it by force
        /// </summary>
        public bool LastEndedBadly { get; private set; }

        /// <summary>
        /// Of the session before, if there was one
        /// </summary>
        public DateTimeOffset? LastBegan { get; private set; }

        private struct Entry
        {
            public DateTime Time;
            public string Kind, Text, Trace;
        }

        public SessionLog(string folder, long beginBytes = 1 << 20, long endBytes = ReportRules.LogBytes)
        {
            _folder = folder;
            _beginBytes = beginBytes;
            _endBytes = endBytes;
        }

        private string PathOf(string file) => Path.Combine(_folder, file);

        /// <summary>
        /// Keeps the log of the last session and begins a new one. Fails when another game that still runs writes there.
        /// </summary>
        /// <param name="before">What KSP wrote before this mod was there</param>
        public void Start(IEnumerable<string> before)
        {
            Directory.CreateDirectory(_folder);
            var endedBadly = File.Exists(PathOf(Open));
            _open = new FileStream(PathOf(Open), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            try
            {
                Begin(before);
                LastEndedBadly = endedBadly;
            }
            catch (Exception)
            {
                _open.Dispose();
                if (!endedBadly) File.Delete(PathOf(Open));
                throw;
            }

            new Thread(WriteAll) { IsBackground = true, Name = "LMP session log" }.Start();
        }

        private void Begin(IEnumerable<string> before)
        {
            if (File.Exists(PathOf(First)))
            {
                foreach (var file in new[] { First, Middle, End })
                {
                    File.Delete(PathOf(Last + file));
                    if (File.Exists(PathOf(file))) File.Move(PathOf(file), PathOf(Last + file));
                }
            }

            LastBegan = TimeIn(LogEnd.Read(PathOf(Last + First), long.MaxValue).FirstOrDefault());
            _file = Create(First);
            _file.WriteLine(Title + DateTimeOffset.Now.ToString(TimeFormat, CultureInfo.InvariantCulture));
            foreach (var line in before) _file.WriteLine(line);
            _file.Flush();
        }

        private static DateTimeOffset? TimeIn(string title) =>
            title != null && title.StartsWith(Title, StringComparison.Ordinal) && DateTimeOffset.TryParseExact(title.Substring(Title.Length), TimeFormat,
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : (DateTimeOffset?)null;

        /// <summary>
        /// From any thread. Only remembers the text, another thread writes it.
        /// </summary>
        /// <param name="kind">As in KSP.log, for example LOG or EXC</param>
        /// <param name="trace">Can be empty</param>
        public void Write(string kind, string text, string trace)
        {
            if (Interlocked.Read(ref _said) - Interlocked.Read(ref _written) > MostWaiting)
            {
                Interlocked.Increment(ref _leftOut);
                return;
            }

            _waiting.Enqueue(new Entry { Time = DateTime.Now, Kind = kind, Text = text, Trace = trace });
            Interlocked.Increment(ref _said);
        }

        /// <summary>
        /// Waits until all that was said before is in the file
        /// </summary>
        public void Flush(TimeSpan patience)
        {
            var said = Interlocked.Read(ref _said);
            var end = DateTime.UtcNow + patience;
            while (Interlocked.Read(ref _written) < said && DateTime.UtcNow < end) Thread.Sleep(10);
        }

        /// <summary>
        /// The game ends as it should. What comes after this is still written.
        /// </summary>
        public void EndsWell()
        {
            Flush(TimeSpan.FromSeconds(1));
            _open.Dispose();
            File.Delete(PathOf(Open));
        }

        private StreamWriter Create(string file, FileMode mode = FileMode.Create) =>
            new StreamWriter(new FileStream(PathOf(file), mode, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));

        private void WriteAll()
        {
            while (true)
            {
                Thread.Sleep(200);
                try
                {
                    WriteWaiting();
                }
                catch (Exception)
                {
                    // The disk is full, or a virus scanner holds the file. Saying so would write to this log again.
                    Close();
                }
            }
        }

        private void WriteWaiting()
        {
            if (_waiting.IsEmpty) return;
            if (_file == null) _file = Create(_part == 1 ? First : End, FileMode.Append);
            var written = 0;
            try
            {
                while (_waiting.TryDequeue(out var entry))
                {
                    written++;
                    _file.WriteLine($"[{entry.Kind} {entry.Time.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)}] {entry.Text}");
                    if (!string.IsNullOrEmpty(entry.Trace)) _file.WriteLine("\t" + entry.Trace.TrimEnd().Replace("\n", "\n\t"));
                    if (_file.BaseStream.Position > (_part == 1 ? _beginBytes : _endBytes)) NextFile();
                }

                var leftOut = Interlocked.Exchange(ref _leftOut, 0);
                if (leftOut > 0) _file.WriteLine($"----- {leftOut} lines came faster than they could be written -----");
                _file.Flush();
            }
            finally
            {
                Interlocked.Add(ref _written, written);
            }
        }

        private void Close()
        {
            try
            {
                _file?.Dispose();
            }
            catch (Exception)
            {
                // What is still in the buffer cannot be written. The file is closed anyway.
            }

            _file = null;
        }

        private void NextFile()
        {
            _file.Dispose();
            _file = null;
            if (_part++ > 1)
            {
                File.Delete(PathOf(Middle));
                File.Move(PathOf(End), PathOf(Middle));
            }

            _file = Create(End);
            _file.WriteLine($"----- part {_part} of the log -----");
        }

        /// <summary>
        /// The beginning of the log, and so much of its end
        /// </summary>
        /// <param name="last">Of the session before this one</param>
        public IEnumerable<string> Read(bool last, long bytes)
        {
            var prefix = last ? Last : "";
            var end = new FileInfo(PathOf(prefix + End));
            var ofMiddle = end.Exists ? bytes - end.Length : 0;
            var lines = LogEnd.Read(PathOf(prefix + First), long.MaxValue);
            if (ofMiddle > 0) lines = lines.Concat(LogEnd.Read(PathOf(prefix + Middle), ofMiddle));
            return end.Exists ? lines.Concat(LogEnd.Read(end.FullName, bytes)) : lines;
        }
    }
}
