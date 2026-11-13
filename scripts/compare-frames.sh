#!/bin/zsh
# Compares frames of each example between a commit and the files in the folder. A change that must not
# change the picture, such as a change of the code structure, must give the same pixels in each frame.
#
# Usage: scripts/compare-frames.sh [commit]   (the default is HEAD)
cd "$(dirname "$0")/.." || exit 1
commit=${1:-HEAD}
base=$(mktemp -d)
out=$(mktemp -d)
git worktree add -q $base $commit || exit 1
trap "git worktree remove --force $base; rm -rf $out" EXIT
dotnet build -c Release $base/src/Limelight.Cli > /dev/null 2>&1 || { echo "The build of $commit failed."; exit 1; }
dotnet build -c Release src/Limelight.Cli > /dev/null 2>&1 || { echo "The build failed."; exit 1; }
same=0; different=0
for script in examples/*.js; do
  name=$(basename $script .js)
  dotnet $base/src/Limelight.Cli/bin/Release/net10.0/Limelight.Cli.dll frame $script --at 0.5,2.5,5,9 --captions -o $out/base-$name.png > /dev/null 2>&1
  dotnet src/Limelight.Cli/bin/Release/net10.0/Limelight.Cli.dll frame $script --at 0.5,2.5,5,9 --captions -o $out/now-$name.png > /dev/null 2>&1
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
