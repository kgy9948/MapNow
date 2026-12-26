using System;
using System.Collections.Generic;
using System.Linq;
using NowKit;
using NowKit.UI;

namespace MapNow
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            var meta = new AppMeta
            {
                Name = "SwiftHaul", OldNames = new[] { "MapNow" }, Repo = "kgy9948/SwiftHaul", Brand = System.Drawing.Color.FromArgb(0x0A, 0x6F, 0xB8), BrandDark = System.Drawing.Color.FromArgb(0x2A, 0x99, 0xEA), DescKo = "파일 관리 · 바로 찾기 · 빠르고 안전한 복사", DescEn = "File manager, instant search, fast and safe copy",
                UpdateKo = "복사 · 이동이 모두 끝난 뒤에 설치합니다. 작업이 남아 있으면 시작하지 않습니다.", UpdateEn = "This installs only after every copy and move has finished. It will not start while jobs remain.", Categories = "Utility;FileTools;FileManager;", CanAutostart = true, Boot = () => (BootScene.Light, BootScene.Dark, BootScene.Ms, BootScene.Parts),
            };
            return NowApp.Run(args, meta, () => new MainWindow(), Commands.Run, () => { Cli.Out("SwiftHaul " + Kit.Version + " — " + (I18n.En ? meta.DescEn : meta.DescKo)); Cli.Out(I18n.T("사용법: swifthaul <명령> [옵션] [--json] [-q] [-y]")); for (int i = 0; i < Commands.Help.Length; i += 2) { Cli.Out("  " + I18n.T(Commands.Help[i])); Cli.Out("      " + I18n.T(Commands.Help[i + 1])); } });
        }
    }
}
