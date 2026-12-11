"""Publish the already-tested PR package; never restore, compile or run tests here."""
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
import zipfile

ZIP = "Flow.Launcher.Plugin.YouTubeTranscript.zip"
CHECKSUM = ZIP + ".sha256"
PROOF = "provenance.json"


def cmd(*args):
    return subprocess.check_output(args, text=True).strip()


def api(path):
    return json.loads(cmd("gh", "api", path))


def pages(path):
    return json.loads(cmd("gh", "api", "--paginate", "--slurp", path))


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def matching_pr(pr, repo, commit):
    return (pr.get("merged_at") and pr.get("merge_commit_sha") == commit
            and pr["base"]["ref"] == "master"
            and pr["base"]["repo"]["full_name"] == repo
            and (pr["head"].get("repo") or {}).get("full_name") == repo)


def matching_run(run, repo, head):
    return (run.get("event") == "pull_request" and run.get("status") == "completed"
            and run.get("conclusion") == "success" and run.get("head_sha") == head
            and (run.get("head_repository") or {}).get("full_name") == repo
            and run.get("path") == ".github/workflows/build.yml")


def validate_proof(proof, repo, run, pr, tree, version):
    expected = dict(schema=1, repository=repo, run_id=run["id"],
                    run_attempt=run["run_attempt"], pull_request=pr["number"], head=pr["head"]["sha"],
                    tree=tree, version=version)
    require(all(proof.get(k) == v for k, v in expected.items()), "Artifact provenance does not match master and the merged PR")
    for field in ("merge_sha", "base"):
        require(re.fullmatch(r"[0-9a-f]{40}", proof.get(field, "")), "Invalid provenance commit")
    require(re.fullmatch(r"[0-9a-f]{64}", proof.get("zip_sha256", "")), "Invalid ZIP digest")


def validate_package(folder, repo, run, pr, tree, version):
    require({p.name for p in folder.iterdir()} == {ZIP, CHECKSUM, PROOF}, "Unexpected artifact files")
    proof = json.loads((folder / PROOF).read_text(encoding="utf-8"))
    validate_proof(proof, repo, run, pr, tree, version)
    digest = hashlib.sha256((folder / ZIP).read_bytes()).hexdigest()
    require(digest == proof["zip_sha256"], "ZIP differs from the verified artifact")
    require((folder / CHECKSUM).read_text(encoding="ascii").strip() == f"{digest}  {ZIP}", "Invalid checksum file")
    with zipfile.ZipFile(folder / ZIP) as archive:
        require(archive.testzip() is None, "Damaged ZIP")
        names = archive.namelist()
        require(len(names) == len(set(names)), "Duplicate ZIP entries")
        require(all(not n.startswith(("/", "\\")) and "\\" not in n and ".." not in n.split("/") for n in names), "Unsafe ZIP entries")
        manifest = json.loads(archive.read("plugin.json").decode("utf-8-sig"))
        require(manifest["Version"] == version, "Package version differs from master")
        require(all(n in names for n in (manifest["ExecuteFileName"], "YouTubeTranscript.Core.dll", manifest["IcoPath"].replace("\\", "/"))), "Missing packaged files")
        require("Flow.Launcher.Plugin.dll" not in names, "Host SDK included")
    return digest


def find_artifact(repo, commit, tree):
    prs = [p for page in pages(f"repos/{repo}/commits/{commit}/pulls?per_page=100")
           for p in page if matching_pr(p, repo, commit)]
    require(len(prs) == 1, "Master commit must originate from exactly one merged same-repository PR")
    pr = prs[0]
    head = pr["head"]["sha"]
    runs = [r for page in pages(f"repos/{repo}/actions/workflows/build.yml/runs?event=pull_request&head_sha={head}&status=success&per_page=100")
            for r in page["workflow_runs"] if matching_run(r, repo, head)]
    candidates = []
    for run in runs:
        name = f"plugin-{pr['number']}-{tree}-{run['run_attempt']}"
        artifacts = [a for page in pages(f"repos/{repo}/actions/runs/{run['id']}/artifacts?per_page=100")
                     for a in page["artifacts"] if a["name"] == name and not a["expired"]]
        for artifact in artifacts:
            candidates.append((run, artifact))
    require(candidates, "No successful PR artifact for the exact master tree; refusing to build or publish unverified code")
    run, artifact = max(candidates, key=lambda pair: pair[1]["id"])
    return pr, run, artifact


