// 색인의 리눅스 쪽: 폴더마다 자식 사슬을 두어 바뀐 폴더 하나를 전체를 훑지 않고 맞춤 (Windows 는 NTFS 파일 번호로)
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace MapNow.Find
{
    public unsafe sealed partial class Index
    {
        Col<int> _first, _next; int _kidsTo, _kidsEpoch = -1;
        readonly object _lk = new();
        /// <summary>새 항목을 부모의 사슬에 이음. 찾는 스레드 여럿이 읽기 잠금 안에서 함께 불러도 됨</summary>
        void Link()
        {
            if (_kidsEpoch == Epoch && System.Threading.Volatile.Read(ref _kidsTo) == Count && Count > 0) return; lock (_lk)
            {
                if (_first == null) { _first = new Col<int>(MaxE); _next = new Col<int>(MaxE); } int from = _kidsEpoch == Epoch ? _kidsTo : 0, n = Count; _first.Ensure(n + 1); _next.Ensure(n + 1); for (int e = from; e < n; e++) _first.P[e] = 0;
                for (int e = from; e < n; e++) { int p = _parent.P[e]; if (p < 0) { _next.P[e] = 0; continue; } _next.P[e] = _first.P[p]; _first.P[p] = e + 1; } _kidsEpoch = Epoch; System.Threading.Volatile.Write(ref _kidsTo, n);
            }
        }
        public IEnumerable<int> Kids(int dir) { for (int e = First(dir); e > 0; e = Next(e - 1)) if (!IsDead(e - 1)) yield return e - 1; } int First(int d) => _first.P[d]; int Next(int e) => _next.P[e];
        public int Child(int dir, string name) { foreach (int e in Kids(dir)) if (Is(_name.P[e], name)) return e; return -1; }
        /// <summary>진짜 경로 (/ 로 나눔)</summary>
        public string OnDisk(int e) { var st = new List<string>(12); for (int k = e, g = 0; k >= 0 && _parent.P[k] >= 0 && g < 4096; k = _parent.P[k], g++) st.Add(Name(k)); if (st.Count == 0) return "/"; var b = new StringBuilder(); for (int i = st.Count - 1; i >= 0; i--) b.Append('/').Append(st[i]); return b.ToString(); }
        public int At(string path) { if (Vols.Count == 0) return -1; Link(); int e = Vols[0].Root; foreach (var s in path.Split('/', StringSplitOptions.RemoveEmptyEntries)) { e = Child(e, s); if (e < 0) return -1; } return e; }
        /// <summary>폴더 하나를 지금 목록과 맞춤 (쓰기 잠금 안에서). 새로 생긴 폴더들을 돌려줌. gone = 없어진 폴더 항목마다</summary>
        public List<(int e, string name)> Sync(Vol v, int dir, List<Item> now, Action<int> gone = null)
        {
            Link(); var add = new List<(int, string)>(); var have = new Dictionary<string, int>(StringComparer.Ordinal); foreach (int e in Kids(dir)) have[Name(e)] = e;
            foreach (var i in now)
            {
                uint mt = Sec(i.Written), ct = Sec(i.Created); if (have.TryGetValue(i.Name, out int e) && IsDir(e) == i.Dir) { have.Remove(i.Name); if (_mt.P[e] != mt || _ct.P[e] != ct || _attr.P[e] != (ushort)(i.Attr & 0xFFEF | (i.Dir ? 0x10u : 0)) || !i.Dir && Size(e) != i.Size) { Put(e, i.Dir, i.Attr, i.Size, mt, ct); Version++; } continue; }
                e = Add(v, dir, i.Name); Put(e, i.Dir, i.Attr, i.Size, mt, ct); Version++; if (i.Dir) add.Add((e, i.Name));
            }
            foreach (var e in have.Values) Drop(e, gone); Link(); return add;
        }
        /// <summary>항목 하나를 지금 모습으로 (i = null 이면 없어짐). 새 폴더면 번호, 아니면 -1</summary>
        public int One(Vol v, int dir, string name, Item i, Action<int> gone = null)
        {
            Link(); int e = Child(dir, name); if (e >= 0 && (i == null || IsDir(e) != i.Dir)) { Drop(e, gone); e = -1; } if (i == null) return -1; bool fresh = e < 0; if (fresh) { e = Add(v, dir, name); Link(); } Put(e, i.Dir, i.Attr, i.Size, Sec(i.Written), Sec(i.Created)); Version++; return fresh && i.Dir ? e : -1;
        }
        public void Drop(int top, Action<int> gone = null) { var st = new Stack<int>(); st.Push(top); while (st.Count > 0) { int e = st.Pop(); if (IsDir(e)) { foreach (int k in Kids(e)) st.Push(k); gone?.Invoke(e); } Kill(e); } Version++; }
        public void SetTime(int e, uint mt) { _mt.P[e] = mt; }
        /// <summary>1970년부터의 나노초 → 색인이 받는 시각</summary>
        public static long Ft(long ns) => ns == 0 ? 0 : ns / 100 + 116444736000000000L;
    }
}
