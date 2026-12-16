# Five-minute xESK team demo

## Before the session

Use a test TM4C1294XL with its external debug adapter, target power and
an xESK probe. With both boards off, align pin 1 on DAP1. Connect the
probe's USB data port and Ethernet, then power the boards. Install VS Code
and Cortex-Debug. Follow [the setup guide](../README.md) to prepare the kit.
Open the offline browser wizard. Set the OpenOCD executable and scripts
paths to the WinUSB build. Select Cortex-M4F and the TM4C1294XL RAM
counter. Generate two workspaces, one for USB and one for TCP, on DAP1
at 1000 kHz SWD. For TCP, enter a resolvable board name or IPv4 address.
The demo resets the MCU and overwrites RAM. Save any work first.

## Show the probe

1. In the xESK management UI, show the probe identity, firmware and Ethernet
   link. Note its .local hostname. Keep firmware updates out of the live demo.
2. In xLogicWeb, select the probe and a known toggling input with a common
   ground and compatible voltage. Capture a short trace, zoom to two edges
   and read their interval. With the WinUSB build, keep a USB capture active
   during the USB debug step. Close the debug session before changing
   the capture clock or transport.
3. Open the USB .code-workspace file in VS Code. Check for (Workspace) in the title. Open demo main.c, set a breakpoint
   on `++count`, add `count` to Watch and press F5. Continue to the breakpoint.
   Show 0, press F10 and show 1. Stop the session.
4. Wait a few seconds. Open the TCP workspace and repeat. Point out the
   same source, ELF and breakpoint and the change in transport. Keep one
   debugger connected at a time. JTAG is an alternative with the full cable.
5. Stop debugging and reset the test board to resume the installed firmware.
   Close the web session and discard only the demo trace.

## If a session fails

Check target power, reference voltage, ground and ribbon orientation with
power off before rewiring. Check the selected lane and current IPv4 address.
Close any other debugger on that lane, wait a few seconds and reconnect at
100 kHz. Keep the USB workspace available if the lab network changes.
