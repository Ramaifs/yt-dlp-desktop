"""Build the portable x64 distribution. Python 3.12+, .NET 10 SDK required."""
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import uuid
import urllib.request
import zipfile

ROOT = Path(__file__).resolve().parent.parent
CACHE = ROOT / "builds" / "downloads"
OUT = ROOT / "builds" / "yt-dlp-desktop-win-x64"
LOCK = ROOT / "components.lock.json"
OPENER = urllib.request.build_opener(urllib.request.ProxyHandler({}))


def fetch(url, target):
    target.parent.mkdir(parents=True, exist_ok=True)
    with OPENER.open(url, timeout=120) as response, target.with_suffix(".part").open("wb") as output:
        shutil.copyfileobj(response, output)
        final_url = response.url
    target.with_suffix(".part").replace(target)
    return final_url


def digest(path):
    return hashlib.file_digest(path.open("rb"), "sha256").hexdigest()


def main():
    CACHE.mkdir(parents=True, exist_ok=True)
    output = ROOT / "builds" / ("bundle-stage-" + uuid.uuid4().hex)
    output.mkdir()
    temporary = ROOT / "builds" / "temp"
    temporary.mkdir(exist_ok=True)
    os.environ["TEMP"] = str(temporary)
    os.environ["TMP"] = str(temporary)
    previous = json.loads(LOCK.read_text("utf-8")) if LOCK.exists() else {}
    sources = {
        "yt-dlp": ("https://github.com/yt-dlp/yt-dlp/releases/download/2026.11.23/yt-dlp_win.zip", "yt-dlp_win.zip", "Unlicense", "https://raw.githubusercontent.com/yt-dlp/yt-dlp/2026.11.23/LICENSE"),
        "deno": ("https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip", "deno.zip", "MIT", "https://raw.githubusercontent.com/denoland/deno/main/LICENSE.md"),
        "ffmpeg": ("https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip", "ffmpeg.zip", "GPL-3.0-or-later", "https://raw.githubusercontent.com/FFmpeg/FFmpeg/master/COPYING.GPLv3"),
    }
    records = {}
    for name, (url, filename, license_name, license_url) in sources.items():
        cached = CACHE / filename
        record = previous.get(name)
        if record:
            url = record["source"]
        elif not cached.exists() and "/releases/latest/download/" in url:
            repository, filename_part = url.split("/releases/latest/download/")
            with OPENER.open(repository + "/releases/latest", timeout=60) as release:
                tag = release.url.rsplit("/", 1)[-1]
            url = repository + "/releases/download/" + tag + "/" + filename_part
        if not cached.exists():
            print("Downloading", name, flush=True)
            fetch(url, cached)
            resolved = url
        else:
            resolved = url
        checksum = digest(cached)
        if record and checksum != record["sha256"]:
            raise RuntimeError(f"SHA-256 mismatch for {name}")
        records[name] = {"source": resolved, "sha256": checksum, "license": license_name, "license_source": license_url}
        license_path = ROOT / "licenses" / (name + ".txt")
        if not license_path.exists():
            fetch(license_url, license_path)

    subprocess.run(["dotnet", "publish", str(ROOT / "src/YtDlpDesktop.csproj"), "-c", "Release", "-r", "win-x64", "--self-contained", "true", "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true", "-p:DebugType=None", "-o", str(output)], check=True)
    tools = output / "tools"
    tools.mkdir(exist_ok=True)
    with zipfile.ZipFile(CACHE / "yt-dlp_win.zip") as zipped:
        zipped.extractall(tools / "yt-dlp")
    for archive, wanted in [("deno.zip", ["deno.exe"]), ("ffmpeg.zip", ["ffmpeg.exe", "ffprobe.exe"])]:
        with zipfile.ZipFile(CACHE / archive) as zipped:
            for filename in wanted:
                member = next(n for n in zipped.namelist() if n.rsplit("/", 1)[-1] == filename)
                with zipped.open(member) as source, (tools / filename).open("wb") as destination:
                    shutil.copyfileobj(source, destination)
            if archive == "ffmpeg.zip":
                for member in zipped.namelist():
                    if "license" in member.lower():
                        with zipped.open(member) as source:
                            (ROOT / "licenses" / ("ffmpeg-build-" + Path(member).name)).write_bytes(source.read())
    for name in records:
        exe = tools / "yt-dlp/yt-dlp.exe" if name == "yt-dlp" else tools / (name + ".exe")
        flag = "-version" if name == "ffmpeg" else "--version"
        records[name]["version"] = subprocess.check_output([str(exe), flag], text=True, encoding="utf-8").splitlines()[0]
    deno_version = records["deno"]["version"].split()[1]
    records["deno"]["source"] = f"https://github.com/denoland/deno/releases/download/v{deno_version}/deno-x86_64-pc-windows-msvc.zip"
    records["ffprobe"] = {"source": records["ffmpeg"]["source"], "version": subprocess.check_output([str(tools / "ffprobe.exe"), "-version"], text=True).splitlines()[0], "sha256": digest(tools / "ffprobe.exe"), "license": "GPL-3.0-or-later"}
    for name in ["yt-dlp", "deno", "ffmpeg"]:
        exe = tools / "yt-dlp/yt-dlp.exe" if name == "yt-dlp" else tools / (name + ".exe")
        records[name]["executable_sha256"] = digest(exe)
        records[name]["license_sha256"] = digest(ROOT / "licenses" / (name + ".txt"))
    runtime = json.loads((ROOT / "src/bin/Release/net10.0-windows/win-x64/yt-dlp-desktop.runtimeconfig.json").read_text("utf-8"))
    records["dotnet"] = {"frameworks": runtime["runtimeOptions"]["includedFrameworks"], "source": "https://github.com/dotnet/runtime", "license": "MIT"}
    LOCK.write_text(json.dumps(records, ensure_ascii=False, indent=2), "utf-8")
    shutil.copy2(LOCK, output / LOCK.name)
    shutil.copytree(ROOT / "licenses", output / "licenses", dirs_exist_ok=True)
    shutil.copytree(ROOT / "docs", output / "docs", dirs_exist_ok=True)
    for folder in ("AppData", "UserOutput/Music", "UserOutput/Video"):
        (output / folder).mkdir(parents=True, exist_ok=True)
    manifest = {str(path.relative_to(output)).replace("\\", "/"): digest(path)
                for path in output.rglob("*") if path.is_file() and path.name != "distribution-files.json"}
    (output / "distribution-files.json").write_text(json.dumps(manifest, indent=2), "utf-8")
    backup = None
    if OUT.exists():
        backup = ROOT / "builds" / ("previous-" + uuid.uuid4().hex[:8])
        OUT.rename(backup)
    shutil.copytree(output, OUT, dirs_exist_ok=True)
    if backup:
        for name in ("AppData", "settings.json", "Music", "Video", "UserOutput"):
            if (backup / name).exists():
                if (backup / name).is_dir():
                    shutil.copytree(backup / name, OUT / name, dirs_exist_ok=True)
                else:
                    shutil.copy2(backup / name, OUT / name)
    archive = ROOT / "builds" / "yt-dlp-desktop-win-x64"
    shutil.make_archive(str(archive), "zip", output)
    print("Created", str(archive) + ".zip", flush=True)


if __name__ == "__main__":
    main()
