"""Regression tests for the migration importer's refusal to modify unsafe inputs."""
import importlib.util
import os
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import zipfile

spec = importlib.util.spec_from_file_location(
    "migration", Path(__file__).with_name("import-net10-artifact.py"))
migration = importlib.util.module_from_spec(spec)
spec.loader.exec_module(migration)


class ImportSafetyTests(unittest.TestCase):
    def test_duplicate_archive_entries_are_rejected_before_writes(self):
        with tempfile.TemporaryDirectory() as directory:
            previous = Path.cwd()
            try:
                os.chdir(directory)
                Path("HydroPulse.sln").touch()
                projects = []
                for i in range(6):
                    project = Path("src") / str(i) / "test.csproj"
                    project.parent.mkdir(parents=True)
                    project.write_text("<TargetFramework>net9.0</TargetFramework>")
                    projects.append(project)
                original = [p.read_bytes() for p in projects]
                with zipfile.ZipFile("artifact.zip", "w") as archive:
                    archive.writestr("duplicate", "first")
                    with self.assertWarns(UserWarning):
                        archive.writestr("duplicate", "second")
                with patch("sys.argv", ["importer", "artifact.zip", "--apply"]):
                    with self.assertRaisesRegex(SystemExit, "Duplicate archive entries"):
                        migration.main()
                self.assertEqual(original, [p.read_bytes() for p in projects])
                self.assertFalse(Path("global.json").exists())
            finally:
                os.chdir(previous)


    def test_missing_manifest_does_not_modify_projects(self):
        with tempfile.TemporaryDirectory() as directory:
            previous = Path.cwd()
            try:
                os.chdir(directory)
                Path("HydroPulse.sln").touch()
                projects = []
                for i in range(6):
                    project = Path("src") / str(i) / "test.csproj"
                    project.parent.mkdir(parents=True)
                    project.write_text("<TargetFramework>net9.0</TargetFramework>")
                    projects.append(project)
                original = [p.read_bytes() for p in projects]
                with zipfile.ZipFile("artifact.zip", "w") as archive:
                    archive.writestr("unrelated.txt", "not a migration")
                with patch("sys.argv", ["importer", "artifact.zip", "--apply"]):
                    with self.assertRaises(KeyError):
                        migration.main()
                self.assertEqual(original, [p.read_bytes() for p in projects])
                self.assertFalse(Path("global.json").exists())
                self.assertFalse(list(Path("src").rglob("packages.lock.json")))
            finally:
                os.chdir(previous)


    def test_duplicate_manifest_entries_are_rejected(self):
        with tempfile.TemporaryDirectory() as directory:
            previous = Path.cwd()
            try:
                os.chdir(directory)
                Path("HydroPulse.sln").touch()
                for i in range(6):
                    project = Path("src") / str(i) / "test.csproj"
                    project.parent.mkdir(parents=True)
                    project.write_text("<TargetFramework>net9.0</TargetFramework>")
                with zipfile.ZipFile("artifact.zip", "w") as archive:
                    archive.writestr("net10-locks.sha256",
                                     "abc  src/0/packages.lock.json\n"
                                     "abc  src/0/packages.lock.json\n")
                with patch("sys.argv", ["importer", "artifact.zip", "--apply"]):
                    with self.assertRaisesRegex(SystemExit, "Duplicate manifest entry"):
                        migration.main()
                self.assertFalse(Path("global.json").exists())
                self.assertFalse(list(Path("src").rglob("packages.lock.json")))
            finally:
                os.chdir(previous)


    def test_unexpected_manifest_paths_are_rejected(self):
        with tempfile.TemporaryDirectory() as directory:
            previous = Path.cwd()
            try:
                os.chdir(directory)
                Path("HydroPulse.sln").touch()
                for i in range(6):
                    project = Path("src") / str(i) / "test.csproj"
                    project.parent.mkdir(parents=True)
                    project.write_text("<TargetFramework>net9.0</TargetFramework>")
                with zipfile.ZipFile("artifact.zip", "w") as archive:
                    archive.writestr("net10-locks.sha256", "abc  ../outside.json\n")
                with patch("sys.argv", ["importer", "artifact.zip", "--apply"]):
                    with self.assertRaisesRegex(SystemExit, "Unexpected lock manifest paths"):
                        migration.main()
                self.assertFalse(Path("global.json").exists())
                self.assertFalse(list(Path("src").rglob("packages.lock.json")))
            finally:
                os.chdir(previous)


    def test_checksum_mismatch_is_rejected_before_writes(self):
        import hashlib
        with tempfile.TemporaryDirectory() as directory:
            previous = Path.cwd()
            try:
                os.chdir(directory)
                Path("HydroPulse.sln").touch()
                locks = []
                for i in range(6):
                    project = Path("src") / str(i) / "test.csproj"
                    project.parent.mkdir(parents=True)
                    project.write_text("<TargetFramework>net9.0</TargetFramework>")
                    locks.append(project.with_name("packages.lock.json"))
                expected = b'{"dependencies":{"net10.0":{}}}'
                digest = hashlib.sha256(expected).hexdigest()
                with zipfile.ZipFile("artifact.zip", "w") as archive:
                    archive.writestr("net10-locks.sha256", "".join(
                        f"{digest}  {lock.as_posix()}\n" for lock in locks))
                    for lock in locks:
                        archive.writestr(lock.as_posix(), expected + b" ")
                with patch("sys.argv", ["importer", "artifact.zip", "--apply"]):
                    with self.assertRaisesRegex(SystemExit, "Checksum mismatch"):
                        migration.main()
                self.assertFalse(Path("global.json").exists())
                self.assertFalse(any(lock.exists() for lock in locks))
            finally:
                os.chdir(previous)


    def test_wrong_framework_lock_is_rejected_before_writes(self):
        import hashlib
        with tempfile.TemporaryDirectory() as directory:
            previous = Path.cwd()
            try:
                os.chdir(directory)
                Path("HydroPulse.sln").touch()
                locks = []
                for i in range(6):
                    project = Path("src") / str(i) / "test.csproj"
                    project.parent.mkdir(parents=True)
                    project.write_text("<TargetFramework>net9.0</TargetFramework>")
                    locks.append(project.with_name("packages.lock.json"))
                data = b'{"dependencies":{"net9.0":{}}}'
                digest = hashlib.sha256(data).hexdigest()
                with zipfile.ZipFile("artifact.zip", "w") as archive:
                    archive.writestr("net10-locks.sha256", "".join(
                        f"{digest}  {lock.as_posix()}\n" for lock in locks))
                    for lock in locks:
                        archive.writestr(lock.as_posix(), data)
                with patch("sys.argv", ["importer", "artifact.zip", "--apply"]):
                    with self.assertRaisesRegex(SystemExit, "Incorrect lock target"):
                        migration.main()
                self.assertFalse(Path("global.json").exists())
                self.assertFalse(any(lock.exists() for lock in locks))
            finally:
                os.chdir(previous)


if __name__ == "__main__":
    unittest.main()
