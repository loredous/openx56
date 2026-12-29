# OpenX56

An open-source utility for the Saitek/Logitech X56 HOTAS on Windows. It diagnoses problems and shows live
input, and can set the lighting color. Beyond plain reads, only these send anything to the X56: `rgb --send` and the
app's Set buttons, which set the lighting color, and `config --request` and the app's Read settings button, which
ask for axis settings.

## App

    dotnet run --project src/OpenX56.App

The app shows live input, sets the lighting color, shows the axis settings and runs the same checks as `doctor`. It
sends a color only when you choose a Set button, and asks for axis settings only when you choose Read settings. It
refuses to do either while the Logitech profiler is running. It can't change axis settings.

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
- `rgb --read` asks each half for its color report and prints the reply. It changes nothing.
  On the one X56 tested, both halves failed the request with Windows error 31, so the color may not be readable.
- `rgb --dry-run` prints the bytes that would set a color and checks them against the device's descriptor.
  It sends nothing.
- `rgb --color 00FF00 --device stick --send` **changes the stick** (or use `throttle`): it sends the color message
  to that half once. It can't send the notes' "finish" message, axis settings or calibration. The current color can't
  be saved first, so write it down from the Logitech profiler, then close the profiler.

### What we know about lighting

The message format comes from the [x56linux](https://github.com/Chryseus/x56linux) protocol notes.

Confirmed on one X56 (stick revision 0014, throttle revision 0015):

- Sending `09 00 03 RR GG BB` plus 58 zeros as a feature report on interface 2 sets the color of that half.
  Pure red, green and blue showed correctly on the stick, and green on the throttle.
- The "finish" message that the notes send afterwards wasn't needed on either half.
- Both halves keep their color when unplugged.

Not confirmed: how accurate mixed colors and brightness levels are.

#### The tested throttle's red light stays on

This is most likely a hardware fault in that one throttle, not a problem with the color message:

- Black shows red, blue shows purple and dim green (`#002000`) shows orange. Full green still looks green.
- Black and full red look the same, so the red value makes no visible difference.
- Unplugging the throttle didn't help, and the Logitech profiler also shows purple when set to blue.
- The stick shows blue correctly with the same message.

If your throttle does the same, try blue in the Logitech profiler. If that's purple too, OpenX56 can't fix it.

## Reading axis settings (experimental)

    dotnet run --project src/OpenX56.Cli -- config --read

This asks each half for feature report `0x08`, which can't change anything. On the one X56 tested, the stick's
reply contained settings for its X axis, with each value stored high byte first. The throttle's reply contained no
recognizable settings. The settings lie beyond the report's declared length, so they might be left over from an
earlier exchange. Prefer `--request`, below.

The reliable way to read an axis is to *send* a request with report `0x0B`, the same report that changes settings:

- `config --device stick --axis X --dry-run` prints that request and sends nothing.
- `config --device stick --axis X --request` sends it once and prints the reply.

Confirmed on one X56 (stick revision 0014, throttle revision 0015): all nine documented axes replied in the format the
notes describe, high byte first, and both halves kept sending normal input. All had saturation 1000/1000 and deadband 0:

| Axis | Curvature | Profile | Hall zero |
|---|---|---|---|
| Stick X | 586 | S | 31762 |
| Stick Y | 586 | S | 31434 |
| Stick twist | 800 | S | 0 |
| Both throttles, upper handle rotary | 500 | J | 0 |
| Lower handle rotary, both base rotaries | 500 | S | 0 |

The app's Read settings button returned the same values on that X56.

The setting names come from the notes; we haven't compared them with the Logitech profiler. The mini-sticks have no
documented settings.

There is no code that changes axis settings.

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
