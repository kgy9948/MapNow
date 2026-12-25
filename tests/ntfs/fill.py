# 시험 이미지에 지어낸 파일을 채우고, 있어야 할 이름 · 크기 · 시각을 글로 적음 (종류 \t 크기 \t 시각 \t 경로)
import os, sys, random, struct, unicodedata
M, N = sys.argv[1], int(sys.argv[2]); r = random.Random(7); os.chdir(M); w = "report 사진 index main data 여행 lib backup 문서 plan setup 영상 note".split(); e = "txt jpg png dll js docx hwp mp4 log".split()
def put(p, n=0, t=None):
    with open(p, 'wb') as f:
        if n: f.write(b'x' * n)
    if t: os.utime(p, (t, t))
dirs = ['.']; hold = []
for i in range(max(3, N // 60)):
    d = os.path.join(r.choice(dirs[-400:]), "%s %d" % (r.choice(w), i)); os.mkdir(d); dirs.append(d)
for i in range(N):
    p = os.path.join(r.choice(dirs), "%s_%d.%s" % (r.choice(w), i, r.choice(e))); put(p, r.choice([0, 10, 300, 700, 5000]) if i % 9 == 0 else 0, 1500000000 + i * 60)
    if i % 11 == 0: hold.append(p)          # 나중에 지울 것 → 빈 기록 · 다시 쓰는 기록
    if i == N // 2:
        # 빈 곳을 조각내 MFT 가 나뉘어 자라게
        for k in range(1500 if N > 10000 else 200): put("frag%d.bin" % k, 8192)
        for k in range(0, 1500 if N > 10000 else 200, 2): os.remove("frag%d.bin" % k)
for p in hold: os.remove(p)
os.mkdir("odd"); os.chdir("odd")
put("가" * 200 + ".txt", 3); put("a" * 251 + ".txt", 1); put(unicodedata.normalize('NFD', "풀어쓴 한글") + ".txt", 5); put("😀 emoji 𠮷.png", 9); put(" lead space", 1); put("dots...x", 1); put("UPPER.TXT", 2); put("noext", 2); put("%#&'()+,;=@[]^`{}~!.x", 1)
put("one name.txt", 1234)
os.link("one name.txt", "second name.txt"); os.mkdir("links"); os.link("one name.txt", "links/third name.txt")
put("many.txt", 77)
for i in range(400): os.link("many.txt", "links/%s link %03d.txt" % (r.choice(w), i))   # 이름이 많아 속성 목록이 생김
with open("hole.bin", "wb") as f: f.truncate(3 << 30 if N > 10000 else 50 << 20); f.seek(1 << 20); f.write(b"y" * 100)
# 아주 조각난 파일 (속성 목록 + 이어지는 기록)
a, b = open("frag a.bin", "wb", 0), open("frag b.bin", "wb", 0)
for i in range(3000 if N > 10000 else 600): a.write(b"a" * 4096); b.write(b"b" * 4096)
a.close(); b.close()
os.mkdir("packed")
try:
    at = struct.unpack("<I", os.getxattr("packed", "system.ntfs_attrib"))[0]; os.setxattr("packed", "system.ntfs_attrib", struct.pack("<I", at | 0x800))
except OSError as x: print("no compression: %s" % x, file=sys.stderr)
put("packed/zeros.bin", 3000000); put("packed/small.txt", 40)
os.chdir(".."); os.rename(dirs[5], "moved folder")
os.sync()
for base, ds, fs in os.walk("."):
    for n in ds + fs:
        p = os.path.join(base, n); s = os.lstat(p); print("%s\t%d\t%d\t%s" % ('d' if n in ds else 'f', 0 if n in ds else s.st_size, int(s.st_mtime), p[2:]))
