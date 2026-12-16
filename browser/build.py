# Copyright 2026 alambe94
# SPDX-License-Identifier: Apache-2.0
"""Build the offline static wizard. No native host programs are distributed."""

import argparse
import base64
import hashlib
import json
import shutil
import subprocess
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
DEBUG = HERE.parent


def text_bytes(path):
    return path.read_text(encoding="utf8").encode("utf8")


def build(directory):
    root = DEBUG if (DEBUG / "LICENSE").exists() else DEBUG.parents[2]
    gcc = root / "tools/arm_gcc/bin/arm-none-eabi-gcc.exe"
    if not gcc.exists():
        gcc = shutil.which("arm-none-eabi-gcc")
    if not gcc:
        raise FileNotFoundError(
            "Install arm-none-eabi-gcc to build the TM4C RAM example"
        )
    directory.mkdir(exist_ok=True, parents=True)
    support = ("adapter.cfg", "clock.cfg", "cortex-r.cfg", "k3-r5.cfg", "tm4c1294.cfg")
    files = {name: text_bytes(DEBUG / name) for name in support}
    files["LICENSE"] = text_bytes(root / "LICENSE")
    with tempfile.TemporaryDirectory(dir=directory) as work:
        demo = Path(work)
        for name in ("main.c", "ram.ld"):
            files["demo/" + name] = text_bytes(DEBUG / "demo" / name)
            (demo / name).write_bytes(files["demo/" + name])
        subprocess.run(
            [
                gcc,
                "-mcpu=cortex-m4",
                "-mthumb",
                "-O0",
                "-g2",
                "-ffreestanding",
                "-nostdlib",
                "-T",
                "ram.ld",
                f"-fdebug-prefix-map={demo.resolve().as_posix()}=.",
                f"-fdebug-prefix-map={Path(gcc).resolve().parents[1].as_posix()}=/arm-toolchain",
                "-o",
                "counter.elf",
                "main.c",
            ],
            cwd=demo,
            check=True,
        )
        files["demo/counter.elf"] = (demo / "counter.elf").read_bytes()
    assets = {
        name: base64.b64encode(data).decode("ascii") for name, data in files.items()
    }
    html = (HERE / "template.html").read_text(encoding="utf8")
    js = (HERE / "wizard.js").read_text(encoding="utf8")
    output = html.replace("__ASSETS__", json.dumps(assets, sort_keys=True)).replace(
        "__CODE__", js
    )
    (directory / "Start.html").write_bytes(output.encode())
    (directory / "README.md").write_bytes(text_bytes(HERE / "README.md"))
    sums = "".join(
        hashlib.sha256((directory / name).read_bytes()).hexdigest() + "  " + name + "\n"
        for name in ("Start.html", "README.md")
    )
    (directory / "SHA256SUMS.txt").write_bytes(sums.encode())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    build(parser.parse_args().directory.resolve())
