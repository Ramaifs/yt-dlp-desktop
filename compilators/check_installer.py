"""Exercise installation and uninstall in isolated folders without shell registration."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import uuid

from build_installer import ROOT, PAYLOAD, component


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("installer", type=Path)
    args = parser.parse_args()
    manifest = json.loads((PAYLOAD / "distribution-files.json").read_text("utf-8"))
    work = ROOT / "builds" / ("installer-check-" + uuid.uuid4().hex)
    checks = []
    for mode in ("none", "full"):
        destination = work / mode
        destination.mkdir(parents=True)
        settings = destination / "settings.json"
        settings.write_text('{"Theme":"Dark"}', "utf-8")
        media = destination / "Music" / "keep.txt"
        media.parent.mkdir()
        media.write_text("user media fixture", "utf-8")
        new_settings = destination / "AppData/settings.json"
        new_settings.parent.mkdir()
        new_settings.write_text('{"Theme":"Light"}', "utf-8")
        new_media = destination / "UserOutput/Video/keep.txt"
        new_media.parent.mkdir(parents=True)
        new_media.write_text("new user media fixture", "utf-8")
        subprocess.run([str(args.installer.resolve()), "/S", "/ISOLATED", f"/DEPENDENCIES={mode}", f"/D={destination}"], check=True, timeout=180)
        for filename, expected in manifest.items():
            installed = destination / filename
            selected = mode == "full" or component(Path(filename)) == "app"
            if selected:
                with installed.open("rb") as stream:
                    assert hashlib.file_digest(stream, "sha256").hexdigest() == expected, filename
            else:
                assert not installed.exists(), filename
        assert (destination / "Uninstall.exe").is_file()
        assert settings.read_text("utf-8") == '{"Theme":"Dark"}'
        # _?= keeps the uninstaller in this process so its exit status is observable.
        subprocess.run([str(destination / "Uninstall.exe"), "/S", f"_?={destination}"], check=True, timeout=120)
        assert settings.read_text("utf-8") == '{"Theme":"Dark"}'
        assert media.read_text("utf-8") == "user media fixture"
        assert new_settings.read_text("utf-8") == '{"Theme":"Light"}'
        assert new_media.read_text("utf-8") == "new user media fixture"
        assert not (destination / "yt-dlp-desktop.exe").exists()
        assert not (destination / "tools/yt-dlp/yt-dlp.exe").exists()
        checks.append(f"PASS {mode}: payload hashes, component selection, uninstall, settings and media preserved")
        print(checks[-1], flush=True)
    (ROOT / "builds/installer-check-results.txt").write_text("\n".join(checks), "utf-8")


if __name__ == "__main__":
    main()
