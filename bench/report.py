# bench.ps1 의 results.csv → README 표(마크다운) · 사이트 표(HTML) 를 만듦
#   python bench/report.py   (bench/RESULTS.md · bench/results.html)
import csv, pathlib, html
here = pathlib.Path(__file__).parent
rows = list(csv.DictReader(open(here / 'results.csv', encoding='utf-8-sig')))
TOOLS = [('explorer', '탐색기 (셸 복사)', 'Explorer (shell copy)'), ('robocopy', 'robocopy (기본)', 'robocopy (default)'), ('fastcopy', 'FastCopy 5.11.3', 'FastCopy 5.11.3'), ('mapnow', 'SwiftHaul 1.0.0', 'SwiftHaul 1.0.0')]
DEST = {'G:': ('다른 NVMe SSD', 'other NVMe SSD'), 'F:': ('같은 NVMe SSD', 'same NVMe SSD'), 'E:': ('HDD (7200rpm)', 'HDD (7200 rpm)')}
SETS = [('big', '큰 파일 1개 (8 GB)', 'one big file (8 GB)', 'flushed'), ('small', '작은 파일 30,000개 (944 MB)', '30,000 small files (944 MB)', 'seconds')]
by = {(r['set'], r['dest'], r['tool']): r for r in rows}
dests = [d for d in DEST if any(k[1] == d for k in by)]

def cell(s, d, t, col):
    r = by.get((s, d, t))
    return float(r[col]) if r else None

md, ht = [], []
for s, ko, en, col in SETS:
    md.append(f'\n**{ko} · {en}** — ' + ('디스크에 다 기록될 때까지 (FlushFileBuffers 포함) · until written to disk' if col == 'flushed' else '도구가 끝날 때까지 · until the tool finishes') + '\n')
    md.append('| | ' + ' | '.join(f'{DEST[d][0]} · {DEST[d][1]}' for d in dests) + ' |')
    md.append('|---|' + '---|' * len(dests))
    ht.append(f'<h3>{html.escape(ko)}<span lang="en"> · {html.escape(en)}</span></h3><table class="bench"><tr><th></th>' + ''.join(f'<th><span lang="ko">{DEST[d][0]}</span><span lang="en">{DEST[d][1]}</span></th>' for d in dests) + '</tr>')
    for t, tk, te in TOOLS:
        vals = [cell(s, d, t, col) for d in dests]
        best = [min(v for v in (cell(s, d, x, col) for x, _, _ in TOOLS) if v is not None) for d in dests]
        def fmt(v, b, d):
            if v is None: return '—'
            ex = cell(s, d, 'explorer', col)
            x = f' ({ex / v:.1f}×)' if t != 'explorer' and ex else ''
            return (f'**{v:.1f}초**' if v == b else f'{v:.1f}초') + x
        md.append(f'| {tk} | ' + ' | '.join(fmt(v, b, d) for v, b, d in zip(vals, best, dests)) + ' |')
        ht.append(f'<tr{" class=me" if t == "mapnow" else ""}><td><span lang="ko">{tk}</span><span lang="en">{te}</span></td>' + ''.join(
            ('<td>—</td>' if v is None else f'<td{" class=best" if v == b else ""}>{v:.1f}<small>s</small>' + (f'<i>{cell(s, d, "explorer", col) / v:.1f}×</i>' if t != 'explorer' else '') + '</td>') for v, b, d in zip(vals, best, dests)) + '</tr>')
    ht.append('</table>')
(here / 'RESULTS.md').write_text('\n'.join(md).strip() + '\n', encoding='utf-8')
(here / 'results.html').write_text(''.join(ht), encoding='utf-8')
print('\n'.join(md))
