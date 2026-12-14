# Copyright 2026 alambe94
# SPDX-License-Identifier: Apache-2.0
"""Exercise an extracted xESK kit entirely on localhost, with no USB access."""

import argparse
import hashlib
import itertools
import json
from pathlib import Path
import socket
import struct
import subprocess
import tempfile


def generate(kit, project, link, lane, protocol, host="", elf="", *profile, rate="1000"):
    return subprocess.run([kit / "setup-vscode.exe", "--generate", str(project), str(elf),
                           link, str(lane), protocol, rate, host, *profile], timeout=10).returncode


def openocd(config, *commands):
    argv = [config["serverpath"]]
    for directory in config["searchDir"]:
        argv.extend(["-s", directory])
    for cmd in config["openOCDPreConfigLaunchCommands"]:
        argv.extend(["-c", cmd])
    for script in config["configFiles"]:
        argv.extend(["-f", script])
    for cmd in commands:
        argv.extend(["-c", cmd])
    return argv


def frame(stream):
    header = stream.read(8)
    if not header:
        return None
    magic, count, kind, reserved = struct.unpack("<4sHBB", header)
    assert (magic, kind, reserved) == (b"DAP\0", 1, 0) and 0 < count <= 1024, header
    return stream.read(count)


def check_info(kit):
    for lane, expected in ((1, "ESKDUALDAP01-A"), (2, "ESKDUALDAP01-B")):
        for identity in (expected, "ESKDUALDAP01-X"):
            with socket.socket() as listener:
                listener.bind(("127.0.0.1", 4440 + lane))
                listener.listen(1)
                listener.settimeout(5)
                with subprocess.Popen([kit / "setup-vscode.exe", "--test-dap", "TCP", "127.0.0.1", str(lane)],
                                      stdout=subprocess.PIPE, stderr=subprocess.PIPE) as proc:
                    conn, _ = listener.accept()
                    with conn, conn.makefile("rb") as stream:
                        conn.settimeout(4)
                        assert frame(stream) == b"\0\3"
                        reply = b"\0\x0f" + identity.encode() + b"\0"
                        conn.sendall(struct.pack("<4sHBB", b"DAP\0", len(reply), 2, 0) + reply)
                        assert frame(stream) is None
                    out, _ = proc.communicate(timeout=5)
                    assert (proc.returncode == 0) == (identity == expected)
                    if identity == expected:
                        assert out.strip() == expected.encode()
    print("DAP_Info identity, lane mismatch and no target access OK")


def tcp_probe(config, lane, protocol):
    # Accept only localhost, stop at Connect, never emulate a target.
    with socket.socket() as listener:
        listener.bind(("127.0.0.1", 4440 + lane))
        listener.listen(1)
        listener.settimeout(4)
        argv = openocd(config, "gdb port disabled", "tcl port disabled", "telnet port disabled", "init", "shutdown")
        proc = subprocess.Popen(argv, stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT)
        seen = []
        try:
            conn, _ = listener.accept()
            with conn, conn.makefile("rb") as stream:
                conn.settimeout(4)
                for _ in range(24):
                    request = frame(stream)
                    if not request:
                        break
                    seen.append(request[:4].hex())
                    if request[0] == 2:
                        assert request[1] == (1 if protocol == "swd" else 2), seen
                        return
                    if request[0] == 0:
                        data = {0xff: b"\0\4", 0xfe: b"\1", 0xf0: b"\3\0",
                                3: b"ESKDUALDAP01-A\0" if lane == 1 else b"ESKDUALDAP01-B\0",
                                4: b"2.1.2\0"}.get(request[1], b"")
                        reply = bytes([0, len(data)]) + data
                    else:
                        reply = bytes([request[0], 0])
                    conn.sendall(struct.pack("<4sHBB", b"DAP\0", len(reply), 2, 0) + reply)
            raise AssertionError(seen)
        finally:
            if proc.poll() is None:
                proc.terminate()
            proc.wait(timeout=5)
            if not seen or not seen[-1].startswith("02"):
                print(seen, proc.returncode)


