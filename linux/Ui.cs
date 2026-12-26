// 화면들이 함께 쓰는 것: 클립보드 · 끌어 놓기 · 같은 이름 묻기 · 아이콘 · 모드 이름
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using NowKit;
using NowKit.UI;

namespace MapNow
{
    /// <summary>세 모드의 이름은 여기 한 곳에만</summary>
    static class Modes { public const string Search = "SwiftSearch", MV = "SwiftMV", Command = "SwiftCommand"; public static string Start { get => Kit.Get("mode.start", "command"); set => Kit.Set("mode.start", value); } public static bool LineUp { get => Kit.Get("find.look", "A") == "B"; set => Kit.Set("find.look", value ? "B" : "A"); } }

    static class Board
    {
        static readonly DataFormat<byte[]> Gnome = DataFormat.CreateBytesPlatformFormat("x-special/gnome-copied-files"), Kde = DataFormat.CreateBytesPlatformFormat("application/x-kde-cutselection"), Uris = DataFormat.CreateBytesPlatformFormat("text/uri-list");
        static string Uri_(string p) => "file://" + string.Join("/", p.Split('/').Select(Uri.EscapeDataString));
        /// <summary>파일 관리자들이 알아듣는 모양으로 (복사인지 잘라내기인지까지)</summary>
        public static async Task Put(Visual v, IList<string> l, bool cut)
        {
            var c = TopLevel.GetTopLevel(v)?.Clipboard; if (c == null || l.Count == 0) return; var i = new DataTransferItem(); string u = string.Join("\n", l.Select(Uri_)); i.Set(Gnome, Encoding.UTF8.GetBytes((cut ? "cut\n" : "copy\n") + u)); i.Set(Uris, Encoding.UTF8.GetBytes(u.Replace("\n", "\r\n") + "\r\n")); i.Set(Kde, new[] { (byte)(cut ? '1' : '0') }); i.SetText(string.Join("\n", l)); var d = new DataTransfer(); d.Add(i); await c.SetDataAsync(d);
        }
        public static async Task<(List<string> files, bool cut)> Get(Visual v)
        {
            var c = TopLevel.GetTopLevel(v)?.Clipboard; if (c == null) return (new(), false); bool cut = false; string t = null; if (await c.TryGetValueAsync(Gnome) is { Length: > 0 } g) { t = Encoding.UTF8.GetString(g); cut = t.StartsWith("cut"); t = t.Substring(t.IndexOf('\n') + 1); } else if (await c.TryGetValueAsync(Uris) is { Length: > 0 } b) { t = Encoding.UTF8.GetString(b); cut = await c.TryGetValueAsync(Kde) is { Length: > 0 } k && k[0] == '1'; }
            return (t == null ? new() : Paths(t), cut);
        }
        public static List<string> Paths(string t) => t.Split('\n').Select(x => x.Trim('\r', '\0', ' ')).Where(x => x.StartsWith("file://")).Select(x => { try { return new Uri(x).LocalPath; } catch (UriFormatException) { return null; } }).Where(x => x != null && Nix.Stat(x) != null).ToList();
        public static async Task Clear(Visual v) { if (TopLevel.GetTopLevel(v)?.Clipboard is { } c) await c.ClearAsync(); }
        public static async Task Text(Visual v, string s) { if (TopLevel.GetTopLevel(v)?.Clipboard is { } c) await c.SetTextAsync(s); }
    }

