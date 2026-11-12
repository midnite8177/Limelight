#!/bin/zsh
# Starts a packaged player many times with no window and no sound, and counts the starts that stop early.
# A player that still runs after four seconds is a good start.
#
# Usage: scripts/stress-player.sh <player program> [rounds] [starts in each round]
player=$1; rounds=${2:-25}; width=${3:-8}; fail=0; total=0
log=$(mktemp -d)
for r in $(seq 1 $rounds); do
  pids=()
  for i in $(seq 1 $width); do
    SDL_VIDEODRIVER=dummy SDL_AUDIODRIVER=dummy $player > $log/$r-$i.txt 2>&1 &
    pids+=($!)
  done
  perl -e 'select(undef,undef,undef,4)'
  i=0
  for p in $pids; do
    i=$((i+1)); total=$((total+1))
    if kill -0 $p 2>/dev/null; then
      kill $p
    else
      fail=$((fail+1))
      echo "Round $r, start $i stopped: $(head -c 300 $log/$r-$i.txt | tr '\n' ' ')"
    fi
  done
  wait 2>/dev/null
done
rm -rf $log
echo "Starts: $total. Failures: $fail."
[ $fail -eq 0 ]