def simulate(kit, qemu):
    with socket.socket() as listener:
        listener.bind(("127.0.0.1", 0))
        port = listener.getsockname()[1]
    proc = subprocess.Popen([qemu, "-M", "mps2-an386", "-display", "none", "-S", "-gdb",
                             "tcp:127.0.0.1:" + str(port), "-kernel", "counter.elf"], cwd=kit / "demo")
    try:
        argv = [kit / "gdb/bin/arm-none-eabi-gdb.exe", "-nx", "-batch", "counter.elf"]
        for cmd in ["set confirm off", "target remote 127.0.0.1:" + str(port), "load",
                    "set $sp = 0x20008000", "set $pc = main", "break main.c:17",
                    "continue", "print count", "next", "print count", "detach"]:
            argv.extend(["-ex", cmd])
        result = subprocess.run(argv, cwd=kit / "demo", capture_output=True, timeout=15, text=True)
        print(result.stdout[-550:], result.stderr[-300:])
        assert result.returncode == 0 and "$1 = 0" in result.stdout and "$2 = 1" in result.stdout
    finally:
        proc.terminate()
        proc.wait(timeout=5)


def check(kit, qemu):
    for path, expected in json.loads((kit / "sha256.json").read_text()).items():
        assert hashlib.sha256((kit / path).read_bytes()).hexdigest() == expected, path
    with tempfile.TemporaryDirectory(dir=kit.parent) as temp:
        project = Path(temp)
        existing = project / ".vscode/launch.json"
        existing.parent.mkdir()
        existing.write_text("// existing user configurations\n")
        elf = kit / "demo/counter.elf"
        for link, lane, protocol in itertools.product(["USB", "TCP"], [1, 2], ["swd", "jtag"]):
            host = "127.0.0.1" if link == "TCP" else ""
            assert generate(kit, project, link, lane, protocol, host, elf) == 0
            path = project / f"xESK-{link}-DAP{lane}-{protocol}.code-workspace"
            attach, launch = json.loads(path.read_text())["launch"]["configurations"]
            assert attach["request"] == "attach" and launch["request"] == "launch"
            argv = openocd(attach, "shutdown")
            subprocess.run(argv, check=True, timeout=8, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
            if link == "TCP":
                tcp_probe(attach, lane, protocol)
            print(link, lane, protocol, "OK")
        # Parser fixtures only. No executable is downloaded to a core.
        for cpu, big in [("R4F", True), ("R5F", False)]:
            symbols = project / (cpu + ".elf")
            header = bytearray(elf.read_bytes()[:52])
            if big:
                header[5] = 2
                header[18:20] = b"\x00\x28"
            symbols.write_bytes(header)
            for link, lane, protocol in itertools.product(["USB", "TCP"], [1, 2], ["swd", "jtag"]):
                host = "127.0.0.1" if link == "TCP" else ""
                assert generate(kit, project, link, lane, protocol, host, symbols, cpu, "3", "0x80123000") == 0
                path = project / f"xESK-{cpu}-AP3-0x80123000-{link}-DAP{lane}-{protocol}.code-workspace"
                attach, = json.loads(path.read_text())["launch"]["configurations"]
                assert attach["request"] == "attach" and "overrideLaunchCommands" not in attach
                assert attach["overrideAttachCommands"] == attach["overrideResetCommands"] == ["monitor halt"]
                commands = attach["openOCDPreConfigLaunchCommands"]
                assert "set xESK_AP 3" in commands and "set xESK_BASE 0x80123000" in commands
                assert "set xESK_ENDIAN " + ("big" if big else "little") in commands
                argv = openocd(attach, "echo [target names]", "shutdown")
                output = subprocess.check_output(argv, stderr=subprocess.STDOUT, timeout=8, text=True)
                assert f"xesk_{cpu}.core" in output, output
                if link == "TCP":
                    tcp_probe(attach, lane, protocol)
            print(cpu, "attach profiles OK")
        for invalid in [("R7", "1", "0x1000"), ("R5F", "256", "0x1000"),
                        ("R4F", "0", "0x123"), ("R5F", "1", "0x1000; exit"), ("R5F", "", "")]:
            assert generate(kit, project, "USB", 1, "jtag", "", elf, *invalid) != 0
        assert generate(kit, project, "USB", 1, "jtag", "", "", "R5F", "0", "0x1000") != 0
        for lane in (1, 2):
            assert generate(kit, project, "TCP", lane, "swd", "Bench-01.LOCAL.", elf) == 0
            workspace = project / f"xESK-bench-01.local-TCP-DAP{lane}-swd.code-workspace"
            config = json.loads(workspace.read_text())["launch"]["configurations"][0]
            commands = config["openOCDPreConfigLaunchCommands"]
            assert "set xESK_HOST bench-01.local" in commands
            assert f"set xESK_LANE {lane}" in commands
            assert "127.0.0.1" not in workspace.read_text()
            subprocess.run(openocd(config, "shutdown"), check=True, timeout=8,
                           stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        for bad in ("", ".local", "-x.local", "x-.local", "bad.local;exit", "a.b.local",
                    "10.0.0.256", "host.local:4441", "test.local\n", "a" * 64 + ".local"):
            assert generate(kit, project, "TCP", 1, "swd", bad, elf) != 0, bad
        print("Hostname and dual-lane workspace checks OK")
        assert existing.read_text() == "// existing user configurations\n"
        assert generate(kit, project, "TCP", 1, "swd", "localhost; exit", elf) != 0
        assert generate(kit, project, "TCP", 1, "swd", "127.0.0.2", elf) != 0
        assert generate(kit, project, "USB", 1, "swd", "", existing) != 0
        assert generate(kit, project, "USB", 2, "jtag", "XESK123456ABCDEF", elf) == 0
        ws = project / "xESK-xESK123456abcdef-USB-DAP2-jtag.code-workspace"
        assert "set xESK_SERIAL xESK123456abcdef" in ws.read_text()
        # Parse a real third-party target script. The demo ELF only supplies
        # an Arm header for the wizard. Never initialize or load the target.
        target = kit / "openocd/share/openocd/scripts/target/st/stm32f4x.cfg"
        for protocol in ("swd", "jtag"):
            for flag in ("--target", "--target-flash"):
                assert generate(kit, project, "USB", 2, protocol, "", elf, flag, target, rate="10000") == 0
                suffix = "-launch" if flag == "--target-flash" else ""
                ws = project / f"xESK-cfg-stm32f4x{suffix}-USB-DAP2-{protocol}-10000kHz.code-workspace"
                profiles = json.loads(ws.read_text())["launch"]["configurations"]
                assert len(profiles) == (2 if suffix else 1)
                assert profiles[0]["request"] == "attach"
                assert all(c["servertype"] == "openocd" for c in profiles)
                if suffix:
                    assert profiles[1]["request"] == "launch"
                assert [Path(f).name for f in profiles[0]["configFiles"]] == [
                    "adapter.cfg", "stm32f4x.cfg", "clock.cfg"]
                assert "set xESK_KHZ 10000" in profiles[0]["openOCDPreConfigLaunchCommands"]
                cmd = openocd(profiles[0], "echo [target names]", "adapter speed", "shutdown")
                output = subprocess.check_output(cmd, stderr=subprocess.STDOUT, timeout=8, text=True)
                assert "stm32f4x.cpu" in output and "10000 kHz" in output, output
        for invalid in (existing, project / "missing.cfg"):
            assert generate(kit, project, "USB", 1, "swd", "", elf, "--target", invalid) != 0
        assert generate(kit, project, "USB", 1, "jtag", "", elf, rate="10000") != 0
        assert generate(kit, project, "USB", 1, "swd", "", elf, rate="10000") == 0
        assert generate(kit, project, "USB", 1, "jtag", "", elf, rate="9800") == 0
        assert generate(kit, project, "USB", 1, "jtag", "", elf, "R5F", "1", "0x1000", rate="10000") == 0
        print("Custom target, OpenOCD backend and clock profiles OK")
    check_info(kit)
    simulate(kit, qemu)


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Run checks without Python optimization")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("kit", type=Path)
    parser.add_argument("qemu", type=Path)
    args = parser.parse_args()
    check(args.kit.resolve(), args.qemu.resolve())
