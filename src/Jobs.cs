// 대기열: 여러 작업을 차례로. 같은 디스크를 쓰는 작업끼리는 하나씩, 겹치지 않는 디스크끼리는 동시에.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NowKit;

namespace MapNow
{
    public static class Jobs
    {
        public static readonly List<Job> All = new List<Job>();
        public static event Action Changed;
        static readonly object Lock = new object();

        /// <summary>같은 디스크 작업은 순서대로 (끄면 모두 바로 동시에 시작)</summary>
        public static bool QueueSameDisk { get => Kit.GetBool("queue.samedisk", true); set => Kit.Set("queue.samedisk", value); }

        public static IEnumerable<Job> Active { get { lock (Lock) return All.Where(j => j.State == JobState.Running || j.State == JobState.Paused || j.State == JobState.Queued).ToList(); } }

        static HashSet<string> DiskKeys(JobSpec s)
        {
            var keys = new HashSet<string>();
            foreach (var p in s.Sources.Concat(new[] { s.Dest }))
            {
                try
                {
                    var pk = Vfs.KindOf(p);
                    if (pk == Place.Archive) { foreach (var d in Native.Volume(Vfs.ArcFile(p)).Disks) keys.Add("disk:" + d); continue; }
                    if (pk == Place.Net) { keys.Add("srv:" + Vfs.NetSite(p).ToLowerInvariant()); continue; }
                    if (pk == Place.Registry || pk == Place.Set || pk == Place.Home || pk == Place.Bin || pk == Place.Recent || pk == Place.Lib) continue;
                    if (Device.Is(p)) { keys.Add("dev:" + Device.Leaf(p.Split('\\')[0]).ToLowerInvariant()); continue; }
                    var v = Native.Volume(p);
                    if (v.Kind == Native.Kind.Network) keys.Add("net:" + v.Root.ToLowerInvariant());
                    else if (v.Disks.Length > 0) foreach (var d in v.Disks) keys.Add("disk:" + d);
                    else keys.Add("vol:" + v.Id.ToLowerInvariant());
                }
                catch { }
            }
            return keys;
        }

        public static Job Add(JobSpec spec, Action<Job> setup = null)
        {
            var j = new Job(spec);
            try { j.Disks = DiskKeys(spec); } catch { }
            UndoLog.Watch(j); setup?.Invoke(j);
            j.Finished += _ => { Pump(); Changed?.Invoke(); };
            lock (Lock) All.Add(j);
            Pump();
            Changed?.Invoke();
            return j;
        }

        /// <summary>시작할 수 있는 작업 시작 (앞의 대기 작업과 같은 디스크면 기다림)</summary>
        public static void Pump()
        {
            var start = new List<Job>();
            lock (Lock)
            {
                var busy = new HashSet<string>(All.Where(j => j.State == JobState.Running || j.State == JobState.Paused).SelectMany(j => j.Disks));
                foreach (var j in All.Where(x => x.State == JobState.Queued && !x.Held))
                {
                    if (j.Canceled) { j.State = JobState.Canceled; continue; }
                    if (QueueSameDisk && j.Disks.Overlaps(busy)) { foreach (var d in j.Disks) busy.Add(d); continue; }   // 뒤 작업이 앞지르지 않게
                    j.State = JobState.Running;
                    foreach (var d in j.Disks) busy.Add(d);
                    start.Add(j);
                }
            }
            foreach (var j in start)
            {
                var jj = j;
                new Thread(() => Engine.Run(jj)) { IsBackground = true, Name = "job" + jj.Id }.Start();
            }
            if (start.Count > 0) Changed?.Invoke();
        }

        /// <summary>실패한 항목만 새 작업으로 다시</summary>
        public static Job RetryFailed(Job j)
        {
            if (j.Spec.Runner != null) return Add(j.Spec.Clone(), x => { x.Ask = j.Ask; x.Confirm = j.Confirm; });   // 압축 · 서버 작업은 통째로 다시
            var items = j.Failed.Where(f => f.Src != null && Native.Exists(f.Src)).ToList();
            if (items.Count == 0) return null;
            // 원본 폴더 구조를 지키려고 파일마다 대상 폴더를 따로: 같은 대상 폴더끼리 묶어 작업 하나씩
            Job last = null;
            foreach (var g in items.GroupBy(f => System.IO.Path.GetDirectoryName(f.Dst ?? j.Spec.Dest), StringComparer.OrdinalIgnoreCase))
            {
                var s = j.Spec.Clone();
                s.Sources = g.Select(f => f.Src).ToList();
                s.Dest = g.Key;
                s.Mirror = false;
                s.Title = I18n.T("다시 시도") + " · " + j.Name;
                last = Add(s, x => { x.Ask = j.Ask; x.Confirm = j.Confirm; });
            }
            return last;
        }

        public static void Remove(Job j) { lock (Lock) All.Remove(j); Changed?.Invoke(); }
        public static void ClearDone() { lock (Lock) All.RemoveAll(j => j.State == JobState.Done || j.State == JobState.Canceled || j.State == JobState.Failed); Changed?.Invoke(); }
    }
}
