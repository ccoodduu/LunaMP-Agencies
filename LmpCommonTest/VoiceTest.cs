using Lidgren.Network;
using LmpClient.Systems.Voice;
using LmpCommon.Message;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Settings;
using LmpCommon.Message.Data.Voice;
using LmpCommon.Message.Interface;
using LmpCommon.Voice;
using LmpTestHarness;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommonTest
{
    /// <summary>
    /// A generated tone goes the way of a voice: recorder, codec, message, buffer, mixer. Only the ears are missing.
    /// </summary>
    [TestClass]
    public class VoiceTest
    {
        private const int Rate = VoiceFormat.SampleRate;
        private const double Amplitude = 0.2;

        #region Codec and recorder

        [TestMethod]
        public void TheCodecKeepsTheToneAndStaysSmall()
        {
            var encoder = new OpusVoiceEncoder();
            var decoder = new OpusVoiceDecoder();
            var tone = new Tone(Rate, Amplitude);
            var frame = new float[VoiceFormat.FrameSamples];
            var heard = new List<float>();
            var sizes = new List<int>();
            for (var i = 0; i < 200; i++)
            {
                tone.Fill(frame);
                var bytes = encoder.Encode(frame);
                sizes.Add(bytes.Length);
                Assert.IsTrue(decoder.Decode(bytes, frame));
                if (i >= 100) heard.AddRange(frame);
            }

            Assert.AreEqual(Amplitude, Loudness(heard, Tone.LowHz), 0.05);
            Assert.AreEqual(Amplitude, Loudness(heard, Tone.HighHz), 0.05);
            Assert.IsTrue(sizes.Average() < 45, $"{sizes.Average()} bytes per frame");

            var random = new Random(1);
            for (var i = 0; i < 200; i++)
            {
                for (var s = 0; s < frame.Length; s++) frame[s] = (float)(random.NextDouble() * 2 - 1);
                Assert.IsTrue(encoder.Encode(frame).Length <= VoiceFormat.MaxFrameBytes, "the loudest noise");
            }
        }

        /// <summary>
        /// KSP stands still while it collects garbage, and at 80 KB for each frame that somebody says it did so several times as often.
        /// </summary>
        [TestMethod]
        public void TalkingMakesLittleGarbage()
        {
            var encoder = new OpusVoiceEncoder();
            var decoder = new OpusVoiceDecoder();
            var tone = new Tone(Rate, Amplitude);
            var frame = new float[VoiceFormat.FrameSamples];
            var samples = new float[VoiceFormat.FrameSamples];
            const int frames = 500;
            long before = 0;
            for (var i = -50; i < frames; i++)
            {
                if (i == 0) before = GC.GetAllocatedBytesForCurrentThread();
                tone.Fill(frame, i % 100 < 50);
                Assert.IsTrue(decoder.Decode(encoder.Encode(frame), samples));
            }

            var perFrame = (GC.GetAllocatedBytesForCurrentThread() - before) / frames;
            Assert.IsTrue(perFrame < 10_000, $"{perFrame} bytes for each frame");
        }

        [TestMethod]
        public void ABrokenFrameIsRefusedAndTheNextOneIsHeard()
        {
            var random = new Random(3);
            var decoder = new OpusVoiceDecoder();
            var samples = new float[VoiceFormat.FrameSamples];
            for (var i = 0; i < 5000; i++)
            {
                var garbage = new byte[1 + random.Next(VoiceFormat.MaxFrameBytes)];
                random.NextBytes(garbage);
                if (decoder.Decode(garbage, samples)) Assert.IsTrue(samples.All(s => Math.Abs(s) < 10), "a loud bang");
            }

            var encoder = new OpusVoiceEncoder();
            var tone = new Tone(Rate, Amplitude);
            for (var i = 0; i < 50; i++)
            {
                tone.Fill(samples);
                Assert.IsTrue(decoder.Decode(encoder.Encode(samples), samples));
            }

            Assert.AreEqual(Amplitude, Loudness(samples, Tone.HighHz), 0.06);
        }

        [TestMethod]
        public void MicrophonesOfEveryRateGiveTheSameTone()
        {
            foreach (var rate in new[] { 8000, 16000, 44100, 48000, 96000 })
            {
                var heard = new List<float>();
                var decoder = new OpusVoiceDecoder();
                var next = -1;
                var recorder = new VoiceRecorder(new OpusVoiceEncoder(), (number, begins, frames) =>
                {
                    Assert.AreEqual(next == -1, begins);
                    if (next != -1) Assert.AreEqual((ushort)next, number);
                    next = (ushort)(number + frames.Length);
                    foreach (var frame in frames)
                    {
                        var samples = new float[VoiceFormat.FrameSamples];
                        Assert.IsTrue(decoder.Decode(frame, samples));
                        heard.AddRange(samples);
                    }
                }, ushort.MaxValue - 10);
                var tone = new Tone(rate, Amplitude);
                var piece = new float[rate / 100];
                for (var i = 0; i < 200; i++)
                {
                    tone.Fill(piece);
                    recorder.Add(piece, piece.Length, rate, null);
                }

                recorder.End();
                Assert.AreEqual(2.0, (double)heard.Count / Rate, 0.05, $"{rate} Hz");
                Assert.AreEqual(Amplitude, Loudness(heard.Skip(Rate).Take(Rate / 2).ToList(), Tone.HighHz), 0.05, $"{rate} Hz");
            }
        }

        [TestMethod]
        public void AnOpenMicrophoneSendsOnlySpeech()
        {
            var sent = new List<(ushort Number, bool Begins, int Frames)>();
            var recorder = new VoiceRecorder(new OpusVoiceEncoder(), (number, begins, frames) => sent.Add((number, begins, frames.Length)), 5);
            void Say(double amplitude, int frames)
            {
                var piece = new float[VoiceFormat.FrameSamples * frames];
                new Tone(Rate, amplitude).Fill(piece);
                recorder.Add(piece, piece.Length, Rate, -40);
            }

            Say(0.001, 50);
            Assert.AreEqual(0, sent.Count, "the noise of a fan");
            Assert.AreEqual(-60, recorder.Decibels, 1);
            Assert.IsFalse(recorder.Sends);

            Say(0.1, 50);
            Assert.IsTrue(recorder.Sends);
            Say(0.001, 50);
            Assert.IsFalse(recorder.Sends);
            Say(0.1, 10);
            recorder.End();

            Assert.AreEqual(2, sent.Count(s => s.Begins));
            var second = sent.FindLastIndex(s => s.Begins);
            Assert.AreEqual(VoiceRecorder.Head + 50 + VoiceRecorder.Tail, sent.Take(second).Sum(s => s.Frames));
            Assert.AreEqual(VoiceRecorder.Head + 10, sent.Skip(second).Sum(s => s.Frames));
            var expected = 5;
            foreach (var message in sent)
            {
                Assert.AreEqual(expected, message.Number);
                expected += message.Frames;
            }
        }

        #endregion

        #region Buffer

        /// <summary>
        /// The frames as numbers, 0 for silence. At every step one frame is played, after those that arrive at that step.
        /// </summary>
        private static List<int> Play(JitterBuffer buffer, int steps, Dictionary<int, int[]> arrivals, params int[] begins)
        {
            var played = new List<int>();
            for (var step = 0; step < steps; step++)
            {
                if (arrivals.TryGetValue(step, out var numbers))
                    foreach (var number in numbers) buffer.Push((ushort)number, begins.Contains(number), BitConverter.GetBytes(number));
                var frame = buffer.Pop();
                played.Add(frame == null ? 0 : BitConverter.ToInt32(frame));
            }

            return played;
        }

        private static List<int> Trim(IEnumerable<int> played) => played.SkipWhile(p => p == 0).Reverse().SkipWhile(p => p == 0).Reverse().ToList();

        [TestMethod]
        public void MessagesInOrderPlayWithoutAGap()
        {
            // Over the end of the numbers, too
            var first = ushort.MaxValue - 20;
            var arrivals = Enumerable.Range(0, 50).ToDictionary(i => i * 2, i => new[] { first + i * 2, first + i * 2 + 1 });
            var buffer = new JitterBuffer();
            var played = Play(buffer, 120, arrivals, first);
            CollectionAssert.AreEqual(Enumerable.Range(first, 100).ToList(), Trim(played));
            Assert.IsTrue(played.TakeWhile(p => p == 0).Count() <= JitterBuffer.ShortestDelay);
            Assert.AreEqual(JitterBuffer.ShortestDelay, buffer.Delay);
        }

        [TestMethod]
        public void ALostMessageIsSilenceAndNothingMoves()
        {
            var arrivals = Enumerable.Range(0, 20).Where(i => i != 7).ToDictionary(i => i * 2, i => new[] { 100 + i * 2, 101 + i * 2 });
            var played = Trim(Play(new JitterBuffer(), 60, arrivals, 100));
            CollectionAssert.AreEqual(Enumerable.Range(100, 40).Select(n => n == 114 || n == 115 ? 0 : n).ToList(), played);
        }

        /// <summary>
        /// Waiting longer does not bring back what is lost, so it would only make the talk slower.
        /// </summary>
        [TestMethod]
        public void LostMessagesDoNotMakeTheBufferWaitLonger()
        {
            // The first one was faster than the others, so less than usual is waiting in the buffer.
            var arrivals = Enumerable.Range(0, 200).Where(i => i % 7 != 3).ToDictionary(i => i == 0 ? 0 : i * 2 + 2, i => new[] { 100 + i * 2, 101 + i * 2 });
            var buffer = new JitterBuffer();
            var played = Play(buffer, 420, arrivals, 100);
            Assert.AreEqual(JitterBuffer.ShortestDelay, buffer.Delay);
            Assert.AreEqual(arrivals.Count * 2, played.Count(p => p != 0));
        }

        [TestMethod]
        public void MessagesInTheWrongOrderAreSorted()
        {
            var arrivals = new Dictionary<int, int[]> { [0] = new[] { 102, 103 }, [1] = new[] { 100, 101 }, [4] = new[] { 106, 107 }, [5] = new[] { 104, 105, 105, 101 } };
            CollectionAssert.AreEqual(Enumerable.Range(100, 8).ToList(), Trim(Play(new JitterBuffer(), 20, arrivals, 100)));
        }

        [TestMethod]
        public void OneLateMessageMakesTheBufferWaitLonger()
        {
            // Every tenth message comes 100 ms late.
            var arrivals = new Dictionary<int, int[]>();
            for (var i = 0; i < 200; i++)
            {
                var step = i * 2 + (i % 10 == 9 ? 5 : 0);
                var both = new[] { 100 + i * 2, 101 + i * 2 };
                arrivals[step] = arrivals.TryGetValue(step, out var others) ? others.Concat(both).ToArray() : both;
            }

            var buffer = new JitterBuffer();
            var played = Trim(Play(buffer, 420, arrivals, 100));
            Assert.IsTrue(played.Take(150).Contains(0));
            Assert.IsFalse(played.Skip(150).Contains(0), "gaps go on: " + string.Join(" ", played));
            Assert.IsTrue(buffer.Delay > 5 && buffer.Delay < JitterBuffer.LongestDelay, $"{buffer.Delay}");
            CollectionAssert.AreEqual(played.Where(p => p != 0).OrderBy(p => p).ToList(), played.Where(p => p != 0).ToList());
        }

        /// <summary>
        /// The speaker's game stands still for 240 ms, for example while it loads something. What the microphone heard meanwhile comes at the end.
        /// </summary>
        [TestMethod]
        public void OneHitchOfTheOtherGameDoesNotDelayTheRest()
        {
            var arrivals = Enumerable.Range(0, 200).GroupBy(i => i >= 50 && i < 56 ? 112 : i * 2)
                .ToDictionary(g => g.Key, g => g.SelectMany(i => new[] { 100 + i * 2, 101 + i * 2 }).ToArray());
            var buffer = new JitterBuffer();
            var played = Play(buffer, 420, arrivals, 100);
            Assert.IsTrue(buffer.Delay <= JitterBuffer.ShortestDelay + 1, $"{buffer.Delay}");
            var late = played.Select((number, step) => number == 0 ? 0 : step - (number - 100)).ToList();
            Assert.IsTrue(late[330] <= late[90] + 1, $"{late[90]} frames late before and {late[330]} after");
        }

        [TestMethod]
        public void WhatCameAllAtOnceDoesNotDelayTheRest()
        {
            var arrivals = Enumerable.Range(25, 200).ToDictionary(i => i * 2, i => new[] { 100 + i * 2, 101 + i * 2 });
            arrivals[50] = Enumerable.Range(100, 52).ToArray();
            var played = Play(new JitterBuffer(), 450, arrivals, 100);
            var late = played.Select((number, step) => number == 0 ? 0 : step - (number - 100)).Skip(60).Take(300).ToList();
            Assert.IsTrue(late.First() <= JitterBuffer.ShortestDelay + JitterBuffer.MostAhead);
            Assert.IsTrue(late.Last() <= JitterBuffer.ShortestDelay + 1, $"still {late.Last()} frames late");
        }

        [TestMethod]
        public void ShortAndLaterWordsArePlayedToo()
        {
            var arrivals = new Dictionary<int, int[]> { [0] = new[] { 100 }, [20] = new[] { 101, 102 }, [100] = new[] { 40000 }, [140] = new[] { 3 } };
            var buffer = new JitterBuffer();
            CollectionAssert.AreEqual(new[] { 100, 101, 102, 40000, 3 }, Play(buffer, 200, arrivals, 100, 101, 40000, 3).Where(p => p != 0).ToArray());
            Assert.AreEqual(JitterBuffer.ShortestDelay, buffer.Delay, "a pause between two sentences is no delay");
        }

        #endregion

        #region Places

        [TestMethod]
        public void AVoiceIsLouderWhenClose()
        {
            var levels = new[] { 0f, 2, 5, 10, 20, 30, 500 }.Select(d => VoiceRules.Together(d, 0).Level).ToArray();
            Assert.AreEqual(1, levels[0]);
            Assert.AreEqual(1, levels[1]);
            for (var i = 2; i < 6; i++) Assert.IsTrue(levels[i] < levels[i - 1], string.Join(" ", levels));
            Assert.AreEqual(VoicePlace.OnRadio.Level, levels[5], 0.001f, "no jump where the radio takes over");
            Assert.AreEqual(levels[5], levels[6], "aboard a long vessel");
            Assert.IsTrue(VoicePlace.OnRadio.Radio && !VoiceRules.Together(5, 0).Radio);

            Assert.AreEqual(0, VoiceRules.Together(5, 0).Pan);
            Assert.IsTrue(VoiceRules.Together(5, 4).Pan > 0.5f && VoiceRules.Together(5, -4).Pan < -0.5f);
            Assert.IsTrue(VoiceRules.Together(5, 5).Pan < 1, "the other ear hears it too");
            Assert.IsTrue(VoiceRules.Together(0.1f, 0.1f).Pan < 0.1f, "in the same place");
        }

        [TestMethod]
        public void OnFootTheRadioTakesOverABitLater()
        {
            Assert.IsTrue(VoiceRules.AreTogether(false, 29, false));
            Assert.IsFalse(VoiceRules.AreTogether(false, 32, false));
            Assert.IsTrue(VoiceRules.AreTogether(false, 32, true));
            Assert.IsFalse(VoiceRules.AreTogether(false, 34, true));
            Assert.IsTrue(VoiceRules.AreTogether(true, 200, false));
        }

        #endregion

        #region Mixer

        /// <summary>
        /// Somebody speaks for some seconds. The messages take the given time in milliseconds, or are lost. Returns what the sound card gets.
        /// </summary>
        private static List<float> Listen(double seconds, VoicePlace place, float volume = 1, int rate = Rate, int channels = 2, Func<int, double?> delay = null)
        {
            var mixer = new VoiceMixer(() => new OpusVoiceDecoder(), _ => volume);
            var speakers = new List<string>();
            var underWay = new List<(double Arrival, ushort Number, bool Begins, byte[][] Frames)>();
            double now = 0;
            var count = 0;
            var recorder = new VoiceRecorder(new OpusVoiceEncoder(), (number, begins, frames) =>
            {
                if ((delay == null ? 0 : delay(count++)) is double way) underWay.Add((now + way / 1000, number, begins, frames));
            }, 7);
            var tone = new Tone(Rate, Amplitude);
            var said = new float[Rate / 100];
            var buffer = new float[rate / 50 * channels];
            var heard = new List<float>();
            for (var step = 0; step < seconds * 100; step++)
            {
                now = step / 100.0;
                tone.Fill(said);
                recorder.Add(said, said.Length, Rate, null);
                foreach (var message in underWay.Where(m => m.Arrival <= now).OrderBy(m => m.Arrival).ToList())
                {
                    underWay.Remove(message);
                    mixer.Receive("Ann", message.Number, message.Begins, message.Frames);
                }

                mixer.Update(_ => place, speakers);
                if (step % 2 == 0) continue;
                mixer.Read(buffer, channels, rate);
                heard.AddRange(buffer);
            }

            Assert.AreEqual(volume > 0, speakers.Contains("Ann"));
            return heard;
        }

        private static double Loudness(IReadOnlyList<float> samples, double hertz, int channel = 0, int channels = 1, int rate = Rate) =>
            Tone.AmplitudeOf(hertz, samples.ToArray(), channel, channels, rate);

        private static List<float> SecondHalf(List<float> samples) => samples.Skip(samples.Count / 2).ToList();

        [TestMethod]
        public void NearFarAndRadioSoundDifferent()
        {
            foreach (var rate in new[] { 44100, 48000 })
            {
                double High(List<float> s, int channel = 0) => Loudness(s, Tone.HighHz, channel, 2, rate);
                double Low(List<float> s) => Loudness(s, Tone.LowHz, 0, 2, rate);

                var near = SecondHalf(Listen(4, VoiceRules.Together(1, 0), rate: rate));
                var far = SecondHalf(Listen(4, VoiceRules.Together(28, 0), rate: rate));
                var right = SecondHalf(Listen(4, VoiceRules.Together(5, 5), rate: rate));
                var radio = SecondHalf(Listen(4, VoicePlace.OnRadio, rate: rate));

                Assert.AreEqual(Amplitude, High(near), 0.05);
                Assert.AreEqual(High(near, 1), High(near), 0.001);
                Assert.AreEqual(0.4, High(far) / High(near), 0.05);
                Assert.IsTrue(High(right, 1) > 2 * High(right));
                Assert.AreEqual(0.4, High(radio) / High(near), 0.05);
                Assert.AreEqual(1, Low(near) / High(near), 0.3);
                Assert.IsTrue(Low(radio) < 0.35 * High(radio), $"{Low(radio)} of {High(radio)}");
            }
        }

        [TestMethod]
        public void EveryPlayerHasAVolumeAndCanBeMuted()
        {
            var normal = Loudness(SecondHalf(Listen(4, VoiceRules.Together(28, 0), channels: 1)), Tone.HighHz);
            var loud = Loudness(SecondHalf(Listen(4, VoiceRules.Together(28, 0), 2, channels: 1)), Tone.HighHz);
            Assert.AreEqual(2, loud / normal, 0.05);
            Assert.IsTrue(Listen(4, VoiceRules.Together(1, 0), 0).All(s => s == 0));
            Assert.IsTrue(Listen(4, VoiceRules.Together(1, 0), 5).All(s => Math.Abs(s) <= 1), "never above what a sound card can play");
        }

        [TestMethod]
        public void OverTheInternetTheToneArrivesWithoutStutter()
        {
            foreach (var ping in new[] { 80, 200 })
            {
                var random = new Random(4);
                // The same as tools/gametest/internet.py: two ways of half a ping, sometimes twice as long, and 1 % lost on each.
                double Way() => ping / 2.0 * (random.NextDouble() < 0.95 ? 0.9 + 0.3 * random.NextDouble() : 1.2 + 0.8 * random.NextDouble());
                var heard = SecondHalf(Listen(40, VoiceRules.Together(1, 0), channels: 1, delay: _ => random.NextDouble() < 0.02 ? (double?)null : Way() + Way()));

                var frames = Enumerable.Range(0, heard.Count / VoiceFormat.FrameSamples)
                    .Select(i => Loudness(heard.Skip(i * VoiceFormat.FrameSamples).Take(VoiceFormat.FrameSamples).ToList(), Tone.HighHz)).ToList();
                var good = frames.Count(f => Math.Abs(f - Amplitude) < 0.08) / (double)frames.Count;
                Console.WriteLine($"ping {ping}: {good:P1} of the frames have the right loudness");
                Assert.IsTrue(good > 0.9, $"ping {ping}: only {good:P1}");
            }
        }

        [TestMethod]
        public void AGapDoesNotClick()
        {
            var heard = Listen(6, VoiceRules.Together(1, 0), channels: 1, delay: n => n % 10 == 0 ? (double?)null : 40);
            double steepest = 2 * Math.PI * (Tone.HighHz + Tone.LowHz) / Rate * Amplitude;
            var jump = heard.Zip(heard.Skip(1), (a, b) => Math.Abs(a - b)).Max();
            Assert.IsTrue(jump < 2.5 * steepest, $"a jump of {jump}, the tone itself makes {steepest}");
            Assert.IsTrue(heard.Skip(Rate).Count(s => s == 0) > Rate / 10, "the lost messages are silent");
        }

        #endregion

        #region On the way

        private static T Resend<T>(T data, out int bytes, Action<NetOutgoingMessage> change = null) where T : class, IMessageData
        {
            var peer = new NetClient(new NetPeerConfiguration("Voice"));
            var outgoing = peer.CreateMessage();
            data.Serialize(outgoing);
            bytes = outgoing.LengthBytes;
            change?.Invoke(outgoing);
            var incoming = peer.CreateIncomingMessage(NetIncomingMessageType.Data, outgoing.ReadBytes(outgoing.LengthBytes));
            incoming.LengthBits = outgoing.LengthBits;
            var parsed = new ClientMessageFactory().CreateNewMessageData<T>();
            parsed.Deserialize(incoming);
            return parsed;
        }

        [TestMethod]
        public void TheMessageArrivesAndABrokenOneIsEmpty()
        {
            var factory = new ClientMessageFactory();
            var sound = factory.CreateNewMessageData<VoiceSoundMsgData>();
            sound.PlayerName = "Ann";
            sound.Number = 65535;
            sound.SpeechBegins = true;
            sound.OnlyMyAgency = true;
            sound.Frames = new[] { new byte[] { 1, 2, 3 }, Enumerable.Range(0, VoiceFormat.MaxFrameBytes).Select(i => (byte)i).ToArray() };
            var arrived = Resend(sound, out var bytes);
            Assert.AreEqual("Ann", arrived.PlayerName);
            Assert.AreEqual(65535, arrived.Number);
            Assert.IsTrue(arrived.SpeechBegins && arrived.OnlyMyAgency);
            CollectionAssert.AreEqual(sound.Frames[0], arrived.Frames[0]);
            CollectionAssert.AreEqual(sound.Frames[1], arrived.Frames[1]);
            Assert.IsTrue(bytes + 4 <= factory.CreateNew<VoiceCliMsg>(sound).GetMessageSize(), "Lidgren has to make the message larger");

            var random = new Random(6);
            foreach (var frames in new[] { new[] { new byte[101] }, new[] { new byte[0] }, new byte[3][] { new byte[1], new byte[1], new byte[1] }, new byte[255][] })
            {
                sound.Frames = frames.Select(f => f ?? new byte[1]).ToArray();
                Assert.AreEqual(0, Resend(sound, out _).Frames.Length);
            }

            sound.Frames = new[] { new byte[40], new byte[40] };
            for (var cut = 1; cut < 80; cut++) Assert.AreEqual(0, Resend(sound, out _, m => m.LengthBytes -= cut).Frames.Length, $"{cut} bytes missing");
        }

        [TestMethod]
        public void OneSpeakerNeedsLessThanFourKilobytesPerSecond()
        {
            const int lidgrenUdpAndIp = 5 + 8 + 20, typeOfMessage = 4;
            var sound = new ClientMessageFactory().CreateNewMessageData<VoiceSoundMsgData>();
            sound.PlayerName = "A usual name";
            var total = 0;
            var recorder = new VoiceRecorder(new OpusVoiceEncoder(), (number, begins, frames) =>
            {
                sound.Frames = frames;
                Resend(sound, out var bytes);
                total += bytes + typeOfMessage + lidgrenUdpAndIp;
            }, 0);
            var piece = new float[Rate * 10];
            new Tone(Rate, Amplitude).Fill(piece);
            recorder.Add(piece, piece.Length, Rate, null);
            Console.WriteLine($"{total / 10.0} bytes per second");
            Assert.IsTrue(total / 10 < 4000, $"{total / 10} bytes per second");
        }

        [TestMethod]
        public void WhoSpeaksNormallyIsNeverCutOffAndAFloodIs()
        {
            var speaker = new VoiceAllowance();
            for (var i = 0; i < 25 * 60; i++) Assert.IsTrue(speaker.TryTake(100, i / 25.0));

            var afterAPause = new VoiceAllowance();
            for (var i = 0; i < 25; i++) Assert.IsTrue(afterAPause.TryTake(100, 10), "a second of speech that the internet held back");

            var flood = new VoiceAllowance();
            var passed = 0;
            for (var i = 0; i < 100000; i++)
                if (flood.TryTake(200, i / 10000.0)) passed += 200 + VoiceAllowance.BytesPerMessage;
            Assert.IsTrue(passed <= 11 * VoiceAllowance.BytesPerSecond, $"{passed} bytes in 10 s");
        }

        [TestMethod]
        public void TheSettingOfTheHostReachesTheGame()
        {
            var factory = new ClientMessageFactory();
            var lengths = new List<int>();
            foreach (var (steam, noVoice) in new[] { (false, false), (true, false), (false, true), (true, true) })
            {
                var settings = factory.CreateNewMessageData<SettingsReplyMsgData>();
                settings.SteamOnlyThroughHost = steam;
                settings.NoVoice = noVoice;
                var arrived = Resend(settings, out _, m => lengths.Add(m.LengthBits));
                Assert.AreEqual(steam, arrived.SteamOnlyThroughHost);
                Assert.AreEqual(noVoice, arrived.NoVoice);
            }

            Assert.AreEqual(lengths[0] + 1, lengths[1], "as before, when voice is on");
        }

        #endregion
    }
}
