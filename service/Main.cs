// SwiftHaul 색인 서비스. 로컬 시스템 계정으로 돌지만: 읽기만 하고, 물음은 세 가지뿐이고, 이 PC 에 로그인한 관리자에게만 답한다.
using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Runtime.InteropServices;
using System.Threading;

namespace MapNow.Service
{
    sealed class IndexService : ServiceBase
    {
        PipeServer _s; Timer _day; public IndexService() { ServiceName = Find.Proto.Service; CanStop = true; CanShutdown = true; AutoLog = false; }
        protected override void OnStart(string[] a)
        {
            // 여기서 Stop() 을 부르면 그 뒤에 '돌고 있음' 으로 바뀔 수 있어 예외로 끝냄 (까닭은 종료 코드로 Windows 기록에 남음)
            if (!SafeHome()) { ExitCode = 5; throw new InvalidOperationException("The service folder can be changed by other users."); } var home = Path.GetDirectoryName(typeof(IndexService).Assembly.Location);
            _s = new PipeServer(Find.Proto.Pipe, new Find.Answerer(c => new Find.RawVol(c), Drives.List), PipeServer.Who.Admins); _s.Asked += () => Left.Seen(home, DateTime.UtcNow); _s.Died += ex => { ExitCode = 231; Stop(); };   /* 이름을 끝내 못 얻음: 하는 일 없이 떠 있지 않음 */ _s.Start();
            // 앱이 없어진 지 오래면 물러남: 켤 때와 하루에 한 번 (빠른 시작을 쓰면 서비스가 몇 달씩 다시 켜지지 않음)
            _day = new Timer(_ => { try { if (!Left.Alone(home, DateTime.UtcNow)) return; Left.Go(home); Stop(); } catch (Exception) { } }, null, TimeSpan.FromSeconds(3), TimeSpan.FromHours(24));
        }
        protected override void OnStop() { _day?.Dispose(); _s?.Stop(); } protected override void OnShutdown() { _s?.Stop(); }

        /// <summary>내 실행 파일 · 폴더를 보통 프로그램이 바꿀 수 있으면 돌지 않음</summary>
        static bool SafeHome()
        {
            try
            {
                var exe = typeof(IndexService).Assembly.Location; var ok = new[] { "S-1-5-18", "S-1-5-32-544", "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", "S-1-3-0" };
                foreach (var rules in new[] { (CommonObjectSecurity)File.GetAccessControl(exe), Directory.GetAccessControl(Path.GetDirectoryName(exe)) }) foreach (FileSystemAccessRule r in rules.GetAccessRules(true, true, typeof(SecurityIdentifier))) if (r.AccessControlType == AccessControlType.Allow && (r.FileSystemRights & (FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership)) != 0 && Array.IndexOf(ok, r.IdentityReference.Value) < 0) return false;
                foreach (var o in new[] { File.GetAccessControl(exe).GetOwner(typeof(SecurityIdentifier)), Directory.GetAccessControl(Path.GetDirectoryName(exe)).GetOwner(typeof(SecurityIdentifier)) }) if (o == null || Array.IndexOf(ok, o.Value) < 0) return false;   // 주인은 권한을 바꿀 수 있음
                return true;
            }
            catch { return false; }
        }
        [DllImport("kernel32.dll")] static extern int SetErrorMode(int m); static void Main() { SetErrorMode(0x8003);   /* 빈 카드 리더에서 '디스크를 넣으세요' 창을 띄우지 않음 */ ServiceBase.Run(new IndexService()); }
    }
}
