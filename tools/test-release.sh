#!/usr/bin/env bash
# Copyright (c) Ice Tea Group LLC.
# Licensed under the MIT license.
#
# Runs every test project on the checked out commit and marks that commit on GitHub as tested or failed (a commit status).
# publish.yml publishes only a commit with the passing mark "tests (Linux)".
#
#   git checkout main && git pull && tools/test-release.sh
#
# On Windows (Git Bash) and macOS it sets a mark of its own, "tests (Windows)" or "tests (macOS)", which publish.yml does
# not ask for. Needs the .NET 10 SDK and the GitHub CLI (gh), signed in with write access. On Linux the GPU tests need a
# Vulkan driver; mesa-vulkan-drivers is enough.
#
#   --no-mark   only run the tests: for a commit that is not pushed, or with uncommitted changes
set -uo pipefail
cd "$(dirname "$0")/.."

REPO=iceteagroup/System.Drawing.Managed
PARALLEL=${PARALLEL:-3}

MARK=1
case "${1:-}" in
	'') ;;
	--no-mark) MARK= ;;
	*) echo "usage: tools/test-release.sh [--no-mark]" >&2; exit 2 ;;
esac

case "$(uname -s)" in
	Linux) SYSTEM=Linux ;;
	Darwin) SYSTEM=macOS ;;
	*) SYSTEM=Windows ;;
esac

COMMIT=$(git rev-parse HEAD) || exit 2
if [ -n "$MARK" ]; then
	if [ -n "$(git status --porcelain)" ]; then
		echo "There are uncommitted changes: the tests would not be those of $COMMIT." >&2; exit 2
	fi
	if ! gh api "repos/$REPO/commits/$COMMIT" --silent; then
		echo "GitHub has no commit $COMMIT, or gh is not signed in. Push the commit first." >&2; exit 2
	fi
fi

mark() { # state, description
	[ -n "$MARK" ] || return 0
	gh api "repos/$REPO/statuses/$COMMIT" --silent -f state="$1" -f context="tests ($SYSTEM)" -f description="$2"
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
	mark failure "Did not build:$(echo "$FAILED" | cut -c1-110)"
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
	mark failure "Failed: $(echo "$BAD" | cut -c1-120)"
	exit 1
fi

echo "$PASSED tests passed, $SKIPPED skipped, on $SYSTEM. Logs: $LOGS"
[ -n "$MARK" ] || exit 0
if ! mark success "$PASSED passed, $SKIPPED skipped"; then
	echo "The tests passed, but GitHub did not take the mark." >&2; exit 1
fi
echo "$COMMIT is marked as tested."
