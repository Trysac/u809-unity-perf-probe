using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Trysac.UnityPerfProbe.Runtime
{
    /// <summary>
    /// Measures a scene in the built player and quits. It starts by itself when the player gets
    /// <c>-probe-out</c>. Exit code: 0 written, 2 wrong options, 3 the machine gave no usable timings.
    /// </summary>
    public sealed class PerfSampler : MonoBehaviour
    {
        /// <summary>Built-in group: every light without shadows.</summary>
        public const string Shadows = "shadows";

        private const int BufferSize = 16;
        private const double NoTimingsTimeout = 15;

        private readonly FrameTiming[] buffer = new FrameTiming[BufferSize];
        private ProbeOptions options;
        private ProfilerRecorder gcAlloc;
        private ProfilerRecorder memory;
        private ulong first;
        private ulong last;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartFromCommandLine()
        {
            ProbeOptions parsed;
            try
            {
                parsed = ProbeOptions.Parse(Environment.GetCommandLineArgs());
            }
            catch (ArgumentException e)
            {
                Stop(2, e.Message);
                return;
            }
            if (parsed == null)
            {
                return;
            }
            if (Application.isEditor)
            {
                Stop(2, "the probe measures the built player, not the editor");
                return;
            }
            var host = new GameObject("PerfSampler");
            DontDestroyOnLoad(host);
            host.AddComponent<PerfSampler>().options = parsed;
        }

        private static void Stop(int code, string message)
        {
            if (code == 0)
            {
                Debug.Log($"[perf-probe] {message}");
            }
            else
            {
                Debug.LogError($"[perf-probe] {message}");
            }
            if (!Application.isEditor)
            {
                Application.Quit(code);
            }
        }

        private IEnumerator Start()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Stop(3, "there is no graphics device");
                yield break;
            }
            if (!FrameTimingManager.IsFeatureEnabled())
            {
                Stop(3, "turn on Frame Timing Stats in the player settings and build again");
                yield break;
            }
            if (options.Scene.Length > 0)
            {
                var load = SceneManager.LoadSceneAsync(options.Scene);
                if (load == null)
                {
                    Stop(2, $"scene {options.Scene} is not in the build");
                    yield break;
                }
                yield return load;
            }
            foreach (var group in options.Off)
            {
                if (!SwitchOff(group))
                {
                    Stop(2, $"group {group} is not in the scene");
                    yield break;
                }
            }
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            yield return null;
            yield return Measure();
        }

        private IEnumerator Measure()
        {
            var run = NewRun();
            gcAlloc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            memory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            SkipOlderFrames();
            var frequency = (double)FrameTimingManager.GetCpuTimerFrequency();
            var progress = Time.realtimeSinceStartupAsDouble;
            var end = 0.0;
            while (end < options.Duration)
            {
                yield return null;
                var before = run.Frames.Count;
                end = Math.Max(end, Collect(run, frequency));
                if (run.Frames.Count > before)
                {
                    progress = Time.realtimeSinceStartupAsDouble;
                }
                else if (Time.realtimeSinceStartupAsDouble - progress > NoTimingsTimeout)
                {
                    Stop(3, $"no frame timings for {NoTimingsTimeout} seconds");
                    yield break;
                }
            }
            run.Plugged = Plugged(run.Plugged);
            try
            {
                Write(options.Out, run.ToJson());
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Stop(3, $"the file could not be written: {e.GetType().Name}");
                yield break;
            }
            Stop(0, $"{run.Frames.Count} frames written");
        }

        private ProbeRun NewRun()
        {
            var quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
            return new ProbeRun
            {
                Scene = SceneManager.GetActiveScene().name,
                Duration = options.Duration,
                Warmup = options.Warmup,
                Engine = Application.unityVersion,
                Commit = options.Commit,
                GpuClass = options.GpuClass.Length > 0 ? options.GpuClass : $"{Mathf.RoundToInt(SystemInfo.graphicsMemorySize / 1024f)} GB",
                CpuClass = options.CpuClass.Length > 0 ? options.CpuClass : $"{SystemInfo.processorCount} threads",
                Os = OsFamily(Application.platform),
                Profile = options.Profile.Length > 0 ? options.Profile : quality,
                Plugged = Plugged(true),
                PowerMode = options.PowerMode,
            };
        }

        private void SkipOlderFrames()
        {
            FrameTimingManager.CaptureFrameTimings();
            var count = FrameTimingManager.GetLatestTimings(BufferSize, buffer);
            for (var i = 0; i < count; i++)
            {
                last = Math.Max(last, buffer[i].frameStartTimestamp);
            }
        }

        /// <summary>Adds each new frame once, oldest first, and returns where the last one ends.</summary>
        private double Collect(ProbeRun run, double frequency)
        {
            FrameTimingManager.CaptureFrameTimings();
            var count = (int)FrameTimingManager.GetLatestTimings(BufferSize, buffer);
            Array.Sort(buffer, 0, count, ByStart.Instance);
            var end = 0.0;
            for (var i = 0; i < count; i++)
            {
                var timing = buffer[i];
                if (timing.frameStartTimestamp <= last || timing.cpuFrameTime <= 0)
                {
                    continue;
                }
                last = timing.frameStartTimestamp;
                first = first == 0 ? last : first;
                var t = (last - first) / frequency;
                // FrameTiming.syncInterval is not used: a Direct3D 12 player reports 1 with vertical sync off and 1 ms frames.
                run.Capped |= t >= options.Warmup && (QualitySettings.vSyncCount != 0 || Application.targetFrameRate > 0);
                run.Frames.Add(new ProbeFrame
                {
                    T = t,
                    FrameMs = timing.cpuFrameTime,
                    CpuMs = Known(timing.cpuMainThreadFrameTime),
                    GpuMs = Known(timing.gpuFrameTime),
                    GcAllocKb = gcAlloc.Valid ? gcAlloc.LastValue / 1024.0 : null,
                    MemoryMb = memory.Valid ? memory.LastValue / 1048576.0 : null,
                });
                end = t + (timing.cpuFrameTime / 1000);
            }
            return end;
        }

        private static double? Known(double ms) => ms > 0 ? ms : null;

        private static bool SwitchOff(string group)
        {
            if (group == Shadows)
            {
                foreach (var light in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    light.shadows = LightShadows.None;
                }
                return true;
            }
            var found = false;
            foreach (var marked in FindObjectsByType<ProbeGroup>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (marked.GroupName == group)
                {
                    marked.gameObject.SetActive(false);
                    found = true;
                }
            }
            return found;
        }

        /// <summary>On battery at either end of the run counts as on battery.</summary>
        private static bool? Plugged(bool? before)
        {
            bool? now = SystemInfo.batteryStatus switch
            {
                BatteryStatus.Discharging => false,
                BatteryStatus.Charging or BatteryStatus.Full or BatteryStatus.NotCharging => true,
                _ => null,
            };
            return before == false ? false : now;
        }

        private static string OsFamily(RuntimePlatform platform) => platform switch
        {
            RuntimePlatform.WindowsPlayer => "windows",
            RuntimePlatform.LinuxPlayer => "linux",
            RuntimePlatform.OSXPlayer => "macos",
            RuntimePlatform.Android => "android",
            RuntimePlatform.IPhonePlayer => "ios",
            _ => "other",
        };

        private static void Write(string path, string text)
        {
            var full = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.Delete(full);
            File.WriteAllText(full + ".part", text);
            File.Move(full + ".part", full);
        }

        private void OnDestroy()
        {
            gcAlloc.Dispose();
            memory.Dispose();
        }

        private sealed class ByStart : IComparer<FrameTiming>
        {
            public static readonly ByStart Instance = new();

            public int Compare(FrameTiming x, FrameTiming y) => x.frameStartTimestamp.CompareTo(y.frameStartTimestamp);
        }
    }
}
