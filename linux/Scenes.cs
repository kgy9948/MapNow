#if NOWSHOT
// 그림용 장면 (배포본에는 없음): HOME 에 만들어 둔 지어낸 파일들로
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using MapNow.Find;
using NowKit;
using NowKit.UI;

namespace MapNow
{
    static class Scenes
    {
        static string H => Kit.Home;
        public static void Add(MainWindow w)
        {
            File.WriteAllText(H + "/.mounts", "1 0 8:2 / / rw - ext4 /dev/sda2 rw\n2 1 8:17 / /run/media/demo/USB rw - exfat /dev/sdb1 rw\n"); Disks.Table = H + "/.mounts"; Hub.Where = "home"; Finder.Demo = Hub.Once(); async Task Wait() { for (int i = 0; i < 12; i++) { await Task.Delay(40); await Shot.Settle(); } }
            void Panes(string a, string b) { CommandView.Start(0, a); CommandView.Start(1, b); w.ShowPage("command"); } CommandView.Start(0, H + "/사진"); CommandView.Start(1, H + "/문서");
            Shot.Scenes["command"] = async k => { Panes(H + "/사진", H + "/문서"); await Wait(); }; Shot.Scenes["search-a"] = async k => { Modes.LineUp = false; w.ShowPage("search"); w.Find("여행"); await Wait(); }; Shot.Scenes["search-b"] = async k => { Modes.LineUp = true; w.ShowPage("search"); w.Find("여행"); await Wait(); }; Shot.Scenes["search-cho"] = async k => { Modes.LineUp = true; w.ShowPage("search"); w.Find("ㅇㅎ"); await Wait(); };
            Shot.Scenes["plan"] = async k => { w.Send(new() { H + "/사진/2025 여행", H + "/사진/표지.png" }, true); var m = typeof(MainWindow).GetMethod("Plan", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic); _ = m.Invoke(w, new object[] { new JobSpec { Op = OpKind.Move, Sources = { H + "/사진/2025 여행", H + "/사진/표지.png" }, Dest = H + "/백업" } }); await Wait(); }; Shot.Scenes["mv"] = async k => { lock (Jobs.All) { Jobs.All.Clear(); var j = new Job(new JobSpec { Op = OpKind.Copy, Sources = { H + "/사진" }, Dest = "/run/media/demo/USB" }) { State = JobState.Running, TotalBytes = 48L << 30, DoneBytes = 19L << 30, CopiedBytes = 19L << 30, Work = 19L << 30, TotalFiles = 8123, DoneFiles = 3021, ScanDone = true, FakeElapsed = TimeSpan.FromSeconds(190), Current = H + "/사진/2025 여행/제주 바다 01.jpg" }; var d = new Job(new JobSpec { Op = OpKind.Move, Sources = { H + "/다운로드/설치.iso" }, Dest = H + "/보관" }) { State = JobState.Done, DoneFiles = 1, TotalFiles = 1, CopiedBytes = 4L << 30, FakeElapsed = TimeSpan.FromSeconds(41) }; Jobs.All.Add(d); Jobs.All.Add(j); } w.Send(new() { H + "/사진/2025 여행" }); await Wait(); };
            Shot.Scenes["rename"] = async k => { Panes(H + "/사진/2025 여행", H + "/문서"); await Wait(); w.RenameMany(Directory.GetFiles(H + "/사진/2025 여행").OrderBy(x => x).ToList()); await Wait(); }; Shot.Scenes["info"] = async k => { w.Info(new() { H + "/사진" }); await Wait(); }; Shot.Scenes["conflict"] = async k => { _ = Task.Run(() => Ask.Name(w)(null, new ConflictInfo { Item = new FileItem { Src = "a", Size = 4 << 20 }, Dst = H + "/백업/표지.png", DstSize = 3 << 20, SrcTime = new DateTime(2026, 12, 20, 10, 3, 0), DstTime = new DateTime(2026, 11, 2, 8, 0, 0) })); await Wait(); };
            async Task Bar(bool b, string q, string name) { Modes.LineUp = b; var s = new QuickBar(); s.Show(); s.Say(q); await Wait(); Shot.Save(s, I18n.En ? "en-" + Kit.Get("theme") + "-" + name : "ko-" + Kit.Get("theme") + "-" + name + "-bar"); s.Close(); } Shot.Scenes["bar"] = async k => { await Bar(false, "여행", "A"); await Bar(true, "여행", "B"); Modes.LineUp = false; };
        }
    }
}
#endif
