// 이 앱이 어디서 도는지: 시험 중에는 사용자가 켜 둔 진짜 SwiftHaul · 탐색기 등록 · 관리자 확인 창 · 단축키와 절대 섞이지 않게.
// 시험으로 보는 것: NOWKIT_AUTOSTART_SIM 이 있음 · 실행 파일이 SwiftHaul 이 아님(시험 프로그램) · 옆에 swift-test 파일이 있음
using System;
using System.IO;
using System.Reflection;

namespace MapNow
{
    public static class App
    {
        /// <summary>시험에서 드라이브처럼 보일 지어낸 폴더들</summary>
        public static string[] FakeDrives => (Environment.GetEnvironmentVariable("SWIFT_TEST_DRIVES") ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
        public static readonly string Test = Make();
        static string Make()
        {
            var s = Environment.GetEnvironmentVariable("NOWKIT_AUTOSTART_SIM"); if (!string.IsNullOrEmpty(s)) return ".t" + (uint)StringComparer.OrdinalIgnoreCase.GetHashCode(s);
            try { var a = Assembly.GetEntryAssembly(); if (a != null && a.GetName().Name != "SwiftHaul") return ".tests"; if (a != null && File.Exists(Path.Combine(Path.GetDirectoryName(a.Location), "swift-test"))) return ".tagged"; } catch { } return "";
        }
    }
}
