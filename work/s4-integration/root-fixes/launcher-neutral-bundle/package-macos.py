#!/usr/bin/env python3
"""Воспроизводимая локальная упаковка framework-dependent S3 launcher, без публикации."""
import argparse
import json
import os
from pathlib import Path
import plistlib
import shutil
import subprocess
import tempfile

LAUNCHER = Path(__file__).resolve().parents[1]
BUNDLE_ID = "com.devgame.launcher.s1"


def run(*args):
    subprocess.run([str(arg) for arg in args], check=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", type=Path, default=Path.home() / ".dotnet/dotnet")
    parser.add_argument("--output", type=Path, default=LAUNCHER / "Builds/S3/DevGameLauncher.app")
    args = parser.parse_args()
    if os.uname().sysname != "Darwin":
        parser.error("Упаковка/ad-hoc signing выполняются только на macOS")
    dotnet = args.dotnet.expanduser().resolve(strict=True)
    output = args.output.expanduser().absolute()
    if output.suffix != ".app" or output.is_symlink():
        parser.error("Выход должен быть обычным .app каталогом")
    if output.exists():
        info = output / "Contents/Info.plist"
        if not info.is_file() or plistlib.loads(info.read_bytes()).get("CFBundleIdentifier") != BUNDLE_ID:
            parser.error("Не перезаписываю bundle с другим владельцем/идентификатором")
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".launcher-package-", dir=output.parent) as temporary:
        stage = Path(temporary) / "DevGameLauncher.app"
        executable_root = stage / "Contents/MacOS"
        resources = stage / "Contents/Resources"
        resources.mkdir(parents=True)
        run(dotnet, "publish", LAUNCHER / "DevGame.Launcher/DevGame.Launcher.csproj", "-c", "Release", "--self-contained", "false", "-p:UseAppHost=true", "-p:RestoreLockedMode=true", "--nologo", "--output", executable_root)
        entrypoint = executable_root / "DevGame.Launcher"
        if not entrypoint.is_file():
            parser.error("Publish не создал executable apphost")
        info = {
            "CFBundleIdentifier": BUNDLE_ID,
            "CFBundleExecutable": "DevGame.Launcher",
            "CFBundleName": "DevGame Launcher S3",
            "CFBundleDisplayName": "DevGame Launcher S3",
            "CFBundlePackageType": "APPL",
            "CFBundleShortVersionString": "0.3.0",
            "CFBundleVersion": "300",
            "NSHighResolutionCapable": True,
            # Только несекретный путь локального runtime; никаких игровых ключей/токенов.
            "LSEnvironment": {"DOTNET_ROOT": str(dotnet.parent)},
        }
        with (stage / "Contents/Info.plist").open("wb") as stream:
            plistlib.dump(info, stream, sort_keys=True)
        shutil.copy2(LAUNCHER / "THIRD_PARTY_NOTICES.md", resources)
        native_count = 0
        for file in sorted(executable_root.rglob("*")):
            if file.is_file() and not file.is_symlink():
                kind = subprocess.check_output(["/usr/bin/file", "-b", str(file)], text=True)
                if kind.startswith("Mach-O") and file != entrypoint:
                    run("/usr/bin/codesign", "--force", "--sign", "-", "--timestamp=none", file)
                    native_count += 1
        run("/usr/bin/codesign", "--force", "--deep", "--sign", "-", "--timestamp=none", stage)
        native_count += 1  # apphost подписан вместе с внешним bundle
        run("/usr/bin/codesign", "--verify", "--deep", "--strict", stage)
        run("/usr/bin/plutil", "-lint", stage / "Contents/Info.plist")
        prior = Path(temporary) / "previous.app"
        if output.exists():
            os.rename(output, prior)
        try:
            os.rename(stage, output)
        except BaseException:
            if prior.exists():
                os.rename(prior, output)
            raise
        print(json.dumps({"bundle": str(output), "entrypoint": str(output / "Contents/MacOS/DevGame.Launcher"), "bundle_id": BUNDLE_ID, "framework_dependent": True, "runtime_root": str(dotnet.parent), "signed_native_files": native_count, "signing": "local-ad-hoc", "gui_launched": False}))


if __name__ == "__main__":
    main()
