"""Export committed Bai4 files to the exact class-repository folder layout."""
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import zipfile

sys.stdout.reconfigure(encoding="utf-8")
root = Path(__file__).resolve().parent
git = ["git", "-c", f"safe.directory={root.as_posix()}"]


def output(*arguments):
    return subprocess.check_output(git + list(arguments), cwd=root).decode("utf-8")


if output("status", "--porcelain").strip():
    raise SystemExit("Con file chua commit. Commit ma nguon/README/anh truoc khi xuat bai.")
prefix = Path("Đàm Văn Việt - dtc245200682") / "Bai4"
export_root = root / "submission"
destination = export_root / prefix
destination.mkdir(parents=True, exist_ok=True)
names = list(filter(None, output("ls-files", "-z").split("\0")))
manifest = {}
for name in names:
    relative = Path(name)
    if any(part in {"bin", "obj", ".git", ".artifacts", "submission", "__pycache__"} for part in relative.parts):
        raise SystemExit(f"File khong duoc phep: {name}")
    source = (root / relative).resolve()
    target = (destination / relative).resolve()
    if not source.is_relative_to(root) or not target.is_relative_to(destination.resolve()):
        raise SystemExit(f"Duong dan vuot thu muc: {name}")
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(source, target)
    manifest[name] = hashlib.sha256(source.read_bytes()).hexdigest()
archive = export_root / "Bai4-dtc245200682.zip"
with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as package:
    # Use the manifest, not all destination files: never include stale/untracked files.
    for name in names:
        package.write(destination / name, (prefix / name).as_posix())
metadata = dict(commit=output("rev-parse", "HEAD").strip(), files=manifest,
                archive_sha256=hashlib.sha256(archive.read_bytes()).hexdigest(),
                note="Ban chuan bi cuc bo; khong phai bang chung da nop PR.")
(export_root / "manifest.json").write_text(json.dumps(metadata, indent=2, ensure_ascii=False), encoding="utf-8")
print(f"Da xuat {len(names)} file: {destination}")
print(f"ZIP: {archive}")
print(f"SHA256: {metadata['archive_sha256']}")
print(f"Commit: {metadata['commit']}")
