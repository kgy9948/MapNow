#!/bin/bash
# NTFS 시험 이미지 만들기 (WSL/Linux, root, ntfs-3g 필요).  make.sh <결과 폴더> [파일 수]
#   big.img: 파일 수십만 · 하드 링크 · 긴 이름 · 지운 자리 · 조각난 MFT · 속성 목록 · 압축 · 구멍 난 파일 / small.img: 4K 섹터 · 512B 클러스터 아님 · 큰 기록
set -e; OUT=$1; N=${2:-250000}; X=${NTFS3G:-}; [ -n "$X" ] && export LD_LIBRARY_PATH=$X/lib/x86_64-linux-gnu PATH=$X/bin:$X/sbin:$PATH
T=$(mktemp -d); M=$T/m; mkdir $M
one() { # name mkntfs-opts size script-arg
  truncate -s $3 $T/$1.img; mkntfs -q -F -L TEST $2 $T/$1.img >/dev/null; ntfs-3g -o compression,big_writes,streams_interface=xattr,windows_names=0 $T/$1.img $M 2>/dev/null || ntfs-3g -o compression,big_writes $T/$1.img $M
  python3 "$(dirname "$0")/fill.py" $M $4 > $T/$1.tsv; umount $M; cp --sparse=always $T/$1.img $T/$1.tsv $OUT/; echo "$1: $(wc -l < $OUT/$1.tsv) names"; }
one big "-c 4096" 1400M $N
one small "-s 4096 -c 4096" 200M 3000
one tiny "-c 512" 60M 2000
rm -rf $T
