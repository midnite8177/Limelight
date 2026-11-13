#!/bin/zsh
# Compares frames of each example between a commit and the files in the folder. A change that must not
# change the picture, such as a change of the code structure, must give the same pixels in each frame.
#
# Usage: scripts/compare-frames.sh [commit]   (the default is HEAD)
cd "$(dirname "$0")/.." || exit 1
commit=${1:-HEAD}
base=/tmp/limelight-compare-$$
out=$(mktemp -d)
rm -rf $base
git worktree add -q $base $commit || exit 1
trap "git worktree remove --force $base; rm -rf $out" EXIT
# The build of the commit runs in its own folder. A build from a different folder does not copy the packages.
(cd $base && dotnet build -c Release src/Limelight.Cli > /dev/null 2>&1) || { echo "The build of $commit failed."; exit 1; }
dotnet build -c Release src/Limelight.Cli > /dev/null 2>&1 || { echo "The build failed."; exit 1; }
same=0; different=0
for script in examples/*.js; do
  name=$(basename $script .js)
  # A script that the commit does not have is new, thus it has no frames to compare.
  [ -f $base/$script ] || continue
  if ! dotnet $base/src/Limelight.Cli/bin/Release/net10.0/Limelight.Cli.dll frame $script --at 0.5,2.5,5,9 --captions -o $out/base-$name.png > $out/log.txt 2>&1; then
    echo "The frame command of $commit failed for $name:"; head -5 $out/log.txt; exit 1
  fi
  if ! dotnet src/Limelight.Cli/bin/Release/net10.0/Limelight.Cli.dll frame $script --at 0.5,2.5,5,9 --captions -o $out/now-$name.png > $out/log.txt 2>&1; then
    echo "The frame command failed for $name:"; head -5 $out/log.txt; exit 1
  fi
  for time in 0.50 2.50 5.00 9.00; do
    if cmp -s $out/base-$name-$time.png $out/now-$name-$time.png; then
      same=$((same+1))
    else
      different=$((different+1))
      echo "Different: $name at $time seconds."
    fi
  done
done
echo "Frames with the same pixels: $same. Different: $different."
[ $different -eq 0 ]
