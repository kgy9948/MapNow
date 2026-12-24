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
