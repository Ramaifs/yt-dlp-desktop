"""Compile the offline component installer from the verified portable payload."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parent.parent
PAYLOAD = ROOT / "builds/yt-dlp-desktop-win-x64"
GENERATED = ROOT / "builds/installer-includes"


def nsis_path(value):
    return str(value).replace("$", "$$").replace('"', '$\\"')


def component(path):
    if path.parts[:2] == ("tools", "yt-dlp"):
        return "ytdlp"
    if path.as_posix() in ("tools/ffmpeg.exe", "tools/ffprobe.exe"):
        return "ffmpeg"
    if path.as_posix() == "tools/deno.exe":
        return "deno"
    return "app"


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--makensis", default=shutil.which("makensis"))
    args = parser.parse_args()
    if not args.makensis:
        parser.error("Provide --makensis with the path to NSIS 3 makensis.exe")
    version = ET.parse(ROOT / "src/YtDlpDesktop.csproj").findtext(".//Version")
    manifest = json.loads((PAYLOAD / "distribution-files.json").read_text("utf-8"))
    groups = {name: [] for name in ("app", "ytdlp", "ffmpeg", "deno")}
    for filename, expected in manifest.items():
        relative = Path(filename)
        if relative.is_absolute() or ".." in relative.parts:
            raise ValueError(f"Unsafe payload path: {filename}")
        source = PAYLOAD / relative
        with source.open("rb") as stream:
            actual = hashlib.file_digest(stream, "sha256").hexdigest()
        if actual != expected:
            raise ValueError(f"Payload hash mismatch: {filename}")
        groups[component(relative)].append(relative)
    groups["app"].append(Path("distribution-files.json"))
    GENERATED.mkdir(parents=True, exist_ok=True)
    for name, files in groups.items():
        install = []
        uninstall = []
        directories = set()
        for relative in sorted(files):
            parent = str(relative.parent).replace("/", "\\")
            suffix = "" if parent == "." else "\\" + nsis_path(parent)
            install.extend([f'SetOutPath "$INSTDIR{suffix}"', f'File "{nsis_path(PAYLOAD / relative)}"'])
            uninstall.append(f'Delete "$INSTDIR\\{nsis_path(relative)}"')
            directories.update(p for p in relative.parents if p != Path("."))
        for directory in sorted(directories, key=lambda p: len(p.parts), reverse=True):
            uninstall.append(f'RMDir "$INSTDIR\\{nsis_path(directory)}"')
        (GENERATED / f"install-{name}.nsh").write_text("\n".join(install) + "\n", "utf-8")
        (GENERATED / f"uninstall-{name}.nsh").write_text("\n".join(uninstall) + "\n", "utf-8")
    installer = ROOT / "builds/yt-dlp-desktop-Setup-x64.exe"
    subprocess.run([args.makensis, "/INPUTCHARSET", "UTF8", "/WX", f"/DVERSION={version}",
                    f"/DINSTALLER={installer}", f"/DINCLUDES={GENERATED}", str(ROOT / "installer/setup.nsi")], check=True)
    print(installer)
    print("Embedded files by component", {name: len(files) for name, files in groups.items()})


if __name__ == "__main__":
    main()
