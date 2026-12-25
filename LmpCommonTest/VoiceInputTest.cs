using LmpCommon.Voice;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommonTest
{
    /// <summary>
    /// What of the microphone goes to the others, and what happens when it is gone or refused. Every sample is the time at which it was heard.
    /// </summary>
    [TestClass]
    public class VoiceInputTest
    {
        private const int Rate = 1000;

        private class Clockwork : IMicrophone
        {
            public double Now, Read;
            public double? StandsStillFrom;
            public double BeginsAfter;
            public bool Refuses;
            public List<string> PluggedIn = new List<string> { "Webcam", "Headset" };
            public List<(double Time, string Name)> Tries = new List<(double, string)>();
            private string _open;
            private double _openedAt;

            public string[] Names => PluggedIn.ToArray();
            public bool IsOpen => _open != null && (_open == "" ? PluggedIn.Count > 0 : PluggedIn.Contains(_open));
            public string Open_ => _open;
            public int Rate => VoiceInputTest.Rate;
            private double End => Math.Max(_openedAt, Now < _openedAt + BeginsAfter ? 0 : Math.Min(Now, StandsStillFrom ?? Now));
            public int Position => (int)Math.Round(End * Rate) % Rate;

            public MicrophoneAnswer Open(string name)
            {
                if (name == "" ? PluggedIn.Count == 0 : !PluggedIn.Contains(name)) return MicrophoneAnswer.Missing;
                Tries.Add((Now, name));
                if (Refuses) return MicrophoneAnswer.Refused;
                _open = name;
                Read = _openedAt = Now;
                if (StandsStillFrom < Now) StandsStillFrom = null;
                return MicrophoneAnswer.Opened;
            }

            public void Close() => _open = null;
            public void Skip() => Read = End;

            bool IMicrophone.Read(float[] buffer)
            {
                // Like the clip of one second that Unity records into
                Read = Math.Max(Read, End - 1);
                if (End < Read + (double)buffer.Length / Rate - 1e-9) return false;
                for (var i = 0; i < buffer.Length; i++) buffer[i] = (float)(Read + (double)i / Rate);
                Read += (double)buffer.Length / Rate;
                return true;
            }
        }

        private class Tape : IRecorder
        {
            public readonly List<(float Heard, bool OnlyMyAgency)> Sent = new List<(float, bool)>();
            public int Ends;
            public float Decibels => 0;
            public bool Sends { get; private set; }
            public bool HasFailed { get; set; }
            public float[] NewPiece() => new float[Rate / 100];
            public void Discard(float[] samples) { }

            public void Add(float[] samples, float? threshold, bool onlyMyAgency)
            {
                Sent.AddRange(samples.Select(s => (s, onlyMyAgency)));
                Sends = true;
            }

            public void EndSpeech()
            {
                Ends++;
                Sends = false;
            }

            public void Stop() { }
        }

        private readonly Clockwork _microphone = new Clockwork();
        private readonly Tape _tape = new Tape();
        private readonly List<string> _log = new List<string>();
        private VoiceInput _input;
        private VoiceWishes _wishes = new VoiceWishes { Microphone = "", HasFocus = true };

        [TestInitialize]
        public void Begin() => _input = new VoiceInput(_microphone, _ => _tape, _log.Add);

        /// <summary>
        /// 50 frames per second until then
        /// </summary>
        private void PlayUntil(double time)
        {
            while (_microphone.Now < time - 1e-9) Frame(Math.Min(time, _microphone.Now + 0.02));
        }

        private void Frame(double time)
        {
            _microphone.Now = time;
            _input.Update(time, _wishes);
        }

        private IEnumerable<float> Heard => _tape.Sent.Select(s => s.Heard);

        [TestMethod]
        public void OnlyWhatIsSaidWithTheKeyIsSent()
        {
            PlayUntil(2);
            Assert.IsTrue(_input.IsOpen && !_input.IsSending);
            _wishes.HoldsKey = true;
            PlayUntil(3);
            Assert.IsTrue(_input.IsSending);
            _wishes.HoldsKey = false;
            PlayUntil(4);
            Assert.IsFalse(_input.IsSending);
            Assert.AreEqual(2.0, Heard.Min(), 0.021);
            Assert.AreEqual(3 + VoiceInput.SecondsAfterKey, Heard.Max(), 0.021);
            Assert.AreEqual(1, _tape.Ends);
        }

        [TestMethod]
        public void TheMicrophoneIsClosedWhenTheRecorderCannotStart()
        {
            _input = new VoiceInput(_microphone, _ => throw new InvalidOperationException(), _log.Add);
            Assert.ThrowsException<InvalidOperationException>(() => Frame(1));
            Assert.IsFalse(_microphone.IsOpen);
        }

        /// <summary>
        /// The game stands still while it loads something, and the player presses the key before it goes on.
        /// </summary>
        [TestMethod]
        public void WhatWasSaidBeforeTheKeyWhileTheGameStoodStillIsNotSent()
        {
            foreach (var open in new[] { false, true })
            {
                _wishes = new VoiceWishes { Microphone = "", HasFocus = true };
                var start = Math.Ceiling(_microphone.Now) + 2;
                PlayUntil(start);
                _tape.Sent.Clear();
                _wishes.HoldsKey = !open;
                _wishes.OpenMicrophone = open;
                Frame(start + 0.95);
                PlayUntil(start + 2);
                Assert.IsTrue(_input.IsSending);
                Assert.IsTrue(Heard.Min() >= start + 0.94, $"open {open}: sends what was said {start + 0.95 - Heard.Min():F2} s before");
            }
        }

        [TestMethod]
        public void WhoTalksAlreadyIsHeardWhenTheGameStoodStill()
        {
            _wishes.HoldsKey = true;
            PlayUntil(2);
            Frame(2.9);
            PlayUntil(3);
            Assert.AreEqual((3.0 - 0.02) * Rate, Heard.Count(), 0.03 * Rate);
        }

        [TestMethod]
        public void NothingIsSentWhileTheGameIsInTheBackground()
        {
            foreach (var open in new[] { false, true })
            {
                var start = Math.Ceiling(_microphone.Now) + 1;
                _wishes = new VoiceWishes { Microphone = "", HasFocus = true, HoldsKey = !open, OpenMicrophone = open };
                PlayUntil(start);
                _wishes.HasFocus = false;
                PlayUntil(start + 1);
                Assert.IsFalse(_input.IsSending);
                Assert.IsTrue(_input.IsOpen, "opening it again takes too long");
                // The game stands still in the background and shows it for one frame only.
                Frame(start + 1.9);
                _wishes.HasFocus = true;
                PlayUntil(start + 3);
                Assert.IsTrue(_input.IsSending);
                Assert.IsFalse(Heard.Any(h => h > start && h < start + 1.89), $"open {open}");
                Assert.IsTrue(Heard.Any(h => h > start + 2));
            }
        }

        [TestMethod]
        public void NoOtherMicrophoneTakesThePlaceOfTheChosenOne()
        {
            _wishes.Microphone = "Headset";
            _wishes.HoldsKey = true;
            _microphone.PluggedIn = new List<string> { "Webcam" };
            PlayUntil(20);
            Assert.IsFalse(_input.IsOpen || _input.IsSending);
            Assert.AreEqual(MicrophoneProblem.Missing, _input.Problem);

            _microphone.PluggedIn.Add("Headset");
            PlayUntil(26);
            Assert.AreEqual("Headset", _microphone.Open_);
            Assert.AreEqual(MicrophoneProblem.None, _input.Problem);

            _microphone.PluggedIn.Remove("Headset");
            PlayUntil(200);
            Assert.IsFalse(_input.IsOpen || _input.IsSending);
            Assert.AreEqual(MicrophoneProblem.Missing, _input.Problem);
            _microphone.PluggedIn.Add("Headset");
            PlayUntil(206);
            Assert.IsTrue(_input.IsSending);
            Assert.IsFalse(_microphone.Tries.Any(t => t.Name != "Headset"));

            _wishes.Microphone = "";
            PlayUntil(207);
            Assert.AreEqual("", _microphone.Open_, "another choice counts at once");
        }

        [TestMethod]
        public void AMicrophoneThatStandsStillIsOpenedAgainAndTheSignIsHonest()
        {
            _wishes.HoldsKey = true;
            PlayUntil(10);
            _microphone.StandsStillFrom = 10;
            PlayUntil(10.4);
            Assert.IsFalse(_input.IsSending, "nothing is recorded");
            PlayUntil(11.2);
            Assert.AreEqual(2, _microphone.Tries.Count);
            PlayUntil(12);
            Assert.IsTrue(_input.IsSending);
        }

        [TestMethod]
        public void AHeadsetWithoutWiresGetsTheTimeItNeeds()
        {
            _microphone.BeginsAfter = 4;
            _wishes.HoldsKey = true;
            PlayUntil(3.9);
            Assert.IsFalse(_input.IsSending);
            PlayUntil(5);
            Assert.IsTrue(_input.IsSending);
            Assert.AreEqual(1, _microphone.Tries.Count);
            Assert.AreEqual(0, _log.Count);
        }

        [TestMethod]
        public void ARefusedMicrophoneIsTriedMoreAndMoreSeldom()
        {
            _microphone.Refuses = true;
            PlayUntil(1500);
            var waits = _microphone.Tries.Zip(_microphone.Tries.Skip(1), (a, b) => Math.Round(b.Time - a.Time)).ToArray();
            CollectionAssert.AreEqual(new double[] { 5, 10, 20, 40, 80, 160, 300, 300, 300 }, waits, string.Join(" ", waits));
            Assert.AreEqual(1, _log.Count);
            Assert.AreEqual(MicrophoneProblem.Silent, _input.Problem);

            _microphone.Refuses = false;
            PlayUntil(1900);
            Assert.AreEqual(MicrophoneProblem.None, _input.Problem);
            var tries = _microphone.Tries.Count;
            _microphone.StandsStillFrom = 1900;
            PlayUntil(1902);
            Assert.AreEqual(tries + 1, _microphone.Tries.Count, "after it has worked it is tried soon again");
        }

        [TestMethod]
        public void OneThatOpensButGivesNothingCountsAsRefused()
        {
            _microphone.BeginsAfter = double.MaxValue;
            _wishes.HoldsKey = true;
            PlayUntil(200);
            Assert.IsFalse(_input.IsSending);
            Assert.AreEqual(MicrophoneProblem.Silent, _input.Problem);
            Assert.AreEqual(1, _log.Count);
            Assert.IsTrue(_microphone.Tries.Count < 8, $"{_microphone.Tries.Count} tries");
        }

        [TestMethod]
        public void AFailedRecorderDoesNotStartAgainInEveryFrame()
        {
            _tape.HasFailed = true;
            PlayUntil(20);
            Assert.IsTrue(_microphone.Tries.Count <= 3, $"{_microphone.Tries.Count} tries");
        }

        [TestMethod]
        public void WhatIsForTheOwnAgencyStaysThere()
        {
            _wishes.HoldsKey = true;
            _wishes.OnlyMyAgency = true;
            PlayUntil(2);
            _wishes.OnlyMyAgency = false;
            PlayUntil(3);
            Assert.AreEqual(1, _tape.Ends, "a message never has a frame of both");
            Assert.IsTrue(_tape.Sent.Where(s => s.Heard < 1.99).All(s => s.OnlyMyAgency));
            Assert.IsTrue(_tape.Sent.Where(s => s.Heard > 2.03).All(s => !s.OnlyMyAgency));
        }
    }
}
