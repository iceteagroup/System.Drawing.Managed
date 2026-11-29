#!/usr/bin/env bash
# Runs the WebAssembly comparison: the scenarios on native .NET (one thread, fully optimized JIT), then in headless
# Chromium as WebAssembly with the interpreter and compiled ahead of time (AOT). Writes the timings and a full-page
# screenshot of each browser run into samples/wasm/out/.
#
# Needs: the .NET 11 SDK with the wasm-tools workload (dotnet workload install wasm-tools), Node with Playwright and
# its Chromium, Python 3 (a static file server).
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
out="$here/out"
rm -rf "$out" && mkdir -p "$out"

echo "== native"
dotnet build "$here/native/native.csproj" -c Release -o "$out/native" --nologo -v q
# Three runs, the fastest median of each case (the native times are short and noisy on shared machines).
for i in 1 2 3; do DOTNET_TieredCompilation=0 dotnet "$out/native/native.dll" > "$out/native-$i.txt"; done
paste "$out/native-1.txt" "$out/native-2.txt" "$out/native-3.txt" \
  | awk -F'\t' 'BEGIN { OFS = "\t" } { m = $2; if ($6 + 0 < m + 0) m = $6; if ($10 + 0 < m + 0) m = $10; print $1, m, $3, $4 }' > "$out/native.txt"

echo "== WebAssembly publish (interpreter, AOT)"
dotnet publish "$here/web/web.csproj" -c Release -o "$out/interpreter" --nologo -v q
dotnet publish "$here/web/web.csproj" -c Release -p:RunAOTCompilation=true -o "$out/aot" --nologo -v q

results() { sed -n '/SDM-WASM-RESULT/,/SDM-WASM-END/p' "$1" | grep -P '\t' || true; }

browse() { # build port mode log screenshot
  cp "$out/native.txt" "$out/$1/wwwroot/native.txt"
  python3 -m http.server "$2" --directory "$out/$1/wwwroot" > /dev/null 2>&1 &
  local server=$!
  sleep 1
  node "$here/runbrowser.js" "http://localhost:$2/index.html?mode=$3" "$4" "$5"
  kill "$server"
}

echo "== browser runs"
browse interpreter 8091 interpreter "$out/interpreter.log" "$out/screen-interpreter.png"
results "$out/interpreter.log" > "$out/interpreter.txt"
cp "$out/interpreter.txt" "$out/aot/wwwroot/other.txt"
browse aot 8092 AOT "$out/aot.log" "$out/screen-aot.png"
results "$out/aot.log" > "$out/aot.txt"
# The interpreter page again, now with the AOT times next to its own.
cp "$out/aot.txt" "$out/interpreter/wwwroot/other.txt"
browse interpreter 8091 interpreter "$out/interpreter.log" "$out/screen-interpreter.png"

echo "== results (median ms: native, interpreter, AOT)"
paste "$out/native.txt" "$out/interpreter.txt" "$out/aot.txt" | awk -F'\t' '{printf "%-38s %9s %9s %9s\n", $1, $2, $6, $10}'