    static class Drag
    {
        /// <summary>지금 이 앱에서 끌고 있는 것</summary>
        public static List<string> Now;
        /// <summary>목록에서 끌기 시작 (열 점 넘게 움직였을 때)</summary>
        public static void From(Control src, Func<object, bool> onRow, Func<List<string>> files)
        {
            // 여러 개 고른 것 위를 누르면, 끌지 않고 뗄 때에야 고른 것을 바꿈 (그래야 여러 개를 함께 끌 수 있음)
            if (src is ListBox box) { object held = null; bool ctrl = false; box.AddHandler(InputElement.PointerPressedEvent, (s, e) => { held = null; var r = (e.Source as Control)?.DataContext as TRow; ctrl = e.KeyModifiers == KeyModifiers.Control; if (r == null || e.ClickCount != 1 || !e.GetCurrentPoint(box).Properties.IsLeftButtonPressed || !box.SelectedItems.Contains(r) || !(ctrl || e.KeyModifiers == 0 && box.SelectedItems.Count > 1)) return; held = r; e.Handled = true; }, RoutingStrategies.Tunnel); box.AddHandler(InputElement.PointerReleasedEvent, (s, e) => { if (held == null || Now != null) { held = null; return; } if (ctrl) box.SelectedItems.Remove(held); else { box.SelectedItems.Clear(); box.SelectedItem = held; } held = null; }, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true); }
            PointerPressedEventArgs down = null; Point at = default; src.AddHandler(InputElement.PointerPressedEvent, (s, e) => { down = e.GetCurrentPoint(src).Properties.IsLeftButtonPressed && onRow(e.Source) ? e : null; at = e.GetPosition(src); }, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
            src.AddHandler(InputElement.PointerMovedEvent, async (s, e) =>
            {
                if (down == null || Now != null || !e.GetCurrentPoint(src).Properties.IsLeftButtonPressed) return; var p = e.GetPosition(src); if (Math.Abs(p.X - at.X) + Math.Abs(p.Y - at.Y) < 10) return; var from = down; down = null; var l = files(); if (l == null || l.Count == 0) return; Now = l;
                try { var sp = TopLevel.GetTopLevel(src).StorageProvider; var d = new DataTransfer(); foreach (var f in l) { IStorageItem it = Directory.Exists(f) ? await sp.TryGetFolderFromPathAsync(new Uri("file://" + string.Join("/", f.Split('/').Select(Uri.EscapeDataString)))) : await sp.TryGetFileFromPathAsync(new Uri("file://" + string.Join("/", f.Split('/').Select(Uri.EscapeDataString)))); if (it != null) d.Add(DataTransferItem.CreateFile(it)); } await DragDrop.DoDragDropAsync(from, d, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); }
                catch (Exception ex) { Kit.Log("끌기: " + ex.Message); } finally { Now = null; }
            }, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
        }
        public static List<string> Files(DragEventArgs e) => e.DataTransfer.TryGetFiles()?.Select(x => x.Path is { IsAbsoluteUri: true, IsFile: true } u ? u.LocalPath : null).Where(x => x != null).ToList() ?? new();
        /// <summary>놓으면 할 일: Ctrl = 복사 · Shift = 이동 · 그냥이면 같은 디스크는 이동, 다른 디스크는 복사</summary>
        public static OpKind Op(DragEventArgs e, List<string> l, string dest) => (e.KeyModifiers & KeyModifiers.Control) != 0 ? OpKind.Copy : (e.KeyModifiers & KeyModifiers.Shift) != 0 ? OpKind.Move : l.Count > 0 && l.All(p => Nix.Stat(p)?.Dev == Nix.Stat(dest, true)?.Dev) ? OpKind.Move : OpKind.Copy;
    }

    static class Ask
    {
        /// <summary>작업 스레드에서 부르는 물음을 창에 띄움. 창이 없으면 건너뛰기</summary>
        public static Func<Job, ConflictInfo, (ConflictChoice, bool)> Name(Window w) => (j, i) =>
        {
            return Dispatcher.UIThread.InvokeAsync(async () =>
            {
                NowApp.ShowMain(); bool all = false; TCheck c = null; string D(long n, DateTime t) => Kit.Size(n) + " · " + t.ToString("yyyy-MM-dd HH:mm:ss"); bool newer = i.SrcTime > i.DstTime.AddSeconds(2), older = i.DstTime > i.SrcTime.AddSeconds(2);
                int r = await Dialogs.Custom(w, "같은 이름이 있습니다", KitWindow.Tilde(i.Dst), new[] { "덮어쓰기", "건너뛰기", "둘 다 남기기", "작업 멈추기" }, b => { b.EscCloses = false; b.Body.Children.Add(L.Text(I18n.T("원본") + ": " + D(i.Item.Size, i.SrcTime) + (newer ? "  ·  " + I18n.T("더 새것") : ""))); b.Body.Children.Add(L.Text(I18n.T("대상") + ": " + D(i.DstSize, i.DstTime) + (older ? "  ·  " + I18n.T("더 새것") : ""))); b.Body.Children.Add(c = new TCheck("남은 것에도 모두 이렇게")); c.CheckedChanged += (s, e) => all = c.Checked; });
                return (r switch { 0 => ConflictChoice.Overwrite, 1 => ConflictChoice.Skip, 2 => ConflictChoice.Rename, _ => ConflictChoice.Cancel }, all);
            }).GetAwaiter().GetResult();
        };
        public static Func<Job, string, bool> Sure(Window w) => (j, m) => Dispatcher.UIThread.InvokeAsync(async () => { NowApp.ShowMain(); return await Dialogs.Confirm(w, m, "계속", "멈추기"); }).GetAwaiter().GetResult();
        public static string Why(Exception ex) => I18n.T(Nix.Say(ex));
        /// <summary>끝난 작업에서 못 한 것 보기</summary>
        public static Task Failed(Window w, Job j) => Dialogs.Custom(w, "하지 못한 것", I18n.F("{0}개는 하지 못했습니다. 그 파일들은 제자리에 그대로 있습니다.", j.Failed.Count), new[] { "확인" }, b => { b.Body.Children.Add(new ScrollViewer { MaxHeight = 320, Content = L.Mono(string.Join("\n", j.Failed.Take(300).Select(f => f.Src + "\n    " + f.Error)) + (j.Failed.Count > 300 ? "\n…" : "")) }); }, 640);
        public static string Say(Job j) => j.State switch { JobState.Done => I18n.F("끝남 · 파일 {0}개 · {1} · {2}초", j.DoneFiles.ToString("N0"), Kit.Size(j.CopiedBytes), j.Elapsed.TotalSeconds.ToString("0.0")), JobState.Canceled => j.Message ?? I18n.T("멈춤"), JobState.Failed => j.Message ?? I18n.F("{0}개를 하지 못했습니다", j.Failed.Count), JobState.Queued => j.Held ? I18n.T("잠시 둠") : I18n.T("앞의 작업을 기다리는 중"), JobState.Paused => I18n.T("잠시 멈춤"), _ => I18n.F("{0} / {1} · {2}/초 · {3}", Kit.Size(j.DoneBytes), Kit.Size(j.TotalBytes) + (j.ScanDone ? "" : "+"), Kit.Size(Commands.Speed(j)), j.ScanDone && j.WorkTotal > j.Work ? Commands.Eta((j.WorkTotal - j.Work) / Math.Max(1, Commands.Speed(j))) : I18n.T("세는 중")) };
    }
}
