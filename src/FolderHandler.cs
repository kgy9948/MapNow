// 다른 프로그램이 여는 폴더와 Win+E 를 SwiftCommand 로 (꺼진 것이 기본). 내 계정(HKCU)에만 적고, 앞의 값을 그대로 적어 두었다가 끌 때 되돌림. 탐색기 자체는 건드리지 않음
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;
using NowKit;

namespace MapNow
{
    /// <summary>HKCU 아래 글 값만 읽고 쓰는 창구. 시험에서는 메모리로 바꿔 끼움</summary>
    public interface IReg { string Get(string key, string name); void Set(string key, string name, string value); void Del(string key, string name); bool Has(string key); /// <summary>값도 하위 키도 없을 때만 지움</summary>
        void Prune(string key); }
    sealed class RealReg : IReg
    {
        public string Get(string k, string n) { using (var r = Registry.CurrentUser.OpenSubKey(k)) return r?.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string; } public void Set(string k, string n, string v) { using (var r = Registry.CurrentUser.CreateSubKey(k)) r.SetValue(n, v, RegistryValueKind.String); } public void Del(string k, string n) { using (var r = Registry.CurrentUser.OpenSubKey(k, true)) r?.DeleteValue(n, false); } public bool Has(string k) { using (var r = Registry.CurrentUser.OpenSubKey(k)) return r != null; }
        public void Prune(string k) { using (var r = Registry.CurrentUser.OpenSubKey(k)) if (r == null || r.ValueCount > 0 || r.SubKeyCount > 0) return; Registry.CurrentUser.DeleteSubKey(k, false); }
    }

    public static class FolderHandler
    {
        const string C = @"Software\Classes\", Mine = @"Software\NAMU.LABS\SwiftHaul\FolderHandler", Verb = "swifthaul", WinE = C + @"CLSID\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}\shell\opennewwindow"; static readonly string[] Classes = { "Directory", "Drive" }; const string None = "\u0001없음";
        /// <summary>시험용 · 진짜는 처음 쓸 때. 시험 사본에서는 진짜 레지스트리를 절대 열지 않음</summary>
        public static IReg Store; static IReg R => Store ?? (App.Test.Length > 0 ? throw new InvalidOperationException("test") : Store = new RealReg());
        static string Cmd(string exe, string rest) => "\"" + exe + "\" " + rest;

        public static bool FoldersOn { get { try { return Classes.All(c => R.Get(C + c + @"\shell", "") == Verb); } catch (InvalidOperationException) { return false; } } } public static bool WinEOn { get { try { return (R.Get(WinE + @"\command", "") ?? "").IndexOf("SwiftHaul", StringComparison.OrdinalIgnoreCase) >= 0; } catch (InvalidOperationException) { return false; } } }
        /// <summary>켤 수 없는 까닭 (null = 됨). 포터블은 폴더째 지우면 폴더가 열리지 않게 되므로 설치한 것만</summary>
        public static string Why => Kit.Portable && Store == null ? I18n.T("설치한 SwiftHaul 에서만 켤 수 있습니다. 포터블은 폴더째 지우면 Windows 가 폴더를 열지 못하게 되기 때문입니다.") : null;

        // 앞의 값을 한 번만 적어 둠 (두 번 켜도 처음 값을 잃지 않게)
        static void Save(string key, string name) { string at = key + "|" + name; if (R.Get(Mine, at) == null) R.Set(Mine, at, R.Get(key, name) ?? None); }
        /// <summary>아직 우리가 적은 값일 때만 앞의 값으로. 그 사이 다른 프로그램이 바꿨으면 그대로 둠</summary>
        static void Back(string key, string name, Func<string, bool> ours) { string at = key + "|" + name, was = R.Get(Mine, at), now = R.Get(key, name); if (now != null && ours(now)) { if (was == null || was == None) R.Del(key, name); else R.Set(key, name, was); } if (was != null) R.Del(Mine, at); }

        public static void SetFolders(bool on, string exe)
        {
            foreach (var c in Classes)
            {
                string sh = C + c + @"\shell", v = sh + "\\" + Verb; if (on) { R.Set(v, "", Modes.Fill(I18n.T("{C} 로 열기"))); R.Set(v, "Icon", "\"" + exe + "\",0"); R.Set(v + @"\command", "", Cmd(exe, "open \"%1\"")); Save(sh, ""); R.Set(sh, "", Verb); /* 기본 동작은 맨 마지막에: 도중에 멈춰도 폴더가 열림 */ }
                else { Back(sh, "", x => x == Verb); foreach (var (k, n) in new[] { (v + @"\command", ""), (v, ""), (v, "Icon") }) R.Del(k, n); foreach (var k in new[] { v + @"\command", v, sh, C + c }) R.Prune(k); }
            }
            Clean();
        }
        public static void SetWinE(bool on, string exe)
        {
            string k = WinE + @"\command"; if (on) { Save(k, "DelegateExecute"); Save(k, ""); R.Set(k, "", Cmd(exe, "--command")); R.Set(k, "DelegateExecute", ""); }
            else { bool mine = (R.Get(k, "") ?? "").IndexOf("SwiftHaul", StringComparison.OrdinalIgnoreCase) >= 0; Back(k, "DelegateExecute", x => mine && x == ""); Back(k, "", x => x.IndexOf("SwiftHaul", StringComparison.OrdinalIgnoreCase) >= 0); foreach (var q in new[] { k, WinE, C + @"CLSID\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}\shell", C + @"CLSID\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}", C + "CLSID" }) R.Prune(q); }
            Clean();
        }
        static void Clean() { R.Prune(Mine); R.Prune(@"Software\NAMU.LABS\SwiftHaul"); R.Prune(@"Software\NAMU.LABS"); }
        /// <summary>켤 때마다: 앱을 옮겼으면 새 자리로 고쳐 적음 (켜 둔 것만)</summary>
        public static void Sync(string exe) { if (Why != null) return; if (FoldersOn && R.Get(C + @"Directory\shell\" + Verb + @"\command", "") != Cmd(exe, "open \"%1\"")) SetFolders(true, exe); if (WinEOn && R.Get(WinE + @"\command", "") != Cmd(exe, "--command")) SetWinE(true, exe); }
        /// <summary>앱을 지울 때 모두 되돌림</summary>
        public static void Remove() { try { SetFolders(false, ""); SetWinE(false, ""); } catch (InvalidOperationException) { } }
    }
}
