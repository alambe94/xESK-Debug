# xESK Debug in a browser

Download **Start.html** and open it locally in a current desktop browser.
The same file can be served from a static site. Workspace generation stays
offline. External download links open only when clicked. The page does not
install software or access the probe. Use only software and
downloads permitted by your organization.

## Prepare the debug computer

Install VS Code with Cortex-Debug and an Arm toolchain containing
arm-none-eabi-gdb, arm-none-eabi-nm and arm-none-eabi-objdump. Install
OpenOCD with CMSIS-DAP USB bulk and, for Ethernet, CMSIS-DAP TCP support.
Test the tool paths from your normal environment. Restart VS Code after
changing PATH. If needed, enter absolute paths in Local tools. The scripts
folder contains target/ti/stellaris.cfg and, for R5F, target/ti/k3.cfg.

### Tested Windows tools

Use organization-approved tools and verify downloaded archives with
`Get-FileHash -Algorithm SHA256 <archive>`. No setup-vscode.exe is needed.

- [Arm GDB ZIP](https://github.com/alambe94/xpack-arm-gdb/archive/cd9b200f6ee674ef950ca6ccf7784be1de940f5a.zip) from the pinned xPack mirror. Extract the whole directory.
  Set Arm toolchain bin directory to the folder containing all three programs,
  for example `C:/Arm/bin`.
  SHA-256 `a8f7568573f473fb555c7caa6059b754b0d11af85a6ab4fabcb516151da52d96`.
- [xESK OpenOCD Windows x64 ZIP](https://github.com/alambe94/openocd/releases/download/xesk-winusb-1/OpenOCD-xESK-Windows-x64-9ffd49e.zip)
  includes the native WinUSB backend and CMSIS-DAP TCP. Extract into
  `C:/Tools` and keep `bin` and `share` together. Choose
  `C:/Tools/openocd/bin/openocd.exe` and
  `C:/Tools/openocd/share/openocd/scripts` in Local tools.
  SHA-256 `33c8d6ff6d2623ff79da41cd84795c8e57cadd8786f9b7ba8915bd28beab0adf`.
- Install [Cortex-Debug](https://marketplace.visualstudio.com/items?itemName=marus25.cortex-debug)
  in VS Code. Use your own paths if they differ from these examples.

## Generate and run

1. Select the CPU, debug session, connection and lane. USB interfaces 5
   and 6 correspond to DAP1 and DAP2. TCP uses ports 4441 and 4442.
   Enter an IPv4 address or resolvable .local name. No discovery is attempted.
2. Both LaunchPad demos include a board-specific Arm ELF (.out) and source.
   For your project, browse a 32-bit Arm ELF. The browser sees its name,
   not its full path. Enter the absolute path on the debug computer or
   place the matching file beside the workspace at the indicated relative
   path. The same applies to Other Arm and its trusted target CFG.
   The wizard does not copy project files into the ZIP. Recheck paths
   and image contents before starting a session.
3. Download the workspace ZIP and extract into a new folder. Open the
   .code-workspace file in VS Code. Keep xesk-support beside it.
   Workspace file only reuses an existing support folder from this release.
4. Choose a configuration in Run and Debug. Attach can halt the core.
   Launch may reset, overwrite RAM or program flash as selected. Press F5.
   For either demo, break at ++count in xesk-support/demo/blink.c.
   Source paths in your own ELF must match this machine.

## Step through the LaunchPad demos

| Board | Default | RAM image | LED |
| --- | --- | --- | --- |
| EK-TM4C1294XL | DAP1 | tm4c1294xl.out | D1 on PN1 |
| LP-MSPM0G3507 | DAP2, SWD only, 1 MHz | mspm0g3507.out | Red LED1 on PA0, J4 fitted |

Power the board, isolate its onboard probe and verify ground and VTref.
MSPM0 examination may reset the MCU even during attach. Use the matching
LaunchPad only. Each RAM demo resets the core and replaces SRAM without
programming flash. Open each workspace in its own window. Press F5 to
load, then F5 to continue. Watch `count` and `led_on`. At `++count`, press
F10 three times to change the LED. Use F11 on `led_write` to inspect GPIO.
Disable the breakpoint and continue for continuous blinking. The software
delay depends on the reset clock. Use a fresh ZIP for the new support files.

## USB debugging during xLOGIC capture

Start xLOGIC capture first. Choose the new OpenOCD executable explicitly
if another version is on PATH. Existing xESK USB workspaces using
`usb_bulk`, VID/PID 1209:0003 and interface 5 or 6 select WinUSB
automatically with this build. The GDB server log should show
`WinUSB xESK` and `MI_05` (DAP1) or `MI_06` (DAP2). Use one session per
lane and set the probe serial if multiple boards are present. Close
debug sessions before changing capture clocks or transports.

For the TM4C RAM example use a normal breakpoint on `++count`.
The TM4C hardware breakpoint unit cannot match SRAM addresses.
Both JTAG and SWD were tested on DAP1 with DAP2 answering probe queries
during USB capture. Two simultaneous physical targets remain untested.

## Cortex-R targets

R4F defaults to AP 0 and debug base 0x80005000. Both are editable.
Confirm the register base, debug routing and RAM map for your device.
Use manual reset on the perfboard. SRST requires verified hardware.
The wizard checks ELF structure but cannot identify a board's IRAM range.

AM243x and AM644x use JTAG and the K3 script with debug AP 1. The core
sets the displayed debug base. For a second xESK, isolate the target's
onboard debugger, select the running core and attach with matching symbols.
Standalone loads are limited to main0_r5.0. AXI-AP needs an absolute ELF
path and directly linked on-chip SRAM. These profiles have offline checks
only. Do not use standalone loads on a running multicore application.

## Build from source

From the xESK-Debug checkout with Arm GCC on PATH, run
`python browser/build.py dist/browser`. In xSDK, run
`python tools/xesk/debug/browser/build.py scratch/browser-kit`. Use the generated Start.html as a single static page.
No Windows wizard or host debugger executable is part of this distribution.
