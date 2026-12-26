# SwiftHaul

(옛 이름: MapNow · formerly MapNow)

**탐색기보다 빠른 파일 복사 · 이동 — 디스크를 알아보고, 기다리지 않고, 검증까지.**
**File copy and move that beats Explorer — disk-aware, no waiting, verified.**

**[🌐 웹사이트 · Website](https://kgy9948.github.io/SwiftHaul/)** · [다운로드 · Download](../../releases/latest)

![SwiftSearch](docs/img/search-dark.png)

## 세 가지 모드, 한 창
창 위쪽 단추(Alt+1 · 2 · 3)로 닫지 않고 바꿉니다. 처음 켤 때 들어갈 모드를 고르고, 설정에서 언제든 바꿉니다.
| 모드 | |
|---|---|
| **SwiftSearch** | 이름만 치면 모든 드라이브에서 바로 찾기 |
| **SwiftMV** | 빠르고 확실한 복사 · 이동 (작업 · 대기열 · 새 작업) |
| **SwiftCommand** | 두 창 파일 관리자 |

## SwiftSearch — 파일 이름으로 바로 찾기
- **치는 동안 바로**: 100만 개에서 한 번 찾는 데 6 ~ 30 ms, 바뀐 파일은 저절로 반영. 색인 파일 31 MB, 알림 영역에서 기다릴 때 메모리 약 80 MB (100만 개 기준, 지어낸 이름으로 잼)
- **찾기 말은 Everything 과 같음**: 빈칸 = 그리고 · `|` `!` `< >` `"…"` · `*` `?` · 정규식 · `ext:` `size:` `dm:` `folder:` `parent:` `dupe:` `empty:` `content:`(글 · 문서 · hwp · pdf 안) · `width:` `length:` `artist:` … (F1 도움말)
- **한글**: 초성(`ㅅㅈ` → 사진) · 풀어쓴 한글도 같게 · 한/영을 잘못 놓고 친 말(`dkssud` → 안녕)
- **어디서든 단축키** (고르기 전에는 꺼져 있음): 큰 **창** 또는 화면 위쪽의 **막대** — 막대는 프로그램도 열고 셈도 합니다. 전체 화면 게임 중에는 쉼
- **두 가지 모양**: A 기본 · B **글자 맞춤** — 맞은 글자가 모든 줄에서 친 글 바로 아래 한 줄로 서고, 칠 때마다 줄들이 미끄러져 자리를 찾습니다. 막대에서 Tab 은 자세히 보기 (설정 › 찾기 단축키, 또는 막대의 ⋯)
- 결과에서 바로: 열기 · 폴더 · 이름 바꾸기 · 지우기 · 끌어 놓기 · Windows 메뉴 · 미리보기 · SwiftMV 로 복사 · SwiftCommand 에서 보기 · 목록 저장(csv · txt · efu · json)
- **색인하는 두 방법**: 권한 없이 폴더를 훑기(25만 개에 약 4초, 그 뒤로는 바뀐 것만) — 또는 **색인 서비스**(관리자 확인 한 번, 내가 못 여는 폴더까지 몇 초). 서비스는 읽기만 하고 이 PC 의 관리자에게만 답하며, 앱을 지우면 함께 지워집니다
- Everything 의 제외 폴더 · 거르개 · 즐겨찾기 · 단축키를 읽어 올 수 있습니다 (Everything 은 그대로)

![찾기 막대](docs/img/bar-dark.png)

![찾기 막대, 모양 B 글자 맞춤](docs/img/lineup-dark.gif)

![파일 화면](docs/img/files-dark.png)

## SwiftCommand — 두 창, 또는 탐색기처럼 한 창
![한 창 + 폴더 나무](docs/img/one-light.png)

- **배치 두 가지**: 두 창 · 한 창 + 폴더 나무 (보기 메뉴나 설정에서 바꿈). 한 창에서는 F5 새로 고침 · F6 주소처럼 탐색기와 같은 키
- **되돌리기(Ctrl+Z) · 다시 하기(Ctrl+Y)**: 복사 · 이동 · 이름 바꾸기 · 새로 만들기 · 지우기. 세 모드가 함께 쓰고, 목록에서 가운데 것만 골라 되돌릴 수도 있습니다
- **휴지통을 폴더처럼**: 원래 자리로 되살리기 · 다른 곳으로 꺼내기 · 하나만 지우기
- **묶기**(종류 · 날짜 · 크기 · 첫 글자)와 폴더마다 기억하는 보기 · 정렬
- **정보 열**: 그림 크기 · 찍은 날짜 · 길이 · 가수 · 제목 · 태그 · 쪽 수 …
- **최근 파일 · 빠른 실행 · 라이브러리**, 고르는 칸 · 넓은 줄(터치)
- **OneDrive**: 온라인에만 있는 파일은 표시만 하고, 시키지 않으면 내려받지 않습니다
- **정보 고치기**: 제목 · 태그 · 별점을 여러 파일에 한 번에 (되돌리기 됨)
- **Windows 미리보기**: PDF · 오피스 … 를 따로 된 프로세스에서
- 다른 프로그램이 여는 폴더 · Win+E 를 이 앱으로 (꺼진 것이 기본, 끄면 앞의 설정으로)
- 새로 만들기(설치된 프로그램의 서식) · 연결 프로그램 목록 · 보내기 · 오른쪽 단추로 끌기 · ISO / VHD 붙이기 · 꺼내기 · 포맷
- **화면**: 왼쪽 '장소' · 두 창 · 그 사이 '다리' · 아래 '선반'. 메뉴 줄 대신 **명령 찾기(Ctrl+Shift+P)** 로 모든 기능을 이름으로 실행합니다
- **자주 쓰는 키**: Tab 반대쪽 창 · Space 표시 · F2 이름 · F3 보기 · F4 고치기 · F5 복사 · F6 이동 · F7 새 폴더 · Del 휴지통 · Alt+F5 압축 · Alt+F7 찾기 · Ctrl+M 이름 여러 개 · Ctrl+T 새 탭 (모두 바꿀 수 있음)
- **폴더처럼 여는 것**: 압축 파일 · SFTP / FTP / FTPS / WebDAV · 휴대폰(MTP · ADB) · 레지스트리 · 모음
- **도구**: 찾기 · 같은 파일 · 두 폴더 맞추기 · 두 파일 비교 · 체크섬 · 나누기 / 합치기 · 권한 · 링크 · 글 / 그림 / 소리 도구 · 내 명령(프로그램 · PowerShell)

## 탐색기 복사 · 이동의 단점과 SwiftHaul
| 탐색기 | SwiftHaul |
|---|---|
| '시간 계산 중' 을 한참 기다림 | 훑기와 복사를 동시에 — 바로 시작, 남은 시간은 훑기가 끝나면 정확해짐 |
| 작은 파일 수만 개는 하나씩 → 매우 느림 | SSD 끼리는 16개 동시에 (작은 파일 3만 개를 탐색기보다 17배 빠르게) |
| HDD · 같은 디스크에서 읽기 · 쓰기가 섞여 헤드가 왔다 갔다 | HDD 는 하나씩 큰 덩어리로, 같은 HDD 안에서는 64 MB 씩 번갈아 |
| 끝나도 제대로 복사됐는지 알 수 없음 | 검증: 쓰는 동안 원본 해시(xxHash64 · CRC32), 다 쓴 뒤 디스크에서 다시 읽어 비교 |
| 오류가 나면 거기서 멈추고 처음부터 | 잠긴 파일은 다시 시도한 뒤 실패 목록에, 나머지는 계속, 실패한 것만 다시 |
| 여러 복사를 동시에 하면 서로 느려짐 | 대기열: 같은 디스크 작업은 차례로, 다른 디스크끼리는 동시에 |
| 같은 이름: 하나씩 묻거나 전부 | 묻기 · 덮어쓰기 · 건너뛰기 · 새것만 · 이름 바꾸기 · 바뀐 것만 + 모두에 적용 |
| 260자 넘는 경로 · ADS · 만든 시간을 잃기도 | 긴 경로 · 만든/수정한/접근한 시간 · 속성 · ADS · (선택) 권한(ACL) 보존 |
| 일시정지는 되지만 끄면 처음부터, 반쯤 쓴 파일이 남음 | 일시정지 · 계속 · 취소, 큰 파일은 임시 이름으로 써서 반쯤 쓴 파일이 남지 않음 |

## 기능
- **엔진**: 작은 파일은 여러 작업자가 동시에 Windows CopyFile 로 (Defender 가 '복사본' 으로 알아봐 다시 검사하지 않아 직접 읽고 쓰는 것보다 2~3배 빠름), 큰 파일(8 MB 이상)은 무버퍼(FILE_FLAG_NO_BUFFERING) 읽기 스레드 ↔ 쓰기 스레드 파이프라인 (미리 공간 잡기, 임시 이름 → 바꾸기), 같은 볼륨 이동은 이름만 바꾸기
- **디스크 자동 감지**: SSD · HDD(탐색 지연) · 네트워크 · 이동식, 물리 디스크 번호까지 — `swifthaul disk` 로 확인
- **USB · SD 카드 · 휴대폰**: 꽂힌 USB · SD 카드 바로 가기 · 다 끝나면 안전하게 꺼내기 · FAT32 4 GB 안내, 휴대폰 · 카메라(MTP) 로 보내기 · 가져오기 (`mtp:기기\저장소\폴더`, Windows 셸 복사 엔진). USB 디버깅을 켠 안드로이드는 **ADB 8줄 동시 전송** — SD 카드에 작은 파일 5,000개 `adb push` 약 33분 → 2분
- **대기열 · 진행**: 속도 그래프 · 남은 시간 · 일시정지 · 계속 · 취소 · 보류 · 끝나면 알림 · 소리 · 절전 · PC 끄기
- **먼저 보기**: 옮기기 전에 파일 수 · 공간 · 겹치는 이름을 보고, 겹치는 것마다 할 일을 정합니다. 본 뒤에 바뀐 것은 덮어쓰지 않습니다
- **자주 쓰는 짝**: 원본과 대상을 저장해 두고 눌러서 시작
- **미러**: 대상을 원본과 똑같이 (바뀐 것만 + 원본에 없는 것은 휴지통으로. 휴지통이 없는 네트워크 · USB 에서는 그대로 두고 알려 주며, `--purge` 를 붙이면 바로 지움)
- **탐색기**: 오른쪽 클릭 › SwiftHaul › 복사할 곳 · 이동할 곳 · 이 폴더에 붙여넣기 · 폴더 빈 곳 'SwiftHaul 로 붙여넣기' · 보내기 · 오른쪽 끌기 메뉴 · Windows 11 첫 메뉴 · **끌어서 놓기 대체** (선택, 기본 꺼짐)
- 실험실 (기본 꺼짐): 🧪 뒤에서 조용히 복사 · 🧪 속도 제한 · 🧪 다 끝나면 창 닫기
- 처음 설정 마법사 · 심플 다크 / 심플 라이트 (시스템 따름) · 한국어 / English · 자체 업데이트 · 버그 리포트

## 속도
같은 PC 에서 잰 값 (i5-12400F · 32 GB · Samsung 980 PRO 2TB → ADATA SX8200 Pro / 같은 980 PRO / WD 1TB 7200rpm HDD, Windows 11 · Defender 켬). 괄호는 탐색기 대비. `bench/bench.ps1` 로 다시 잴 수 있습니다.
Measured on one PC (i5-12400F, 32 GB, Samsung 980 PRO 2TB → ADATA SX8200 Pro / the same 980 PRO / WD 1TB 7200 rpm HDD, Windows 11 with Defender on). Brackets: speed-up over Explorer. Re-run with `bench/bench.ps1`.
**큰 파일 1개 (8 GB) · one big file (8 GB)** — 디스크에 다 기록될 때까지 (FlushFileBuffers 포함) · until written to disk

| | 다른 NVMe SSD · other NVMe SSD | 같은 NVMe SSD · same NVMe SSD | HDD (7200rpm) · HDD (7200 rpm) |
|---|---|---|---|
| 탐색기 (셸 복사) | 8.4초 | 4.3초 | 80.4초 |
| robocopy (기본) | 8.1초 (1.0×) | 4.0초 (1.1×) | 73.3초 (1.1×) |
| FastCopy 5.11.3 | 8.3초 (1.0×) | 3.4초 (1.3×) | 75.5초 (1.1×) |
| SwiftHaul 1.0.0 | **6.7초** (1.3×) | **3.3초** (1.3×) | **70.1초** (1.1×) |

**작은 파일 30,000개 (944 MB) · 30,000 small files (944 MB)** — 도구가 끝날 때까지 · until the tool finishes

| | 다른 NVMe SSD · other NVMe SSD | 같은 NVMe SSD · same NVMe SSD | HDD (7200rpm) · HDD (7200 rpm) |
|---|---|---|---|
| 탐색기 (셸 복사) | 89.8초 | 102.7초 | 96.2초 |
| robocopy (기본) | 15.0초 (6.0×) | 25.4초 (4.0×) | 29.5초 (3.3×) |
| FastCopy 5.11.3 | 33.6초 (2.7×) | 51.5초 (2.0×) | 43.3초 (2.2×) |
| SwiftHaul 1.0.0 | **5.4초** (16.7×) | **8.2초** (12.6×) | **22.8초** (4.2×) |
- 큰 파일 원본은 도구마다 캐시에 없는 새 사본(무버퍼로 씀)을 써서 버퍼를 쓰는 도구가 캐시 덕을 보지 않게 했습니다. 큰 파일은 '디스크에 다 기록될 때까지' 로 잽니다 (탐색기 · robocopy 는 8 GB 가 메모리 캐시에 들어가 창이 먼저 닫힘).
- For big files each tool gets a fresh uncached copy (written unbuffered) so buffered tools don't profit from the cache; big-file times run until the data is on disk (Explorer and robocopy finish early because 8 GB fits in the RAM cache).

## 리눅스 (베타)
x64 · arm64, X11 (Wayland 는 XWayland). 실행 권한만 주면 되는 **AppImage** 와 deb · rpm · pacman(pkg.tar.zst) · tar.gz 가 있습니다.

- **SwiftSearch**: 같은 찾기 말 · 모양 A/B · 찾기 막대. 관리자 권한 없이 폴더를 훑고 그 뒤로는 커널이 알려 주는 바뀐 곳만 다시 봅니다. 한꺼번에 지켜볼 수 있는 폴더 수를 넘으면 나머지는 찾기를 열 때 확인합니다
- **단축키**: X11 에서는 바로. Wayland 에서는 데스크톱 포털이 있을 때(KDE · 새 GNOME · Hyprland 등). 없으면 데스크톱의 단축키 설정에 `swifthaul --bar` 를 넣어 주세요
- **SwiftMV**: 권한 · 심볼릭/하드 링크 · 확장 속성 · 빈자리(sparse)를 지키고, 될 때는 복제(reflink). 이동은 디스크까지 적은 뒤에 원본을 지웁니다. 주인 · 그룹까지 옮기려면 `--owner`
- **SwiftCommand**: 두 창 · 끌어 놓기 · 되돌리기 · 휴지통(파일 관리자와 같음) · 여러 이름 바꾸기 · 권한 · 링크 · 디스크 연결과 꺼내기(udisks2)
- 아직 없는 것: 휴대폰(ADB) · 서버 · 압축 파일을 폴더처럼 열기 · 두 폴더 비교 · 탭 · 폴더 나무 · hwp(5.0) 안 찾기 · 소리와 영상의 정보로 찾기

## CLI
```
swifthaul copy D:\사진 E:\백업 --verify
swifthaul move D:\다운로드\*.iso E:\이미지 --skip
swifthaul copy D:\프로젝트 \\NAS\백업 --mirror
swifthaul copy D:\영상 E:\ --limit 80 --quiet
swifthaul copy src dst --json
swifthaul find "회의 ext:hwp;pdf dm:thismonth" -s time -desc -n 20
swifthaul find "size:>1gb" -export D:\큰것.csv
swifthaul start search | mv | command | bar
swifthaul disk D:\ E:\
swifthaul devices
swifthaul copy D:\게임 adb:/storage/6FA6-92B2/ROMs --streams 8
swifthaul copy D:\음악 "mtp:Galaxy S24\내부 저장공간\Music" 
swifthaul copy D:\영상 E:\ --eject
swifthaul open D:\사진 E:\백업
swifthaul shell on | off | status
swifthaul shell dragdrop on | off
```
종료 코드: 0 성공 · 2 잘못된 인자 · 3 일부 실패 · 130 취소. 설치하면 PATH 에 등록됩니다.

## 앱 성격
| 항목 | |
|---|---|
| 관리자 권한 | X (색인 서비스를 켤 때 · Windows 11 첫 메뉴를 켤 때 한 번씩만) |
| 자동 실행 | 선택 (기본 꺼짐, 단축키로 찾기를 쓸 때) |
| NowDock 실행 · 관리 · 업데이트 | O |
| 앱 자체 자동 업데이트 | O |
| 추가 테마 | X (심플 다크 / 라이트) |
| CLI | O |

## 빌드
- 앱: `dotnet build -c Release` (.NET Framework 4.8, 런타임 설치 필요 없음). 색인 서비스(`service\`)도 함께 만들어 앱 안에 넣습니다
- 시험: `tests\` (NTFS 이미지는 `tests\ntfs\make.sh` 로 WSL 에서 만들고 `SWIFT_NTFS` 로 폴더를 알려 줌)
- 끌기 메뉴 DLL: `shellext\build.cmd` (MSVC x64) → `shellext\MapNowShell.dll`
- Windows 11 메뉴 패키지: `shell11\pack.ps1` (서명 키 `signing\` 은 저장소에 없음)
- 설치 파일 · 포터블: `bash NowKit/package.sh SwiftHaul`

## English
SwiftHaul has three modes in one window (buttons at the top, Alt+1 · 2 · 3): **SwiftSearch** finds files by name on every drive while you type, **SwiftMV** copies and moves, **SwiftCommand** is the two-pane file manager. SwiftCommand can also look like Explorer (one pane with a folder tree), has undo and redo for everything it does, opens the Recycle Bin like a folder, groups files and shows picture, music and document details. SwiftSearch understands Everything's search language, follows changes live, opens with a hotkey as a window or as a bar near the top of the screen (which also starts programs and does sums), can line up the matching letters of every result right below what you type (look B), and indexes either without any rights or, with one administrator prompt, through a small read-only service that also covers folders you can't open yourself.

SwiftHaul is also a two-pane file manager: Places on the left, two panes with a copy/move bridge between them, and a shelf with preview, log, jobs and a command line. Press Ctrl+Shift+P to find any command. Archives, SFTP/FTP/WebDAV servers, phones and the registry open like folders, with bulk rename, search, duplicates, folder sync, compare, checksums, a viewer and an editor built in.

SwiftHaul replaces Explorer's slow copy and move. It starts copying while still scanning, detects SSDs, HDDs, network and removable drives (and the physical disk) to choose parallelism and buffers, copies many small files at once through Windows CopyFile, streams big files through an unbuffered reader/writer pipeline, alternates reads and writes in 64 MB blocks on the same HDD, and renames instead of copying for same-volume moves. It verifies with xxHash64 or CRC32 by reading the copy back from disk, retries locked files and lists failures, queues jobs per disk, keeps long paths, timestamps, attributes, alternate data streams and optionally ACLs, copies to and from USB drives, SD cards (with safe eject) and phones/cameras over MTP, and plugs into Explorer: right-click menus, Paste with SwiftHaul, Send to, the right-drag menu, the Windows 11 main menu and an optional drag-and-drop replacement. MIT License.

**Linux (beta)**: x64 and arm64 as AppImage, deb, rpm, pacman package and tar.gz. SwiftSearch uses the same query language and both looks, without admin rights: folders are read once and then followed through inotify, and whatever exceeds the system's watch limit is checked when you open the search. The shortcut works on X11 and, through the desktop portal, on Wayland (KDE, recent GNOME, Hyprland); elsewhere bind `swifthaul --bar` in your desktop settings. Copies keep permissions, symbolic and hard links, extended attributes and sparse files, use reflinks where possible, and moves delete originals only after everything has reached the disk. Not there yet: phones, servers, opening archives like folders, comparing folders, tabs, the folder tree, and searching media details.
