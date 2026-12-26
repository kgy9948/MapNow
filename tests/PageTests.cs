// 1.10.0: 창이 멈추지 않게 — 뒤에 남은 프로그램이 출력을 물고 있어도 기다림에 끝이 있음 · 대답이 늦는 드라이브
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NowKit;
namespace MapNow
{
    static partial class Tests
    {
        static void T_PageRun()
        {
            var sw = Stopwatch.StartNew(); int rc = Kit.Run("cmd.exe", "/c echo hello & start /b ping -n 12 127.0.0.1", out string o, 10000); Eq("자식이 출력을 물고 있어도 돌아옴", rc == 0 && sw.ElapsedMilliseconds < 5000, true); Eq("그때까지의 글은 받음", o.Contains("hello"), true);
            sw.Restart(); rc = Kit.Run("cmd.exe", "/c (for /l %i in (1,1,3000) do @echo line %i) & echo err 1>&2", out o, 20000); Eq("긴 글도 끝까지", rc + ":" + o.Split('\n').Count(x => x.StartsWith("line ")) + ":" + o.Contains("line 3000") + ":" + o.Contains("err"), "0:3000:True:True"); sw.Restart(); rc = Kit.Run("ping.exe", "-n 20 127.0.0.1", out o, 700); Eq("오래 걸리면 멈춤", rc == -1 && sw.ElapsedMilliseconds < 5000, true);
        }
        static void T_PageDrives()
        {
            int rev = Vfs.DriveRev; var slow = new TaskCompletionSource<VItem>(); var quick = Task.FromResult(new VItem { Name = "Q:  빠름", Path = "Q:\\" }); var sw = Stopwatch.StartNew(); var l = Vfs.Drives_(new List<(string, Task<VItem>)> { ("Q:\\", quick), ("Z:\\", slow.Task) }, 200);
            Eq("늦는 드라이브를 기다리지 않음", sw.ElapsedMilliseconds < 1500, true); Eq("확인 중으로 보임", l[0].Name + "|" + l[1].Name + "|" + l[1].Extra, "Q:  빠름|Z:|" + I18n.T("확인 중…")); slow.SetResult(new VItem { Name = "Z:  늦음", Path = "Z:\\" }); for (int i = 0; i < 100 && Vfs.DriveRev == rev; i++) Thread.Sleep(10); Eq("답이 오면 알림", Vfs.DriveRev > rev, true); l = Vfs.Drives_(new List<(string, Task<VItem>)> { ("Z:\\", new TaskCompletionSource<VItem>().Task) }, 20); Eq("다음에는 전에 본 것", l[0].Name, "Z:  늦음");
        }
    }
}
