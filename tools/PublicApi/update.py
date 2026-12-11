#!/usr/bin/env python3
"""Regenerates the public API baseline (PublicAPI/**/PublicAPI.*.txt) of System.Drawing.Managed.

For every target framework, the library is built with an empty baseline and the RS0016 warnings of
Microsoft.CodeAnalysis.PublicApiAnalyzers give the public API of that target. The API every target shares goes to
PublicAPI/PublicAPI.{Shipped,Unshipped}.txt, what only some targets have to PublicAPI/<target>/.

  update.py            adds the API that is in the code and not yet in the baseline to the Unshipped files, and lists
                       what the baseline has and the code does not (remove those lines by hand: RS0017).
  update.py --baseline rewrites the Shipped files from the code and empties the Unshipped files (the state of a release).

Options: --tfm net10.0 (repeatable) limits the targets; the default is every target of TARGETS. A run that does not
cover every target is report-only: it prints what it would add and the RS0017 candidates, writes nothing, and refuses
--baseline, because what the targets share cannot be told from a subset. A target needs its reference assemblies and an
SDK that knows it (net11.0 needs the .NET 11 SDK). Builds run one after the other.
"""
import argparse
import pathlib
import re
import subprocess
import sys
import tempfile

ROOT = pathlib.Path(__file__).resolve().parents[2]
BASELINE = ROOT / "PublicAPI"
HEADER = "#nullable enable\n"
TARGETS = [
    "net48",
    "net8.0", "net9.0", "net10.0", "net11.0",
    "net8.0-windows", "net9.0-windows", "net10.0-windows", "net11.0-windows",
]
WARNING = re.compile(r"warning RS0016: Symbol '(.*)' is not part of the declared public API")


def read_entries(path):
    if not path.exists():
        return set()
    lines = path.read_text(encoding="utf-8-sig").splitlines()
    return {line for line in lines if line.strip() and not line.startswith("#")}


def write_entries(path, entries):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(HEADER + "".join(entry + "\n" for entry in sorted(entries)), encoding="utf-8", newline="\n")


def current_api(tfm):
    """The public API of the code for one target: build against an empty baseline and collect RS0016."""
    with tempfile.TemporaryDirectory() as empty:
        empty_dir = pathlib.Path(empty)
        for folder in (empty_dir, empty_dir / tfm):
            folder.mkdir(parents=True, exist_ok=True)
            for kind in ("Shipped", "Unshipped"):
                (folder / f"PublicAPI.{kind}.txt").write_text(HEADER, encoding="utf-8")
        command = [
            "dotnet", "build", str(ROOT / "System.Drawing.Managed.csproj"), "-c", "Release", "--no-incremental",
            "-nologo", "-v:q", f"-p:TargetFrameworks={tfm}", f"-p:SdmPublicApiDir={empty_dir}",
            # The library makes RS0016 an error; the empty baseline must report it as the warning collected below.
            "-p:WarningsAsErrors=",
        ]
        print(f"== {tfm}: dotnet build", flush=True)
        result = subprocess.run(command, cwd=ROOT, capture_output=True, text=True)
    output = result.stdout + result.stderr
    if result.returncode != 0:
        print(output[-4000:], file=sys.stderr)
        sys.exit(f"The build of {tfm} failed.")
    api = {m.group(1) for m in WARNING.finditer(output)}
    if not api:
        sys.exit(f"{tfm}: the build reported no RS0016 (is Microsoft.CodeAnalysis.PublicApiAnalyzers restored?).")
    print(f"   {len(api)} public API entries", flush=True)
    return api


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--baseline", action="store_true", help="rewrite the Shipped files, empty the Unshipped files")
    parser.add_argument("--tfm", action="append", help="a target framework to process (default: all of TARGETS)")
    args = parser.parse_args()
    unknown = sorted(set(args.tfm or []) - set(TARGETS))
    if unknown:
        parser.error(f"unknown target(s) {', '.join(unknown)}; the targets are: {', '.join(TARGETS)}")
    targets = list(dict.fromkeys(args.tfm)) if args.tfm else TARGETS
    report_only = set(targets) != set(TARGETS)
    if report_only and args.baseline:
        sys.exit("--baseline needs every target (what the targets share cannot be told from a subset); "
                 "run it without --tfm.")
    if report_only:
        print("Not every target is selected: report-only run, nothing is written.")

    api = {tfm: current_api(tfm) for tfm in targets}
    common = set.intersection(*api.values())

    if args.baseline:
        write_entries(BASELINE / "PublicAPI.Shipped.txt", common)
        write_entries(BASELINE / "PublicAPI.Unshipped.txt", set())
        for tfm in targets:
            write_entries(BASELINE / tfm / "PublicAPI.Shipped.txt", api[tfm] - common)
            write_entries(BASELINE / tfm / "PublicAPI.Unshipped.txt", set())
        print("Baseline written.")
        return

    # What is declared (Shipped and Unshipped, the shared files and the target's own).
    shared = read_entries(BASELINE / "PublicAPI.Shipped.txt") | read_entries(BASELINE / "PublicAPI.Unshipped.txt")
    declared = {
        tfm: shared
        | read_entries(BASELINE / tfm / "PublicAPI.Shipped.txt")
        | read_entries(BASELINE / tfm / "PublicAPI.Unshipped.txt")
        for tfm in targets
    }
    new = {tfm: api[tfm] - declared[tfm] for tfm in targets}
    new_common = set.intersection(*new.values())

    if report_only:
        # The selected targets say nothing about the others: an entry new on all of them may still be missing on a
        # target that was not built, so it cannot be filed as shared. List it for the author to place.
        print(f"Would add, on every selected target: {len(new_common)}")
        for entry in sorted(new_common):
            print("   " + entry)
        for tfm in targets:
            specific = new[tfm] - new_common
            print(f"Would add, only on {tfm}: {len(specific)}")
            for entry in sorted(specific):
                print("   " + entry)
        print("Entries only some targets have go to PublicAPI/<target>/PublicAPI.Unshipped.txt; one that is in "
              "PublicAPI/PublicAPI.Unshipped.txt and missing on a target not built here fails that target with RS0017. "
              "Run without --tfm to write the files.")
    else:
        if new_common:
            path = BASELINE / "PublicAPI.Unshipped.txt"
            write_entries(path, read_entries(path) | new_common)
        for tfm in targets:
            specific = new[tfm] - new_common
            if specific:
                path = BASELINE / tfm / "PublicAPI.Unshipped.txt"
                write_entries(path, read_entries(path) | specific)
        print(f"Added to the Unshipped files: {len(new_common)} shared, "
              + ", ".join(f"{len(new[t]) - len(new_common)} {t}" for t in targets))
    for tfm in targets:
        gone = declared[tfm] - api[tfm]
        if gone:
            print(f"{tfm}: declared but no longer in the code (RS0017), remove by hand:")
            for entry in sorted(gone):
                print("   " + entry)


if __name__ == "__main__":
    main()
