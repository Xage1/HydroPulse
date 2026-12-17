"""Import CI-generated .NET 10 inputs from a trusted HydroPulse artifact.
Run from repository root on the isolated migration branch.
Default is verification only; --apply writes files but does not commit.
"""
import argparse
import hashlib
import json
import re
from pathlib import Path
import subprocess
import zipfile

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("artifact", type=Path)
    parser.add_argument("--apply", action="store_true")
    args = parser.parse_args()
    root = Path.cwd()
    def git(*argv):
        return subprocess.check_output(["git", *argv], text=True).strip()
    if not (root / "HydroPulse.sln").is_file():
        raise SystemExit("Run from HydroPulse repository root")
    projects = sorted(p for folder in ("src", "tests", "tools")
                      for p in Path(folder).rglob("*.csproj"))
    if len(projects) != 6:
        raise SystemExit("Expected six projects")
    locks = {p.with_name("packages.lock.json").as_posix() for p in projects}
    with zipfile.ZipFile(args.artifact) as archive:
        names = archive.namelist()
        if len(names) != len(set(names)):
            raise SystemExit("Duplicate archive entries")
        manifest = {}
        for line in archive.read("net10-locks.sha256").decode().splitlines():
            digest, name = line.split(maxsplit=1)
            name = name.lstrip("*")
            if name in manifest:
                raise SystemExit("Duplicate manifest entry")
            manifest[name] = digest
        if set(manifest) != locks:
            raise SystemExit("Unexpected lock manifest paths")
        inputs = {}
        for name, digest in manifest.items():
            data = archive.read(name)
            if hashlib.sha256(data).hexdigest() != digest:
                raise SystemExit("Checksum mismatch: " + name)
            if set(json.loads(data)["dependencies"]) != {"net10.0"}:
                raise SystemExit("Incorrect lock target: " + name)
            inputs[name] = data
        for project in projects:
            name = project.as_posix()
            data = archive.read(name)
            old = project.read_bytes()
            before = b"<TargetFramework>net9.0</TargetFramework>"
            after = b"<TargetFramework>net10.0</TargetFramework>"
            if old.count(before) != 1 or old.replace(before, after) != data:
                raise SystemExit("Unexpected project change: " + name)
            inputs[name] = data
        sdk = archive.read("global.json")
        document = json.loads(sdk)
        if set(document) != {"sdk"} or set(document["sdk"]) != {"version", "rollForward", "allowPrerelease"}:
            raise SystemExit("Unexpected SDK configuration keys")
        config = document["sdk"]
        if not re.fullmatch(r"10\.0\.[0-9]+", config["version"]) or config.get("rollForward") != "disable" or config.get("allowPrerelease") is not False:
            raise SystemExit("Unexpected SDK configuration")
        inputs["global.json"] = sdk
    print("Verified six lock checksums and six framework-only project changes.")
    if args.apply:
        if git("branch", "--show-current") != "engineering/hydropulse-net10":
            raise SystemExit("Apply only on isolated migration branch")
        if git("status", "--porcelain"):
            raise SystemExit("Working tree must be clean")
        originals = {name: Path(name).read_bytes() if Path(name).exists() else None
                     for name in inputs}
        attempted = []
        try:
            for name, data in inputs.items():
                attempted.append(name)
                Path(name).write_bytes(data)
        except BaseException:
            failures = []
            for name in reversed(attempted):
                try:
                    if originals[name] is None:
                        Path(name).unlink(missing_ok=True)
                    else:
                        Path(name).write_bytes(originals[name])
                except OSError as error:
                    failures.append(f"{name}: {error}")
            if failures:
                raise RuntimeError("Rollback incomplete: " + "; ".join(failures))
            raise
        print("Imported 13 files; review diff and run locked restore before committing.")
if __name__ == "__main__":
    main()
