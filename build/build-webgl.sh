#!/usr/bin/env bash
# ============================================================================
# Nightflow - WebGL build (Linux and macOS)
# Generates a Unity project from src/ and builds the browser version.
#
#   build/build-webgl.sh [--development] [--output <folder>] [--unity <editor>]
#
# Run Unity's EditMode tests in the generated project instead with --test.
# ============================================================================
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
project="$root/.webgl-project"
output="$root/dist/webgl"
unity="${UNITY_PATH:-}"
development=()
run_tests=false

while [ $# -gt 0 ]; do
  case "$1" in
    --development) development=(-nightflowDevelopment) ;;
    --test) run_tests=true ;;
    --output) output="$(mkdir -p "$2" && cd "$2" && pwd)"; shift ;;
    --unity) unity="$2"; shift ;;
    *) echo "Unknown option: $1" >&2; exit 2 ;;
  esac
  shift
done

if [ -z "$unity" ]; then
  for candidate in \
      "$HOME"/Unity/Hub/Editor/2022.3.*/Editor/Unity \
      /opt/unity/Editor/Unity \
      /Applications/Unity/Hub/Editor/2022.3.*/Unity.app/Contents/MacOS/Unity; do
    if [ -x "$candidate" ]; then unity="$candidate"; fi
  done
fi
if [ ! -x "$unity" ]; then
  echo "Unity 2022.3 with WebGL Build Support was not found. Pass --unity <path to the editor> or set UNITY_PATH." >&2
  exit 1
fi

# Refresh the sources but keep Library/, so later builds are incremental, and
# Unity's .meta files: they hold the IDs that link generated assets to scripts
mkdir -p "$project/Assets/Nightflow" "$project/Assets/WebGLTemplates" "$project/Packages" "$root/dist" "$output"
find "$project/Assets/Nightflow" "$project/Assets/WebGLTemplates" -type f ! -name '*.meta' -delete
cp -R "$root/src/." "$project/Assets/Nightflow/"
cp -R "$root/build/webgl/WebGLTemplates/." "$project/Assets/WebGLTemplates/"
cp "$root/build/webgl/Packages/manifest.json" "$project/Packages/manifest.json"

log="$root/dist/unity-webgl.log"
echo "Unity:  $unity"
echo "Log:    $log"

# Unity's log is thousands of lines long, so show what went wrong
explain_failure() {
  echo "Unity failed. First errors in $log:" >&2
  grep -E 'error [A-Z]+[0-9]+:|error:|Exception:|\[NightflowWebGLBuild\]|No valid Unity Editor license' "$log" 2>/dev/null \
    | grep -v 'ALSA lib' | sort -u | head -30 >&2 || true
}
trap explain_failure ERR

if $run_tests; then
  results="$root/dist/test-results.xml"
  "$unity" -batchmode -nographics -projectPath "$project" -runTests -testPlatform EditMode \
    -testResults "$results" -logFile "$log"
  echo "Tests passed: $results"
  exit 0
fi

"$unity" -batchmode -nographics -quit \
  -projectPath "$project" -buildTarget WebGL \
  -executeMethod Nightflow.Editor.NightflowWebGLBuild.Build \
  -nightflowOutput "$output" -nightflowVersion "$(tr -d '\r\n' < "$root/VERSION")" \
  ${development[@]+"${development[@]}"} -logFile "$log"

echo "Built:  $output"
echo "Play:   python3 -m http.server 8080 -d \"$output\"   then open http://localhost:8080"
