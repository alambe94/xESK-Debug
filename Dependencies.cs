// Copyright 2026 alambe94
// SPDX-License-Identifier: Apache-2.0

using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;

internal static class Dependencies
{
    const string GdbRoot = "xpack-arm-gdb-cd9b200f6ee674ef950ca6ccf7784be1de940f5a";
    const string GdbUrl = "https://codeload.github.com/alambe94/xpack-arm-gdb/zip/cd9b200f6ee674ef950ca6ccf7784be1de940f5a";
    const string GdbHash = "a8f7568573f473fb555c7caa6059b754b0d11af85a6ab4fabcb516151da52d96";
    const string OcdUrl = "https://nightly.link/openocd-org/openocd/actions/artifacts/16627315631.zip";
    const string OcdHash = "8619b12e6abdcbff747ce0e4a45d6e93c83073ba48c953840376a38c3829768d";
    static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;

    static bool Ready(string dir, bool gdb)
    {
        string[] files = gdb ? new[] { "bin/arm-none-eabi-gdb.exe", "bin/arm-none-eabi-objdump.exe",
                                      "bin/arm-none-eabi-nm.exe" }
                             : new[] { "bin/openocd.exe", "share/openocd/scripts/target/ti/stellaris.cfg",
                                       "share/openocd/scripts/target/swj-dp.tcl" };
        foreach (string file in files)
            if (!File.Exists(Path.Combine(dir, file))) return false;
        return true;
    }

    internal static bool Complete()
    {
        return Ready(Path.Combine(Root, "gdb"), true) && Ready(Path.Combine(Root, "openocd"), false);
    }

    static void Extract(string dir, string archive, string output)
    {
        string tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
        var info = new ProcessStartInfo(tar, "-xf " + archive + " -C " + output) {
            WorkingDirectory = dir, CreateNoWindow = true, UseShellExecute = false
        };
        using (var process = Process.Start(info)) {
            if (!process.WaitForExit(120000)) {
                process.Kill();
                process.WaitForExit();
                throw new IOException("Extraction timed out.");
            }
            if (process.ExitCode != 0) throw new IOException("Could not extract " + archive);
        }
    }

    static void InstallOne(bool gdb)
    {
        string name = gdb ? "gdb" : "openocd";
        string final = Path.Combine(Root, name);
        if (Ready(final, gdb)) return;
        if (Directory.Exists(final) || File.Exists(final))
            throw new IOException("Incomplete " + name + " installation. Rename that folder before retrying.");
        string stage = Path.Combine(Root, ".install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try {
            string zip = Path.Combine(stage, "tools.zip");
            using (var client = new WebClient()) {
                client.Headers[HttpRequestHeader.UserAgent] = "xESK-Debug";
                client.DownloadFile(gdb ? GdbUrl : OcdUrl, zip);
            }
            using (var file = File.OpenRead(zip))
            using (var sha = SHA256.Create()) {
                string digest = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
                if (digest != (gdb ? GdbHash : OcdHash))
                    throw new IOException(name + " checksum mismatch. Download discarded.");
            }
            Extract(stage, "tools.zip", ".");
            string source = Path.Combine(stage, gdb ? GdbRoot : "openocd");
            if (!gdb) {
                Directory.CreateDirectory(source);
                Extract(stage, "openocd-d444158-i686-w64-mingw32.tar.gz", "openocd");
            }
            if (!Ready(source, gdb)) throw new IOException("Incomplete " + name + " archive.");
            Directory.Move(source, final);
        } finally { Directory.Delete(stage, true); }
    }

    internal static void Install()
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        InstallOne(true);
        InstallOne(false);
    }
}
