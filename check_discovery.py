# Copyright 2026 alambe94
# SPDX-License-Identifier: Apache-2.0
"""Offline checks against the production C# mDNS parser."""

import base64
import os
from pathlib import Path
import struct
import subprocess
import tempfile


def name(*labels):
    return b"".join(bytes([len(label)]) + label for label in labels) + b"\0"


def record(owner, kind, data):
    return owner + struct.pack("!HHIH", kind, 1, 10, len(data)) + data


def packet(host=b"test-bench", protocol=b"xesk-control", port=5555):
    service = name(b"_xlogic", b"_tcp", b"local")
    instance = b"\x04Demo\xc0\x0c"
    target = name(host, b"local")
    txt = name(b"id=123456789abc", b"proto=" + protocol)[:-1]
    return (struct.pack("!6H", 987, 0x8400, 1, 1, 0, 3) + service + b"\0\x0c\0\x01"
            + record(b"\xc0\x0c", 12, instance)
            + record(target, 1, bytes([192, 0, 2, 10]))
            + record(instance, 33, struct.pack("!HHH", 0, 0, port) + target)
            + record(instance, 16, txt))


def check():
    compiler = Path(os.environ["SystemRoot"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    source = Path(__file__).resolve().with_name("Discovery.cs")
    with tempfile.TemporaryDirectory() as directory:
        folder = Path(directory)
        harness = folder / "Parser.cs"
        harness.write_text("""
using System;
class Parser {
    static void Main() {
        var first = new Board { Host="xESK123456abcdef" };
        var other = new Board { Host="xESK987654fedcba" };
        var single = new[] { first };
        var both = new[] { other, first };
        if (Board.PickerIndex(single, "") != 1 ||
            Board.PickerIndex(single, first.Host) != 1 ||
            Board.PickerIndex(both, first.Host) != 2 ||
            Board.PickerIndex(both, "") != 0 ||
            Board.PickerIndex(single, other.Host) != 0 ||
            Board.PickerIndex(single, "manual.local") != 0 ||
            Board.PickerIndex(new Board[0], first.Host) != 0 ||
            Board.PickerIndex(new[] { new Board { Host="one.local" } }, "one.local") != 1)
            throw new Exception("Board selection changed on rescan");
        string text;
        while ((text = Console.ReadLine()) != null) {
            var b = Discovery.Parse(Convert.FromBase64String(text), 987, "192.0.2.10");
            Console.WriteLine(b == null ? "-" : b.ToString());
        }
    }
}
""", encoding="ascii")
        exe = folder / "Parser.exe"
        subprocess.run([compiler, "/nologo", "/out:" + str(exe), source, harness], check=True)
        valid = packet()
        invalid = [valid[:i] for i in range(len(valid))]
        invalid.extend([packet(protocol=b"xesk-recovery"), packet(protocol=b"xlogic-net"),
                        packet(port=4441), packet(host=b"bad;exit"), packet(host=b"-bad"),
                        valid.replace(b"\xc0\x0c", b"\xc0\xff"), valid.replace(b"id=", b"xx="),
                        valid.replace(b"123456789abc", b"123456789abz"),
                        valid.replace(bytes([192, 0, 2, 10]), bytes([192, 0, 2, 11])),
                        valid.replace(b"\x03\xdb", b"\x03\xdc"), valid + bytes(4096)])
        inputs = b"".join(base64.b64encode(data) + b"\n" for data in [valid, *invalid])
        result = subprocess.run([exe], input=inputs, stdout=subprocess.PIPE, check=True, timeout=10)
        lines = result.stdout.decode().splitlines()
        if lines != ["test-bench.local    123456789abc    192.0.2.10", *(["-"] * len(invalid))]:
            raise AssertionError(lines)
        print("mDNS parser passed", len(lines), "cases")


if __name__ == "__main__":
    check()
