# xESK Debug for VS Code

[Download the offline browser wizard](https://github.com/alambe94/xESK-Debug/releases/download/v0.1.0-preview.7/Start.html)
and open **Start.html** locally. The wizard creates a Cortex-Debug workspace
without installing a setup executable. Start with the [setup guide](browser/README.md)
for the TM4C1294XL and MSPM0G3507 RAM blink demos. Both new blink images have passed offline checks only.

## Debug over USB while xLOGIC captures

1. Install VS Code, Cortex-Debug and an Arm GDB toolchain with nm and objdump.
   Extract [OpenOCD for Windows x64 with native WinUSB](https://github.com/alambe94/openocd/releases/download/xesk-winusb-1/OpenOCD-xESK-Windows-x64-9ffd49e.zip).
   Keep the extracted bin and share directories together.
2. In the wizard, choose the CPU, session, USB lane and clock. Set Local tools
   to the extracted openocd/bin/openocd.exe and openocd/share/openocd/scripts.
3. Download and extract the workspace ZIP, then use **File > Open Workspace
   from File** in VS Code. Keep the xesk-support directory next to it.
4. Start xLOGIC capture, then press F5. Look for `WinUSB xESK` and `MI_05`
   (DAP1) or `MI_06` (DAP2) in the GDB server terminal.

Use one debugger per lane. The TM4C on DAP1 was exercised during capture
while DAP2 answered probe queries. Two simultaneous target debug sessions
still need physical verification. TCP uses the same board name and port
4441 or 4442, selected by lane.

See [release checksums and downloads](https://github.com/alambe94/xESK-Debug/releases/tag/v0.1.0-preview.7).
The [legacy Windows starter](LEGACY.md) uses a different tool installer.
