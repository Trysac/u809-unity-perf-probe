using System;
using System.Collections.Generic;
using System.Globalization;

namespace Trysac.UnityPerfProbe.Runtime
{
    /// <summary>Options of one run, read from the command line of the player.</summary>
    public sealed class ProbeOptions
    {
        /// <summary>File to write. The probe does nothing without it.</summary>
        public string Out { get; private set; } = "";

        /// <summary>Scene to load; empty keeps the first scene of the build.</summary>
        public string Scene { get; private set; } = "";

        /// <summary>Commit of the build.</summary>
        public string Commit { get; private set; } = "";

        /// <summary>Name of the profile; empty takes the active quality level.</summary>
        public string Profile { get; private set; } = "";

        /// <summary>Power mode of the machine, or null when it was not given.</summary>
        public string PowerMode { get; private set; }

        /// <summary>Class of the GPU; empty takes the size of its memory.</summary>
        public string GpuClass { get; private set; } = "";

        /// <summary>Class of the CPU; empty takes its number of threads.</summary>
        public string CpuClass { get; private set; } = "";

        /// <summary>Seconds recorded, warm-up included.</summary>
        public double Duration { get; private set; } = 30;

        /// <summary>Seconds at the start that the statistics leave out.</summary>
        public double Warmup { get; private set; } = 5;

        /// <summary>Groups that stay off for the whole run.</summary>
        public IReadOnlyList<string> Off { get; private set; } = Array.Empty<string>();

        /// <summary>Reads the options; null when the probe was not asked for.</summary>
        /// <param name="args">Command line of the player.</param>
        /// <returns>The options, or null.</returns>
        /// <exception cref="ArgumentException">An option is unknown, repeated, empty or out of range.</exception>
        public static ProbeOptions Parse(IReadOnlyList<string> args)
        {
            var found = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var i = 0; i < args.Count; i++)
            {
                if (!args[i].StartsWith("-probe-", StringComparison.Ordinal))
                {
                    continue;
                }
                if (i + 1 >= args.Count || args[i + 1].Length == 0 || args[i + 1].StartsWith("-probe-", StringComparison.Ordinal))
                {
                    throw new ArgumentException($"{args[i]} needs a value");
                }
                if (!found.TryAdd(args[i], args[i + 1]))
                {
                    throw new ArgumentException($"{args[i]} is repeated");
                }
                i++;
            }
            if (found.Count == 0)
            {
                return null;
            }
            var options = new ProbeOptions();
            foreach (var pair in found)
            {
                options.Set(pair.Key, pair.Value);
            }
            if (options.Out.Length == 0 || options.Commit.Length == 0)
            {
                throw new ArgumentException("-probe-out and -probe-commit are required");
            }
            if (options.Warmup >= options.Duration)
            {
                throw new ArgumentException("-probe-warmup must be shorter than -probe-duration");
            }
            return options;
        }

        private void Set(string key, string value)
        {
            switch (key)
            {
                case "-probe-out": Out = value; break;
                case "-probe-scene": Scene = value; break;
                case "-probe-commit": Commit = value; break;
                case "-probe-profile": Profile = value; break;
                case "-probe-power-mode": PowerMode = value; break;
                case "-probe-gpu-class": GpuClass = value; break;
                case "-probe-cpu-class": CpuClass = value; break;
                case "-probe-duration": Duration = Seconds(key, value, 1); break;
                case "-probe-warmup": Warmup = Seconds(key, value, 0); break;
                case "-probe-off": Off = value.Split(',', StringSplitOptions.RemoveEmptyEntries); break;
                default: throw new ArgumentException($"{key} is not an option of the probe");
            }
        }

        private static double Seconds(string key, string value, double min)
        {
            if (!double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var seconds)
                || seconds < min || seconds > 600)
            {
                throw new ArgumentException($"{key} must be between {min} and 600 seconds");
            }
            return seconds;
        }
    }
}
