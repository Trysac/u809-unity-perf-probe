using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Trysac.UnityPerfProbe.Runtime
{
    /// <summary>One measured frame. A measure that the machine does not give is null, never 0.</summary>
    public struct ProbeFrame
    {
        /// <summary>Start of the frame, in seconds since the first one.</summary>
        public double T;

        /// <summary>Time between the ends of two frames, in ms.</summary>
        public double FrameMs;

        /// <summary>Main thread work, in ms.</summary>
        public double? CpuMs;

        /// <summary>GPU work, in ms.</summary>
        public double? GpuMs;

        /// <summary>Managed memory allocated in the frame, in KB.</summary>
        public double? GcAllocKb;

        /// <summary>Memory used by the player, in MB.</summary>
        public double? MemoryMb;
    }

    /// <summary>Everything that one run writes.</summary>
    public sealed class ProbeRun
    {
        /// <summary>Measured frames, oldest first.</summary>
        public List<ProbeFrame> Frames { get; } = new();

        /// <summary>Scene that was measured.</summary>
        public string Scene { get; set; } = "";

        /// <summary>Seconds recorded, warm-up included.</summary>
        public double Duration { get; set; }

        /// <summary>Seconds to leave out at the start.</summary>
        public double Warmup { get; set; }

        /// <summary>Unity version.</summary>
        public string Engine { get; set; } = "";

        /// <summary>Commit of the build.</summary>
        public string Commit { get; set; } = "";

        /// <summary>Class of the GPU.</summary>
        public string GpuClass { get; set; } = "";

        /// <summary>Class of the CPU.</summary>
        public string CpuClass { get; set; } = "";

        /// <summary>Operating system family.</summary>
        public string Os { get; set; } = "other";

        /// <summary>Profile that was active.</summary>
        public string Profile { get; set; } = "";

        /// <summary>True when vertical sync or a frame limit was on in any frame.</summary>
        public bool Capped { get; set; }

        /// <summary>Plugged in, or null when the system does not say.</summary>
        public bool? Plugged { get; set; }

        /// <summary>Power mode, or null when it was not given.</summary>
        public string PowerMode { get; set; }

        /// <summary>Writes the run as the JSON that the command reads.</summary>
        /// <returns>The JSON text.</returns>
        public string ToJson()
        {
            var b = new StringBuilder("{\n");
            b.Append("  \"scene\": ").Append(Text(Scene)).Append(",\n");
            b.Append("  \"duration_s\": ").Append(Number(Duration)).Append(",\n");
            b.Append("  \"warmup_s\": ").Append(Number(Warmup)).Append(",\n");
            b.Append("  \"engine_version\": ").Append(Text(Engine)).Append(",\n");
            b.Append("  \"commit\": ").Append(Text(Commit)).Append(",\n");
            b.Append("  \"machine\": {\"gpu_class\": ").Append(Text(GpuClass));
            b.Append(", \"cpu_class\": ").Append(Text(CpuClass));
            b.Append(", \"os_family\": ").Append(Text(Os)).Append("},\n");
            b.Append("  \"profile\": ").Append(Text(Profile)).Append(",\n");
            b.Append("  \"editor\": false,\n");
            b.Append("  \"vsync_or_cap\": ").Append(Flag(Capped)).Append(",\n");
            b.Append("  \"plugged\": ").Append(Flag(Plugged)).Append(",\n");
            b.Append("  \"power_mode\": ").Append(Text(PowerMode)).Append(",\n");
            b.Append("  \"samples\": [");
            for (var i = 0; i < Frames.Count; i++)
            {
                var f = Frames[i];
                b.Append(i == 0 ? "\n" : ",\n").Append("    {\"t\": ").Append(Number(f.T));
                b.Append(", \"frame_ms\": ").Append(Number(f.FrameMs));
                b.Append(", \"cpu_ms\": ").Append(Number(f.CpuMs));
                b.Append(", \"gpu_ms\": ").Append(Number(f.GpuMs));
                b.Append(", \"gc_alloc_kb\": ").Append(Number(f.GcAllocKb));
                b.Append(", \"memory_mb\": ").Append(Number(f.MemoryMb)).Append('}');
            }
            return b.Append("\n  ]\n}\n").ToString();
        }

        private static string Number(double? value) =>
            value.HasValue ? value.Value.ToString("0.######", CultureInfo.InvariantCulture) : "null";

        private static string Flag(bool? value) => value.HasValue ? (value.Value ? "true" : "false") : "null";

        private static string Text(string value)
        {
            if (value == null)
            {
                return "null";
            }
            var b = new StringBuilder("\"");
            foreach (var c in value)
            {
                if (c == '"' || c == '\\')
                {
                    b.Append('\\').Append(c);
                }
                else if (c < ' ')
                {
                    b.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                }
                else
                {
                    b.Append(c);
                }
            }
            return b.Append('"').ToString();
        }
    }
}
