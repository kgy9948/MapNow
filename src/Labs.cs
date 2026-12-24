// 실험실: 기본 꺼짐 · 불안정하거나 바뀔 수 있는 기능
using NowKit;

namespace MapNow
{
    public static class Labs
    {
        public const string Warning = "실험 기능은 불안정하거나 예고 없이 바뀌거나 빠질 수 있습니다. 문제가 생기면 끄세요.";
        public sealed class Lab { public string Id, Name, Desc; public bool Risky; }
        public static readonly Lab[] All =
        {
            new Lab { Id = "quiet", Name = "뒤에서 조용히 복사",
                Desc = "복사 · 이동하는 동안 SwiftHaul 을 Windows 의 '백그라운드 모드'(CPU · 디스크 · 메모리 우선순위 낮춤)로 돌려, 큰 작업 중에도 게임 · 다른 프로그램이 버벅이지 않게 합니다. 작업은 느려질 수 있습니다." },
            new Lab { Id = "limit", Name = "속도 제한",
                Desc = "작업마다 정한 속도(MB/s)를 넘지 않게 합니다. 네트워크 공유 폴더로 보낼 때 다른 사람의 인터넷 · NAS 가 느려지지 않게, 또는 외장 디스크가 뜨거워지지 않게." },
            new Lab { Id = "autoclose", Name = "다 끝나면 창 닫기", Risky = true,
                Desc = "탐색기 메뉴 · 끌어서 놓기로 시작한 작업이 모두 오류 없이 끝나면 SwiftHaul 창을 자동으로 닫습니다 (실패한 항목이 있으면 열어 둠)." },
        };
        public static bool On(string id) => Kit.GetBool("lab." + id, false);
        public static void Set(string id, bool on) => Kit.Set("lab." + id, on ? (object)true : null);
        public static int LimitMBps { get => (int)Kit.GetNum("lab.limit.mbps", 50); set => Kit.Set("lab.limit.mbps", value); }
    }
}
