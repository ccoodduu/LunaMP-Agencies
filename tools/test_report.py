"""Tests of report.py: python3 tools/test_report.py"""
import io
import unittest
import zipfile
from pathlib import Path
from tempfile import TemporaryDirectory

import report


def packed(files):
    stream = io.BytesIO()
    with zipfile.ZipFile(stream, "w", zipfile.ZIP_DEFLATED) as archive:
        for name, content in files.items():
            archive.writestr(name, content)
    return stream.getvalue()


SERVER = {
    "about.txt": "part of: the server\ntime: 2026-12-27 00:00:20.000 +00:00\nbuild: v1\n",
    "server.log": "[23:59:58][LMP]: New client Connection from <address 1>\n[00:00:05][Error]: Something\n   at A.B()\n[00:00:09][Debug]: Bob sent Connection end message\n"}
# The clock of this computer is 90 s behind, and it is an hour east of the server.
ANNA = {
    "about.txt": "part of: the game of Anna\ntime: 2026-12-27 00:58:50.000 +01:00\nbuild: v1, x\nclock of the server is ahead by: 90.000 s\n",
    "KSP.log": "LMP's copy of KSP.log. 2026-12-27 00:58:00 +01:00\n[LOG 00:58:29.000] [LMP][HEARTBEAT] tick\n[EXC 00:58:33.500] NullReferenceException: 7\n\tC.D ()\n"
               "[EXC 00:58:34.500] NullReferenceException: 8\n\tC.D ()\n[LOG 00:58:49.000] [LMP]: The game goes on\n",
    "last-KSP.log": "LMP's copy of KSP.log. 2026-12-25 23:59:59 +01:00\n[LOG 23:59:50.000] Log initiated\n[LOG 00:10:00.000] the last words\n",
    "mods.txt": "ReStock\nX/x.dll, version 1.0, abc\nY/y.dll, version 2.0, abc\n"}
BOB = {
    "about.txt": "part of: the game of Bob\ntime: 2026-12-27 00:00:20.000 +00:00\nbuild: v1, x\nTHE GAME STANDS STILL: it hangs or loads\n",
    "KSP.log": "[LOG 00.00.03.000] in another country\n",
    "mods.txt": "ReStock\nX/x.dll, version 1.0, abc\nY/y.dll, version 2.1, def\n"}


class ReportTest(unittest.TestCase):
    def setUp(self):
        folder = TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.path = Path(folder.name) / "report.zip"
        self.path.write_bytes(packed({"report.txt": "asked by: Anna", "server.zip": packed(SERVER), "game Anna.zip": packed(ANNA), "game Bob.zip": packed(BOB)}))

    def test_all_logs_are_in_the_time_of_the_server(self):
        _, _, timeline = report.open_report(self.path)
        self.assertEqual([
            ("25 23:01:20", "game Anna, session before"), ("25 23:11:30", "game Anna, session before"), ("26 23:59:58", "server"), ("26 23:59:59", "game Anna"), ("27 00:00:03", "game Bob"), ("27 00:00:03", "game Anna"),
            ("27 00:00:04", "game Anna"), ("27 00:00:05", "server"), ("27 00:00:09", "server"), ("27 00:00:19", "game Anna")],
            [(f"{e.time:%d %H:%M:%S}", e.source) for e in timeline])
        self.assertEqual("Something\n   at A.B()", timeline[7].text)

    def test_the_overview_says_what_went_wrong(self):
        text = "\n".join(report.overview(*report.open_report(self.path)))
        for expected in ("asked by: Anna", "00:00:03.500 to 00:00:04.500, 2 times  NullReferenceException: 7", "00:00:05.000  Something", "THE GAME STANDS STILL",
                         "Y/y.dll: game Anna version 2.0, abc; game Bob version 2.1, def", "game Anna stood still\n  00:00:04.500  for 14 s",
                         "00:00:09.000  server: Bob sent Connection end message"):
            self.assertIn(expected, text)
        self.assertNotIn("X/x.dll", text)
        self.assertNotIn("BUILDS DIFFER", text)

    def test_nothing_is_written_beside_the_folder(self):
        files = report.read(zipfile.ZipFile(io.BytesIO(packed({"../../evil.txt": "x", "..\\worse.txt": "x", "/etc/passwd": "x"}))), [100])
        self.assertEqual({"evil.txt", "worse.txt", "passwd"}, set(files))

    def test_a_zip_that_would_fill_the_disk_is_not_unpacked(self):
        half = b"0" * (report.MOST // 8)
        self.path.write_bytes(packed({f"game {i}.zip": packed({f"{n}.txt": half for n in range(3)}) for i in range(4)}))
        self.assertLess(self.path.stat().st_size, 2 << 20)
        with self.assertRaises(report.TooLarge):
            report.open_report(self.path)


if __name__ == "__main__":
    unittest.main()