def tag_commit(repo, tag):
    result = cmd("git", "ls-remote", f"https://github.com/{repo}.git", f"refs/tags/{tag}", f"refs/tags/{tag}^{{}}")
    return result.splitlines()[-1].split()[0] if result else None


def current_master(repo):
    return api(f"repos/{repo}/git/ref/heads/master")["object"]["sha"]


def release_view(repo, tag):
    matches = [r for page in pages(f"repos/{repo}/releases?per_page=100")
               for r in page if r["tag_name"] == tag]
    require(len(matches) <= 1, "Duplicate release tags")
    return matches[0] if matches else None


def check_published(release, repo, tag, commit, digest, checksum_digest):
    require(tag_commit(repo, tag) == commit and not release["draft"] and not release["prerelease"], "Existing release is inconsistent")
    assets = {a["name"]: a for a in release["assets"]}
    require(ZIP in assets and CHECKSUM in assets, "Published release lacks required assets")
    require(assets[ZIP].get("digest") == "sha256:" + digest, "Published ZIP digest differs from tested package")
    require(assets[CHECKSUM].get("digest") == "sha256:" + checksum_digest, "Published checksum digest differs from tested package")


def main():
    repo = os.environ["GITHUB_REPOSITORY"]
    commit = os.environ["GITHUB_SHA"]
    require(cmd("git", "rev-parse", "HEAD") == commit, "Unexpected checkout")
    require(current_master(repo) == commit, "A newer master commit exists; refusing to publish a stale release")
    tree = cmd("git", "rev-parse", "HEAD^{tree}")
    version = json.loads(Path("src/Plugin/plugin.json").read_text(encoding="utf-8"))["Version"]
    require(re.fullmatch(r"\d+\.\d+\.\d+", version), "Invalid stable version")
    tag = "v" + version
    previous = json.loads(cmd("git", "show", "HEAD^:src/Plugin/plugin.json"))["Version"]
    if version == previous:
        existing = release_view(repo, tag)
        require(existing and not existing["draft"] and not existing["prerelease"], "Version was not bumped and has no stable release")
        print("Version unchanged; no release or rebuild needed")
        return
    require(tuple(map(int, version.split("."))) > tuple(map(int, previous.split("."))), "Version must increase")
    pr, run, artifact = find_artifact(repo, commit, tree)
    with tempfile.TemporaryDirectory() as temp:
        folder = Path(temp)
        cmd("gh", "run", "download", str(run["id"]), "--repo", repo, "--name", artifact["name"], "--dir", temp)
        digest = validate_package(folder, repo, run, pr, tree, version)
        checksum_digest = hashlib.sha256((folder / CHECKSUM).read_bytes()).hexdigest()
        require(current_master(repo) == commit, "Master changed during validation")
        existing = release_view(repo, tag)
        tagged = tag_commit(repo, tag)
        require(tagged is None or tagged == commit, "Version tag points to another commit")
        if existing and not existing["draft"]:
            check_published(existing, repo, tag, commit, digest, checksum_digest)
            print("Exact verified release already published")
            return
        files = [str(folder / ZIP), str(folder / CHECKSUM)]
        if existing:
            require(tagged == commit or existing["target_commitish"] == commit, "Draft targets a different commit")
            cmd("gh", "release", "upload", tag, *files, "--clobber", "--repo", repo)
        else:
            cmd("gh", "release", "create", tag, *files, "--target", commit, "--generate-notes", "--draft", "--repo", repo)
        require(current_master(repo) == commit, "Master changed before publication")
        cmd("gh", "release", "edit", tag, "--draft=false", "--prerelease=false", "--latest", "--repo", repo)
        release = release_view(repo, tag)
        require(release is not None, "Release could not be verified")
        check_published(release, repo, tag, commit, digest, checksum_digest)
        print(f"Published {tag} from verified PR run {run['id']}, tree {tree}, SHA-256 {digest}")


if __name__ == "__main__":
    main()
