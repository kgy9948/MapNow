// SwiftHaul 색인 서비스. 로컬 시스템 계정으로 돌지만: 읽기만 하고, 물음은 세 가지뿐이고, 이 PC 에 로그인한 관리자에게만 답한다.
using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Runtime.InteropServices;

namespace MapNow.Service
{
    sealed class IndexService : ServiceBase
    {
        PipeServer _s; public IndexService() { ServiceName = Find.Proto.Service; CanStop = true; CanShutdown = true; AutoLog = false; }
        protected override void OnStart(string[] a)
        {
            if (!SafeHome()) { ExitCode = 5; Stop(); return; } var home = Path.GetDirectoryName(typeof(IndexService).Assembly.Location);
            if (Left.Alone(home, DateTime.UtcNow)) { Left.Go(home); Stop(); return; }
            _s = new PipeServer(Find.Proto.Pipe, new Find.Answerer(c => new Find.RawVol(c), Drives.List), PipeServer.Who.Admins); _s.Asked += () => Left.Seen(home, DateTime.UtcNow); _s.Start();
        }
        protected override void OnStop() { _s?.Stop(); } protected override void OnShutdown() { _s?.Stop(); }

        /// <summary>내 실행 파일 · 폴더를 보통 프로그램이 바꿀 수 있으면 돌지 않음</summary>
        static bool SafeHome()
        {
            try
            {
                var exe = typeof(IndexService).Assembly.Location; var ok = new[] { "S-1-5-18", "S-1-5-32-544", "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", "S-1-3-0" };
                foreach (var rules in new[] { (CommonObjectSecurity)File.GetAccessControl(exe), Directory.GetAccessControl(Path.GetDirectoryName(exe)) }) foreach (FileSystemAccessRule r in rules.GetAccessRules(true, true, typeof(SecurityIdentifier))) if (r.AccessControlType == AccessControlType.Allow && (r.FileSystemRights & (FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership)) != 0 && Array.IndexOf(ok, r.IdentityReference.Value) < 0) return false;
                return true;
            }
            catch { return false; }
        }
        static void Main() { ServiceBase.Run(new IndexService()); }
    }
}
