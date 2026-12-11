import hashlib
import json
from pathlib import Path
import tempfile
import unittest
import zipfile

from release import ZIP, CHECKSUM, PROOF, matching_pr, matching_run, validate_package


class ReleaseTests(unittest.TestCase):
    def setUp(self):
        self.repo = "owner/project"
        self.head = "a" * 40
        self.tree = "b" * 40
        self.commit = "c" * 40
        self.pr = {"number": 7, "merged_at": "today", "merge_commit_sha": self.commit,
                   "base": {"ref": "master", "repo": {"full_name": self.repo}},
                   "head": {"sha": self.head, "repo": {"full_name": self.repo}}}
        self.run = {"id": 19, "run_attempt": 1, "head_sha": self.head, "head_repository": {"full_name": self.repo},
                    "event": "pull_request", "status": "completed", "conclusion": "success",
                    "path": ".github/workflows/build.yml"}

    def test_only_merged_trusted_pr(self):
        self.assertTrue(matching_pr(self.pr, self.repo, self.commit))
        self.assertFalse(matching_pr(self.pr, self.repo, "wrong"))
        self.assertFalse(matching_pr(self.pr | {"merged_at": None}, self.repo, self.commit))
        self.assertFalse(matching_pr(self.pr | {"head": {"repo": {"full_name": "fork/project"}}}, self.repo, self.commit))

    def test_only_successful_exact_head(self):
        self.assertTrue(matching_run(self.run, self.repo, self.head))
        for key, value in [("event", "push"), ("conclusion", "failure"), ("head_sha", "wrong"),
                           ("path", ".github/workflows/other.yml"), ("head_repository", None)]:
            self.assertFalse(matching_run(self.run | {key: value}, self.repo, self.head))

    def test_package_provenance(self):
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp)
            with zipfile.ZipFile(folder / ZIP, "w") as archive:
                archive.writestr("plugin.json", json.dumps({"Version": "0.3.1", "ExecuteFileName": "plugin.dll", "IcoPath": "Images/icon.png"}))
                for name in ("plugin.dll", "YouTubeTranscript.Core.dll", "Images/icon.png"):
                    archive.writestr(name, "fixture")
            digest = hashlib.sha256((folder / ZIP).read_bytes()).hexdigest()
            (folder / CHECKSUM).write_text(f"{digest}  {ZIP}\n", encoding="ascii")
            proof = dict(schema=1, repository=self.repo, run_id=19, run_attempt=1, pull_request=7, head=self.head,
                         tree=self.tree, version="0.3.1", merge_sha="d"*40, base="e"*40, zip_sha256=digest)
            (folder / PROOF).write_text(json.dumps(proof), encoding="utf-8")
            self.assertEqual(validate_package(folder, self.repo, self.run, self.pr, self.tree, "0.3.1"), digest)
            for key, value in [("tree", "wrong"), ("head", "wrong"), ("run_id", 99), ("run_attempt", 2), ("pull_request", 8),
                               ("repository", "fork/project"), ("version", "0.3.2"), ("zip_sha256", "0"*64)]:
                (folder / PROOF).write_text(json.dumps(proof | {key: value}), encoding="utf-8")
                with self.assertRaises(RuntimeError):
                    validate_package(folder, self.repo, self.run, self.pr, self.tree, "0.3.1")
            (folder / PROOF).write_text(json.dumps(proof), encoding="utf-8")
            (folder / CHECKSUM).write_text("wrong", encoding="ascii")
            with self.assertRaises(RuntimeError):
                validate_package(folder, self.repo, self.run, self.pr, self.tree, "0.3.1")


if __name__ == "__main__":
    unittest.main()
