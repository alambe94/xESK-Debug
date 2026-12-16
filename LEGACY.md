# Legacy xESK Windows starter through preview 5

Set up an xESK CMSIS-DAP probe for an independently powered Arm target.
The default profile uses a trusted OpenOCD target file and a matching
32-bit Arm ELF. You need VS Code
and [Cortex-Debug](https://marketplace.visualstudio.com/items?itemName=marus25.cortex-debug).
Install the extension once from Extensions. The prebuilt RAM example is for the TM4C only.
No Python or compiler is needed to use the wizard.

[Download the Windows starter](https://github.com/alambe94/xESK-Debug/releases)
or follow the [five-minute team demo](demo/README.md).
Check the ZIP with `Get-FileHash -Algorithm SHA256 <zip-path>` against
the release's SHA256SUMS file before extracting. The preview is unsigned.

## First run on Windows

1. Extract the ZIP to a writable folder. Open `setup-vscode.exe` and choose
   **Install tools**. Confirm the download. The wizard also offers setup
   when you first create a workspace. No administrator rights are needed.
2. Plug in the xESK USB data cable or choose **TCP** on a trusted LAN.
   Select your board, then **DAP1** or **DAP2**. Choose **Test DAP** while
   other debug sessions are closed. A reply ending in A means DAP1 and B
   means DAP2. This requests only the CMSIS-DAP serial number. It does not
   connect to a target, check target power or test SWD/JTAG wiring.
3. Choose the project, protocol and clock. Select **Create workspace**,
   open it in VS Code, install the recommended Cortex-Debug extension if
   needed and press **F5**. See the target-specific instructions below.

USB discovery reads the Windows device tree without claiming an interface.
Each board is listed once with the available DAP lanes. The wizard selects
a single probe automatically and uses its USB serial in generated workspaces.
Use **Find boards** after reconnecting. The picker reselects a matching
serial or hostname and leaves unmatched manual entries intact. Select the
lane wired to your target. Check the **PASS** or **FAIL** line below the
buttons. If Ethernet refuses a port, close any other debugger on that lane
and retry. A listed USB device or a discovered hostname alone does not
confirm that the lane is responding.

### Tool downloads and offline setup

The starter downloads the pinned Arm GDB archive from GitHub and the upstream
OpenOCD Windows CI artifact through [nightly.link](https://nightly.link/).
It checks SHA-256 before extracting with Windows tar.exe. Existing complete
tool folders are reused. Move incomplete folders aside before retrying.
The local bench bundle already includes these tools. The wizard does not
install VS Code or extensions on your behalf.

If downloads are blocked or the CI artifact expires, install the complete
tool directories next to `setup-vscode.exe` manually.

- Extract [Arm GDB](https://github.com/alambe94/xpack-arm-gdb/archive/cd9b200f6ee674ef950ca6ccf7784be1de940f5a.zip)
  into `gdb`. Check that `gdb/bin` contains arm-none-eabi-gdb.exe, nm and objdump.
- Extract the [OpenOCD Windows snapshot](https://github.com/openocd-org/openocd/actions/runs/48998619875/artifacts/16627315631)
  and its inner tar.gz into `openocd`. Check for `openocd/bin/openocd.exe` and
  `openocd/share/openocd/scripts`. GitHub may require sign-in for CI artifacts.
  If expired, use a Windows build with CMSIS-DAP USB bulk and TCP support.

## Find a probe over Ethernet

Select **TCP** to scan the local network. The wizard listens for replies for
about 1.6 seconds and lists each xESK board once with its hostname, 12-digit
board ID and current IPv4 address. It uses the firmware's existing
`_xlogic._tcp.local` advertisement for `xesk-control`. Scanning leaves
both debug ports free. Choose **Find boards** to refresh.

A single result fills an empty host field. With several probes, pick one by
ID. You can also enter a name like `bench-01.local` or a numeric IPv4 address.
Leave the port off. Use a trusted LAN and verify the board before programming.
If multicast is blocked or the computer cannot resolve .local names, use IPv4.

| Lane | Ethernet port | USB interface |
| --- | --- | --- |
| DAP1 | 4441 | 5 |
| DAP2 | 4442 | 6 |

Choose the lane wired to the target. The two lanes share a hostname.
Generate a workspace for each lane to switch between them. Discovered names
are saved in the workspace so OpenOCD resolves them again at launch, even
after an address change. Rename or regenerate a workspace if the board name
changes. The wizard does not assign a fixed IP or detect which target is wired.

## Choose a target

**Generic Arm** is the default. Select a project directory, its ELF and
**Target CFG**. After tool setup the file picker starts in OpenOCD's
`scripts/target` tree. You can also select a trusted target file elsewhere.
OpenOCD executes the file as Tcl. Use a script that defines the target and
leaves the adapter and transport to the wizard. The wizard loads the xESK
adapter first and applies your speed after the script. Avoid board scripts
that select another probe or initialize the connection themselves.

Attach is the default and halts the core. The target file may perform other
actions. Enable **Also create Flash and debug configuration** only if your
script supports the correct flash driver and reset sequence. That adds a
second launch entry which programs the ELF and runs to main. The wizard
cannot verify that an ELF or script matches the physical board.

### Clock requests

The default is 1000 kHz. Choose **10000** in **Clock (kHz)** to request
10 MHz. With the current SK-AM64B firmware, SWD at this request uses a
nominal 34-tick period (9.804 MHz). JTAG can round to 33 ticks (10.101 MHz).
Choose 9800 kHz for a nominal 9.804 MHz JTAG clock. TM4C profiles omit
10000 for JTAG to stay within the 10 MHz rating. Check the target limit
when choosing a generic script. These numbers are calculated nominal rates.
Changing the rate creates a separate workspace.

### Open the workspace for F5

The folder and workspace show the same source files. Only the generated
`.code-workspace` contains this wizard's launch configuration. Choose
**Yes** after creating it, or use **File > Open Workspace from File** in
VS Code. Use the window marked **(Workspace)** and select the named xESK
configuration under Run and Debug. If F5 prompts for a debugger or reports
an invalid servertype, check that you opened that file and that Cortex-Debug
is enabled. Opening just the folder misses the OpenOCD settings. The wizard
does not edit your project's .vscode/launch.json.

## TM4C1294XL quick start

1. Extract the whole ZIP to a writable folder. Run `setup-vscode.exe`.
2. Choose **TM4C1294XL RAM counter demo**, USB, DAP1, SWD and 1000 kHz. Connect the
   probe's USB data port. For Ethernet choose TCP and select your board. Use a trusted lab network. No separate GDB server PC is required.
3. Create and open the generated `.code-workspace`. In Run and Debug select
   **RAM counter** and press **F5**. The demo resets the target and replaces
   RAM contents. Keep it off targets doing useful work. It does not program
   flash. Step into the loop, watch `count` and set a breakpoint on the increment.
   Reset or power-cycle the target to return to its installed firmware.
4. For a real project select **My TM4C1294XL firmware**, the source folder and
   its matching ARM ELF with debug symbols. **Attach** can halt the running
   core. **Flash and debug** programs the selected firmware and runs to main.
   Build your ELF first. The wizard never programs the device by itself.

The wizard leaves existing VS Code settings intact. Reopen the generated
workspace for subsequent sessions. It contains absolute paths. If you move
the kit or change settings, rename the previous workspace and regenerate.
Use one probe at a time or specify its exact case-sensitive USB serial.
Start at 100 kHz for wiring checks.

## Generic Cortex-R4F and Cortex-R5F

Select the core, source directory and matching 32-bit Arm ELF. Enter the
decimal debug AP index (0 through 255) and the core's 4 KiB aligned debug
register base in hexadecimal from your SoC manual. This address is distinct
from the program entry point and RAM base. The ELF selects the byte order.
JTAG is the default. Choose SWD only if the SoC exposes it.

Attach halts one already running core. The wizard uses symbols from the ELF
and sends no reset or load commands. The reset shortcut also requests halt.
Both profiles use OpenOCD's `cortex_r4` driver. They assume a directly accessible
ADIv5 debug port with a single four-bit JTAG TAP or a single SWD target.
Power, clocks, debug authorization and any debug router must be configured
before use. Multi-TAP chains, SoC initialization and flash require a board
configuration. The wizard cannot verify that the ELF matches the selected CPU.

## Tool provenance

- [OpenOCD Windows snapshot d444158](https://github.com/openocd-org/openocd/actions/runs/48998619875)
  from upstream master, including the Windows TCP socket fixes. This build
  runs as a 32-bit process on Windows x64. [Source](https://github.com/openocd-org/openocd/tree/d44415841895cfecd2fc7015b1e8e47021cd9d1b).
- [Standalone Arm GDB](https://github.com/alambe94/xpack-arm-gdb/tree/cd9b200f6ee674ef950ca6ccf7784be1de940f5a),
  including its README and license in `gdb`.
- This local preview is for bench evaluation. Before redistributing the tools,
  provide the corresponding sources and applicable license materials.

## Verification and troubleshooting

The TM4C1294XL RAM demo passed live VS Code tests with Cortex-Debug 1.12.1
on DAP1 and DAP2 at a requested 1 MHz over USB and Ethernet with both SWD and JTAG.
Each session stopped on the increment in main.c and showed `count` change
from 0 to 1 after a step. A separate DAP1 USB SWD test programmed an 88-byte
test image, stopped and stepped in flash. The original sector was restored
and the complete 1 MiB readback matched two backups. The wizard does not
back up or restore your firmware automatically. Physical Cortex-R sessions
remain unverified.

Close the first session before changing transports. If TCP reports a failed
CMSIS-DAP Connect after USB, wait a few seconds and reconnect. An immediate
switch failed once during testing. Both VS Code runs passed with a pause.
If JTAG reports an all-zero scan chain after an SWD session, stop the
debugger and reset the test target before retrying. DAP2 required this once.
GDB can warn about CP1252 conversion while displaying variables.

Offline tests parse all three profiles on both lanes over SWD and JTAG.
A local TCP responder checks the port, framing and Connect request. QEMU
provides a separate stepping check for the RAM counter.

## Command-line checks

From the extracted folder, pipe output through PowerShell to wait for the
Windows GUI executable. The install command downloads missing tools without
a dialog. Replace the example serial or hostname with your board's value.

```powershell
.\setup-vscode.exe --install-tools | Out-String
.\setup-vscode.exe --discover-usb | Out-String
.\setup-vscode.exe --discover | Out-String
.\setup-vscode.exe --test-dap USB xESK123456abcdef 1 | Out-String
.\setup-vscode.exe --test-dap TCP bench-01.local 2 | Out-String
```

## Build the starter from source

Install Python 3.12 or newer and .NET Framework 4.8 on Windows x64.
Put Arm GNU Toolchain's `arm-none-eabi-gcc` on PATH. From the standalone
repository root, use a fresh output directory.

```powershell
python check_discovery.py
python package.py --release dist
```

This builds and verifies a starter ZIP and SHA256SUMS with no GDB or
OpenOCD binaries. For offline checks, add the tool directories described
above to the extracted kit and provide a local QEMU Arm executable.

```powershell
python check_kit.py dist/xESK-Debug-Starter-Windows-x64 path/to/qemu-system-arm.exe
```

## Building inside xSDK

Run `python tools/xesk/debug/package.py --release scratch/debug-release`
to use the repository-managed Arm GCC. For a local bench bundle also
install the repository's Arm GDB and QEMU tools.
Download [the Windows snapshot](https://github.com/openocd-org/openocd/actions/runs/48998619875/artifacts/16627315631)
as `upstream.zip` and [its source](https://codeload.github.com/openocd-org/openocd/zip/d44415841895cfecd2fc7015b1e8e47021cd9d1b)
as `source.zip` into scratch. Retain the inputs locally as CI artifacts
expire. Run these commands with Python 3.12 or newer and .NET Framework 4.8.

```powershell
python tools/xesk/debug/package.py scratch/upstream.zip scratch/source.zip scratch/xESK-Debug
python tools/xesk/debug/check_kit.py scratch/xESK-Debug tools/qemu/bin/qemu-system-arm.exe
Compress-Archive -LiteralPath scratch/xESK-Debug -DestinationPath scratch/xESK-Debug.zip
```
