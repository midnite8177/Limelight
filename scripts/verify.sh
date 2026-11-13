#!/bin/zsh
# Builds Limelight and runs all tests. The exit code is not zero if the build or a test fails.
# Run this before each commit: a pipe of the test output into grep hides a failed test.
#
# Usage: scripts/verify.sh [number of test runs]
cd "$(dirname "$0")/.." || exit 1
runs=${1:-1}
log=$(mktemp)
if ! dotnet build > $log 2>&1; then
  grep -E " error " $log | sort -u | head -20
  echo "The build failed."
  exit 1
fi
for run in $(seq 1 $runs); do
  if ! dotnet test --no-build > $log 2>&1; then
    grep -E "\[FAIL\]|Error Message" -A6 $log | head -40
    echo "A test failed in run $run of $runs."
    exit 1
  fi
done
grep -E "^Passed!" $log
rm -f $log
