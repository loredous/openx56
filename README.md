# OpenX56

An open-source utility for the Saitek/Logitech X56 HOTAS on Windows. It diagnoses problems and shows live
input. Everything is read-only except `rgb --send`, which sets the lighting colour of one half.

## Commands

Run these from the project folder with the .NET 10 SDK installed:

    dotnet run --project src/OpenX56.Cli -- doctor
    dotnet run --project src/OpenX56.Cli -- list
    dotnet run --project src/OpenX56.Cli -- monitor
    dotnet run --project src/OpenX56.Cli -- monitor --events --device throttle
    dotnet run --project src/OpenX56.Cli -- rgb --color 00FF00 --dry-run

- `doctor` checks USB, HID, Raw Input, DirectInput, live input, filter drivers and pending restarts.
- `list` shows each X56 device with its driver and driver stack.
- `monitor` shows live axes and buttons. `--events` prints changes; `--raw` prints reports as hex.
- `rgb --read` asks each half for its colour report and prints the reply. It changes nothing.
  On the one X56 tested, both halves failed the request with Windows error 31, so the colour may not be readable.
- `rgb --dry-run` prints the bytes that would set a colour and checks them against the device's descriptor.
  It sends nothing.
- `rgb --color 00FF00 --device stick --send` **changes the stick** (or use `throttle`): it sends the colour message
  to that half once. It can't send the notes' "finish" message, axis settings or calibration. The current colour can't
  be saved first, so write it down from the Logitech profiler, then close the profiler.

### What we know about lighting

The message format comes from the [x56linux](https://github.com/Chryseus/x56linux) protocol notes.

Confirmed on one X56 (stick revision 0014, throttle revision 0015):

- Sending `09 00 03 RR GG BB` plus 58 zeros as a feature report on interface 2 sets the colour of that half.
  Pure red, green and blue showed correctly on the stick, and green on the throttle.
- The "finish" message that the notes send afterwards wasn't needed on either half.
- Both halves keep their colour when unplugged.

Not tested: mixed colours and brightness levels, and red and blue on the throttle.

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
