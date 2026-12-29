# OpenX56

An open-source utility for the Saitek/Logitech X56 HOTAS on Windows. This first version is
**read-only**: it diagnoses problems and shows live input, and has no code that changes settings on the X56.

## Commands

Run these from the project folder with the .NET 10 SDK installed:

    dotnet run --project src/OpenX56.Cli -- doctor
    dotnet run --project src/OpenX56.Cli -- list
    dotnet run --project src/OpenX56.Cli -- monitor
    dotnet run --project src/OpenX56.Cli -- monitor --events --device throttle

- `doctor` checks USB, HID, Raw Input, DirectInput, live input, filter drivers and pending restarts.
- `list` shows each X56 device with its driver and driver stack.
- `monitor` shows live axes and buttons. `--events` prints changes; `--raw` prints reports as hex.

## If the X56 is missing from Game Controllers

Run `doctor`. If HID passes and DirectInput fails, restart Windows first, because it is the least invasive step.

On the first PC we diagnosed, several things changed before the X56 came back: a Windows update finished
installing, both halves were replugged, the two Logitech "Bulk" (WinUSB) driver packages were removed in Device
Manager, and Windows restarted again. We don't know which of these fixed it.

## Report layout

Bit positions come from the device's HID descriptor, and `doctor` compares them with the connected device.
Control names come from recording each physical control on one X56 (stick revision 0014, throttle revision 0015).
They are defined in `src/OpenX56.Core/Input/ReportLayout.cs`. Still unknown:

- Throttle buttons 28 and 29 are the K1 rocker, but which direction is which hasn't been recorded.
- Stick buttons 15 to 17 are declared by the device, but no physical control was found for them.

## Tests

    dotnet test

The tests don't need an X56.
