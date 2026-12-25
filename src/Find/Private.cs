// 색인 파일은 모든 파일의 이름을 담고 있어, 나(와 관리자 · Windows)만 읽을 수 있는 폴더에 둠.
//   · 포터블 판은 앱 옆(data\index)이 먼저. 권한을 정할 수 없는 곳(exFAT USB · 남이 만든 폴더)이면 %LOCALAPPDATA% 로
using System;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;

namespace MapNow.Find
{
    public static class Private
    {
        const string Sys = "S-1-5-18"; static string Me { get { using (var id = WindowsIdentity.GetCurrent()) return id.User.Value; } }
        const FileSystemRights Any = FileSystemRights.ReadData | FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;
        /// <summary>나 · 관리자 · Windows 말고는 읽지도 바꾸지도 못하는지</summary>
        public static bool Closed(string path)
        {
            var ok = new[] { Me, Sys, Admins.Sid }; var s = Directory.Exists(path) ? (FileSystemSecurity)Directory.GetAccessControl(path) : File.GetAccessControl(path); if (!ok.Contains(s.GetOwner(typeof(SecurityIdentifier))?.Value)) return false; if (new RawSecurityDescriptor(s.GetSecurityDescriptorBinaryForm(), 0).DiscretionaryAcl == null) return false;
            foreach (FileSystemAccessRule r in s.GetAccessRules(true, true, typeof(SecurityIdentifier))) if (r.AccessControlType == AccessControlType.Allow && ((r.FileSystemRights & Any) != 0 || ((int)r.FileSystemRights & unchecked((int)0xF0000000)) != 0) && !ok.Contains(r.IdentityReference.Value)) return false; return true;
        }
        /// <summary>폴더를 만들거나(있으면 권한을 고쳐) 안의 파일까지 확인. 그럴 수 없는 곳이면 false. 고칠 수 없는 옛 파일은 지움 (다시 만들 수 있는 것)</summary>
        public static bool Make(string dir)
        {
            try
            {
                if (Directory.Exists(dir) && (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return false; bool shut = Directory.Exists(dir) && Closed(dir);
                if (!shut)
                {
                    var s = new DirectorySecurity(); s.SetAccessRuleProtection(true, false); foreach (var sid in new[] { Me, Sys, Admins.Sid }) s.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid), FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                    if (!Directory.Exists(dir)) { Directory.CreateDirectory(Path.GetDirectoryName(dir)); Directory.CreateDirectory(dir, s); } else Directory.SetAccessControl(dir, s); if (!Closed(dir)) return false;
                }
                foreach (var f in Directory.GetFiles(dir)) { if (Closed(f)) continue; try { var fs = new FileSecurity(); fs.SetAccessRuleProtection(false, false); File.SetAccessControl(f, fs); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } if (!Closed(f)) File.Delete(f); }
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException || ex is PlatformNotSupportedException || ex is NotSupportedException || ex is ArgumentException) { return false; }
        }
    }
}
