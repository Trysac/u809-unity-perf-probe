using System;
using NUnit.Framework;
using Trysac.UnityPerfProbe.Runtime;

namespace Trysac.UnityPerfProbe.Editor.Tests
{
    public sealed class ProbeTests
    {
        private static readonly string[] Good = { "game.exe", "-screen-width", "800", "-probe-out", "a.json", "-probe-commit", "abc1234" };

        [Test]
        public void WithoutProbeOptionsNothingStarts() =>
            Assert.IsNull(ProbeOptions.Parse(new[] { "game.exe", "-screen-width", "800" }));

        [Test]
        public void OptionsAreRead()
        {
            var o = ProbeOptions.Parse(new[]
            {
                "-probe-out", "a.json", "-probe-commit", "abc1234", "-probe-duration", "12.5", "-probe-warmup", "2", "-probe-off", "shadows,fx",
            });
            Assert.AreEqual(12.5, o.Duration);
            Assert.AreEqual(2, o.Warmup);
            CollectionAssert.AreEqual(new[] { "shadows", "fx" }, o.Off);
            Assert.IsNull(o.PowerMode);
        }

        [TestCase("-probe-duration", "0")]
        [TestCase("-probe-duration", "x")]
        [TestCase("-probe-warmup", "30")]
        [TestCase("-probe-out", "b.json")]
        [TestCase("-probe-nothing", "1")]
        [TestCase("-probe-scene", "")]
        public void WrongOptionsAreRefused(string key, string value)
        {
            var args = new string[Good.Length + 2];
            Good.CopyTo(args, 0);
            args[^2] = key;
            args[^1] = value;
            Assert.Throws<ArgumentException>(() => ProbeOptions.Parse(args));
        }

        [Test]
        public void UnknownMeasuresAreNullAndTextIsEscaped()
        {
            var run = new ProbeRun { Scene = "a\"b\\c\n" };
            run.Frames.Add(new ProbeFrame { T = 0, FrameMs = 16.5, CpuMs = 4 });
            var json = run.ToJson();
            StringAssert.Contains("\"gpu_ms\": null", json);
            StringAssert.Contains("\"cpu_ms\": 4", json);
            StringAssert.Contains("\"plugged\": null", json);
            StringAssert.Contains("a\\\"b\\\\c\\u000a", json);
        }
    }
}
