#!/usr/bin/env bash
# Copyright (c) Ice Tea Group LLC.
# Licensed under the MIT license.
#
# Runs every test project on the committed source and records the result in tests/release-tests.txt. publish.yml publishes
# only a source whose tests passed on Linux: it compares the source with that record and runs no tests itself.
#
#   tools/test-release.sh            run the tests, write the record; commit it and merge it with the pull request
#   tools/test-release.sh --check    is there a passing Linux record for this source? (publish.yml)
#   tools/test-release.sh --no-record   only run the tests, also with uncommitted changes
#
# The record names the source by a hash of its files, not by the commit: it is still valid after a merge that changes
# nothing else, and any other change makes it invalid. On Windows (Git Bash) and macOS the script writes a line of its
# own, which publish.yml does not ask for. Needs the .NET 10 SDK. On Linux the GPU tests need a Vulkan driver;
# mesa-vulkan-drivers is enough.
set -uo pipefail
cd "$(dirname "$0")/.."

RECORD=tests/release-tests.txt
PARALLEL=${PARALLEL:-3}

# The files of the commit with their contents, without the record.
source_hash() {
	git -c core.quotepath=on ls-tree -r HEAD | grep -vF "	$RECORD" | git hash-object --stdin
}

SOURCE=$(source_hash) || exit 2
WRITE=1
case "${1:-}" in
	'') ;;
	--no-record) WRITE= ;;
	--check)
		if line=$(grep -E "^Linux $SOURCE " "$RECORD" 2>/dev/null); then
			echo "Tested: $line"; exit 0
		fi
		echo "No passing tests on Linux for this source ($SOURCE). Run tools/test-release.sh and merge $RECORD." >&2; exit 1 ;;
	*) echo "usage: tools/test-release.sh [--check | --no-record]" >&2; exit 2 ;;
esac

case "$(uname -s)" in
	Linux) SYSTEM=Linux ;;
	Darwin) SYSTEM=macOS ;;
	*) SYSTEM=Windows ;;
esac

if [ -n "$WRITE" ] && [ -n "$(git status --porcelain | grep -vF " $RECORD")" ]; then
	echo "There are uncommitted changes: commit them first, or use --no-record." >&2; exit 2
fi

# Replaces the line of this system; without a result only removes it.
record() {
	[ -n "$WRITE" ] || return 0
	local others
	others=$(grep -vE "^(#|$SYSTEM )" "$RECORD" 2>/dev/null)
	{
		echo "# The tested source, by system. Written by tools/test-release.sh, read by .github/workflows/publish.yml."
		{ [ -z "$others" ] || echo "$others"; [ -z "${1:-}" ] || echo "$SYSTEM $SOURCE $1"; } | sort
	} > "$RECORD"
}

LOGS=$(mktemp -d)
export LOGS DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1

PROJECTS=()
for project in tests/*.Tests/*.csproj; do PROJECTS+=("$project"); done

# One build after the other: the projects share the library.
FAILED=
for project in "${PROJECTS[@]}"; do
	name=$(basename "$project" .csproj)
	echo "Building $name"
	if ! dotnet build "$project" -c Release -f net10.0 -v:q > "$LOGS/$name.build.log" 2>&1; then
		grep -E 'error' "$LOGS/$name.build.log" | sort -u | head -5
		FAILED="$FAILED $name"
	fi
done
if [ -n "$FAILED" ]; then
	echo "Failed to build:$FAILED (logs: $LOGS)"
	record
	exit 1
fi

# The benchmarks measure time: not a check.
run() {
	name=$(basename "$1" .csproj)
	dotnet test "$1" -c Release -f net10.0 --no-build --filter 'Category!=Benchmark' > "$LOGS/$name.log" 2>&1
	code=$?
	# The summary line of the project; none when the test host crashed.
	summary=$(grep -E '^(Passed|Failed)! ' "$LOGS/$name.log" | tail -1)
	echo "$code|$name|$summary" >> "$LOGS/results"
	echo "$name: ${summary:-no result, exit code $code}"
}
export -f run
printf '%s\0' "${PROJECTS[@]}" | xargs -0 -P "$PARALLEL" -I{} bash -c 'run "$1"' run {}

count() { sed -nE "s/.*$1: *([0-9]+).*/\1/p" "$LOGS/results" | awk '{ n += $1 } END { print n + 0 }'; }
PASSED=$(count Passed) SKIPPED=$(count Skipped)

# A project counts only with exit code 0 and at least one passed test: a run that found no tests is not a pass.
GOOD=$(grep -cE '^0\|.*Passed! .*Passed: *[1-9]' "$LOGS/results")
if [ "$GOOD" -ne "${#PROJECTS[@]}" ]; then
	BAD=$(grep -vE '^0\|.*Passed! .*Passed: *[1-9]' "$LOGS/results" | cut -d'|' -f2 | sort | tr '\n' ' ')
	echo "FAILED: $BAD(logs: $LOGS)"
	record
	exit 1
fi

echo "$PASSED tests passed, $SKIPPED skipped, on $SYSTEM. Logs: $LOGS"
record "$PASSED passed, $SKIPPED skipped, $(date -u +%Y-%m-%d)"
[ -z "$WRITE" ] || echo "Recorded in $RECORD. Commit it."
