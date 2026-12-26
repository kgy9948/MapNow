// 작업 대기열: 같은 디스크를 쓰는 작업은 차례로, 다른 디스크면 함께
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NowKit;

namespace MapNow
{
    public static class Jobs
    {
        public static readonly List<Job> All = new(); public static event Action Changed; const int Keep = 60;
        public static bool Busy { get { lock (All) return All.Any(Live); } } public static int Count { get { lock (All) return All.Count(Live); } }
        public static bool Live(Job j) => j.State is JobState.Queued or JobState.Running or JobState.Paused;
        public static void Poke() => Changed?.Invoke();
        static HashSet<string> Keys(Job j) { if (j.Disks.Count > 0) return j.Disks; var all = Disks.All(); foreach (var p in j.Spec.Sources.Take(200).Append(j.Spec.Dest).Where(x => !string.IsNullOrEmpty(x))) j.Disks.Add(Disks.Of(p, all).Dev); return j.Disks; }
        public static Job Add(JobSpec s, Func<Job, ConflictInfo, (ConflictChoice, bool)> ask = null, Func<Job, string, bool> confirm = null, Action<Job> done = null)
        {
            var j = new Job(s) { Ask = ask, Confirm = confirm }; UndoLog.Watch(j); if (done != null) j.Finished += done; j.Finished += x => { Changed?.Invoke(); Pump(); }; lock (All) { All.Add(j); while (All.Count > Keep) { int i = All.FindIndex(x => !Live(x)); if (i < 0) break; All.RemoveAt(i); } } Pump(); return j;
        }
        /// <summary>시작할 수 있는 것을 시작 (잠시 둔 것은 빼고)</summary>
        public static void Pump()
        {
            lock (All) { var used = new HashSet<string>(All.Where(j => j.State is JobState.Running or JobState.Paused).SelectMany(Keys)); foreach (var j in All.Where(j => j.State == JobState.Queued && !j.Held).ToList()) { if (j.Canceled) { j.State = JobState.Canceled; continue; } var k = Keys(j); if (k.Overlaps(used)) continue; used.UnionWith(k); j.State = JobState.Running; new Thread(() => Engine.Run(j)) { IsBackground = true, Name = "job" + j.Id }.Start(); } } Changed?.Invoke();
        }
        public static void Cancel(Job j) { bool q; lock (All) { q = j.State == JobState.Queued; if (q) j.State = JobState.Canceled; } j.Cancel(); if (q) Changed?.Invoke(); }
        public static void CancelAll() { lock (All) foreach (var j in All.Where(Live).ToList()) Cancel(j); }
        public static void Clear() { lock (All) All.RemoveAll(j => !Live(j)); Changed?.Invoke(); }
        /// <summary>못 옮긴 것만 다시 (있는 것은 그대로 두고)</summary>
        public static Job Retry(Job j) { var f = j.Failed.Where(x => x.Src != null && Nix.Stat(x.Src) != null).ToList(); if (f.Count == 0 || j.Spec.Runner != null) return null; var s = j.Spec.Clone(); s.Plan = null; if (s.Conflict is Conflict.Ask or Conflict.Rename) s.Conflict = Conflict.Changed; return Add(s, j.Ask, j.Confirm); }
        /// <summary>끝나지 않은 작업이 이 자리의 디스크를 쓰는지</summary>
        public static bool Uses(string at) { lock (All) return All.Where(Live).Any(j => j.Spec.Sources.Append(j.Spec.Dest).Any(p => p != null && (p == at || p.StartsWith(Nix.NoSlash(at) + "/")))); }
    }
}
