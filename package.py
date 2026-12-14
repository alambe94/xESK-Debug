# Copyright 2026 alambe94
# SPDX-License-Identifier: Apache-2.0
"""Stage a Windows xESK debugger kit from pinned local tools."""

import argparse
import hashlib
import io
import json
import os
from pathlib import Path
import shutil
import subprocess
import tarfile
import zipfile

HERE = Path(__file__).resolve().parent
ROOT = HERE if (HERE / "LICENSE").is_file() else HERE.parents[2]
DIGEST = "8619b12e6abdcbff747ce0e4a45d6e93c83073ba48c953840376a38c3829768d"


def include_tools(archive, source, output):
    if hashlib.sha256(archive.read_bytes()).hexdigest() != DIGEST:
        raise ValueError("Wrong OpenOCD archive")
    if hashlib.sha256(source.read_bytes()).hexdigest() != "51ff627a9b6b01d6372ca5732c9cc003d80a1bf9dde342d6d110714dd078572b":
        raise ValueError("Wrong OpenOCD source archive")
    with zipfile.ZipFile(archive) as z:
        data = z.read("openocd-d444158-i686-w64-mingw32.tar.gz")
    with tarfile.open(fileobj=io.BytesIO(data)) as snapshot:
        snapshot.extractall(output / "openocd", filter="data")
    with zipfile.ZipFile(source) as z:
        for name in z.namelist():
            relative = name.partition("/")[2]
            if not name.endswith("/") and (relative == "COPYING" or relative.startswith("LICENSES/")):
                dest = output / "openocd" / relative
                dest.parent.mkdir(exist_ok=True, parents=True)
                dest.write_bytes(z.read(name))
    shutil.copytree(ROOT / "tools/arm_gdb", output / "gdb",
                    ignore=shutil.ignore_patterns(".git", ".gitignore", "__pycache__"))
    gdb = output / "gdb/bin/arm-none-eabi-gdb.exe"
    if hashlib.sha256(gdb.read_bytes()).hexdigest() != "a43daf04b537eed926131e2f36c35a4ae632b74d08108976a889ee19661396cd":
        raise ValueError("Unexpected GDB executable")
    for name in ("arm-none-eabi-gdb", "arm-none-eabi-objdump", "arm-none-eabi-nm"):
        result = subprocess.check_output([output / "gdb/bin" / (name + ".exe"), "--version"])
        if name.endswith("gdb") and b"14.2.90.20240526" not in result:
            raise ValueError("Unexpected Arm GDB version")


def stage(archive, source, output):
    output.mkdir(parents=True, exist_ok=False)
    if archive is not None:
        include_tools(archive, source, output)
    shutil.copy2(ROOT / "LICENSE", output / "LICENSE")
    for name in ("adapter.cfg", "clock.cfg", "tm4c1294.cfg", "cortex-r.cfg", "README.md", "Setup.cs", "Discovery.cs", "Probe.cs", "Dependencies.cs"):
        shutil.copy2(HERE / name, output / name)
    (output / "demo").mkdir()
    for name in ("main.c", "ram.ld", "README.md"):
        shutil.copy2(HERE / "demo" / name, output / "demo" / name)
    compiler = Path(os.environ["SystemRoot"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    subprocess.run([compiler, "/nologo", "/target:winexe", "/optimize+", "/warnaserror",
                    "/reference:System.Windows.Forms.dll", "/reference:System.Drawing.dll",
                    "/reference:System.Web.Extensions.dll", "/out:setup-vscode.exe", "Setup.cs", "Discovery.cs", "Probe.cs", "Dependencies.cs"],
                   cwd=output, check=True)
    gcc = ROOT / "tools/arm_gcc/bin/arm-none-eabi-gcc.exe"
    if not gcc.is_file():
        gcc = shutil.which("arm-none-eabi-gcc")
        if not gcc:
            raise FileNotFoundError("Install Arm GNU Toolchain and put arm-none-eabi-gcc on PATH")
    subprocess.run([gcc, "-mcpu=cortex-m4", "-mthumb",
                    "-O0", "-g2", "-ffreestanding", "-nostdlib", "-T", "ram.ld",
                    "-fdebug-prefix-map=" + str(output / "demo").replace("\\", "/") + "=.",
                    "-fdebug-prefix-map=" + Path(gcc).resolve().parents[1].as_posix() + "=/arm-toolchain",
                    "-o", "counter.elf", "main.c"], cwd=output / "demo", check=True)
    hashes = {p.relative_to(output).as_posix(): hashlib.sha256(p.read_bytes()).hexdigest()
              for p in sorted(output.rglob("*")) if p.is_file()}
    (output / "sha256.json").write_text(json.dumps(hashes, indent=2), encoding="utf-8")


def release(destination):
    """Build only the standalone starter, never the bench dependencies."""
    destination = destination.resolve()
    destination.mkdir(parents=True, exist_ok=False)
    name = "xESK-Debug-Starter-Windows-x64"
    kit = destination / name
    stage(None, None, kit)
    archive = destination / (name + ".zip")
    with zipfile.ZipFile(archive, "x", compression=zipfile.ZIP_DEFLATED) as out:
        for path in sorted(kit.rglob("*")):
            if path.is_file():
                out.write(path, path.relative_to(destination))
    with zipfile.ZipFile(archive) as check:
        manifest = json.loads(check.read(name + "/sha256.json"))
        if set(check.namelist()) != {name + "/" + path for path in [*manifest, "sha256.json"]}:
            raise ValueError("Unexpected starter files")
        for path, expected in manifest.items():
            if hashlib.sha256(check.read(name + "/" + path)).hexdigest() != expected:
                raise ValueError("Starter checksum mismatch " + path)
    digest = hashlib.sha256(archive.read_bytes()).hexdigest()
    (destination / "SHA256SUMS").write_text(f"{digest}  {archive.name}\n", encoding="ascii")
    print(archive, digest)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--release", action="store_true", help="Create a starter ZIP and SHA256SUMS")
    parser.add_argument("archive", type=Path, nargs="?")
    parser.add_argument("source", type=Path, nargs="?")
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    if (args.archive is None) != (args.source is None):
        parser.error("Provide both OpenOCD archives for the bench bundle or neither for the starter")
    if args.release:
        if args.archive is not None:
            parser.error("Starter releases cannot include the bench archives")
        release(args.output)
    else:
        stage(args.archive, args.source, args.output.resolve())
