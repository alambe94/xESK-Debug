# Copyright 2026 alambe94
# SPDX-License-Identifier: Apache-2.0
"""Test the self-contained page in an isolated Chrome profile with no board."""

import argparse
import base64
import html
import io
import json
import re
import subprocess
import tempfile
import zipfile
from pathlib import Path


def check(page, chrome, output):
    script = Path(__file__).with_name("check.js").read_text(encoding="utf8")
    with tempfile.TemporaryDirectory(dir=output) as work:
        folder = Path(work).resolve()
        test = folder / "check.html"
        src = page.read_text(encoding="utf8")
        test.write_text(
            src.replace("</body>", "<script>" + script + "</script></body>"),
            encoding="utf8",
        )
        run = subprocess.run(
            [
                chrome,
                "--headless",
                "--disable-gpu",
                "--no-first-run",
                "--disable-background-networking",
                "--user-data-dir=" + str(folder / "profile"),
                "--virtual-time-budget=8000",
                "--dump-dom",
                test.as_uri(),
            ],
            check=True,
            capture_output=True,
            timeout=30,
        )
        raw = html.unescape(
            re.search(r"<body>(.*)</body>", run.stdout.decode(), re.DOTALL)[1]
        ).strip()
        assert raw.startswith('{"count"'), raw[:500]
        result = json.loads(raw)
    assert result["count"] == 32
    for key in ("data", "msp"):
        with zipfile.ZipFile(io.BytesIO(base64.b64decode(result[key]))) as z:
            assert z.testzip() is None
            assert "xesk-support/demo/blink.c" in z.namelist()
            for board in ("tm4c1294xl", "mspm0g3507"):
                image = z.read(f"xesk-support/demo/{board}.out")
                assert image[:5] == b"\x7fELF\x01" and image[18:20] == b"\x28\x00"
                base = 0x20200000 if board == "mspm0g3507" else 0x20000000
                assert base <= int.from_bytes(image[24:28], "little") < base + 0x8000
            assert not any(
                n.lower().endswith((".exe", ".dll", ".cmd", ".ps1"))
                for n in z.namelist()
            )
            for name in z.namelist():
                assert (output / name).resolve().is_relative_to(output.resolve())
            z.extractall(output)
    (output / "examples.json").write_text(
        json.dumps(result["examples"]), encoding="utf8"
    )
    print(
        "Chrome passed MSPM0G3507, TM4C and Cortex-R profiles, 32 K3 combinations, input guards and ZIP integrity"
    )


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("page", type=Path)
    parser.add_argument("chrome", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    args.output.mkdir(exist_ok=True, parents=True)
    check(args.page, args.chrome, args.output)
