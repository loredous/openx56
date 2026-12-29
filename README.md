# OpenX56

An open-source utility for the Saitek/Logitech X56 HOTAS on Windows. It diagnoses problems and shows live
input, and can set the lighting color and how each axis responds. Beyond plain reads, only these send anything to the X56:
`rgb --send` and the app's Lighting buttons, which set the lighting color, `config --request` and
choosing an axis in the app, which ask for its settings, `config --set ... --send` and the app's Apply button, which change them, and
`config --finish`, which sends one undocumented message.

OpenX56 is an independent project. It isn't made or supported by Logitech or Saitek, whose names belong to their owners. Changing axis settings
is experimental and has only been tested on one stick and one throttle, so use it at your own risk.

## Installing and removing

There's no download yet. To run it from the source code, install the .NET 10 SDK on Windows 11, then use the command under App.

Releases will be a zip file that needs no installer: extract it to a folder and start `OpenX56.App.exe`. It needs Microsoft's
.NET 10 Desktop Runtime. It installs no driver or service, and doesn't start with Windows.

To remove it, close OpenX56 and delete its folder. Your presets, mapping profiles and axis backups are in `Documents\OpenX56`; delete that
folder too if you don't want them. The lighting color and axis settings are stored in the X56 itself, so they stay as you left them. To
change those, do it in OpenX56 before removing it.

## App

    dotnet run --project src/OpenX56.App

The app shows live input, sets the lighting color, maps controls to keys, changes how each axis responds and runs the same checks as `doctor`. It
refuses to send anything while the Logitech profiler is running.

The Live input tab draws both halves as the pilot sees them, with every button, hat, switch and axis lighting up or moving as it's
used. Hats have eight sections: the POV reports eight directions itself, and the others press two of their four buttons for a diagonal.
The layout follows photos of a real X56, and the controls on the front of the stick are
drawn beside it. The throttle doesn't report whether its levers are locked
together, so the app works it out: locked levers gave exactly the same number at every step in our recordings, and separate ones didn't.
On one throttle, moving the unlocked levers together by hand, however carefully, never showed them as locked. The third mode position, M3 in our lists, is labelled S1 on the hardware.

To help with setting up a game, **Labels** switches the pictures to the names that games show: button numbers, counted from 1 or 0, and axis
names such as RZ. DirectInput, which many games use, counts buttons from 0, but many games add one. It lists the base's two rotaries both as
sliders, named `Dial` (RTY3) and `Slider` (RTY4). Each half also names the last button pressed
and the last axis moved, with the axis's exact value.

On the Axis settings tab, choose an axis to read its settings and open its page:

- **The graph** shows the curve for the settings on screen, and a dashed line for the stored ones when they differ.
- **The level line** is the position the X56 is reporting now. It isn't adjusted to match the curve, so it only follows new settings
  once they're applied. The X56 reports changes only, so an idle axis may have no line until you move it.
- **Settings:** the profile, deadband, input and output saturation, and curvature. The stored center is part of the calibration,
  so it can't be changed.
- **Presets** fill in the settings. You can save your own, and use them on any axis. Each is a JSON file in
  `Documents\OpenX56\Presets`; delete the file to remove the preset.
- **Nothing is sent until you choose Apply.** That uses the same steps and backups as `config --send` below, and the window can't be
  closed until it has finished.

Axes with changes that haven't been applied are highlighted in the list. The app asks before leaving the tab or closing the window
while there are any.

The mini-sticks are listed with a live view, but have no settings to change. Neither the protocol notes nor our recordings show any
stored in the X56. Logitech's Windows driver has a separate deadzone for them, which its
[release notes](https://support.logi.com/hc/en-in/articles/360025130494-X56-Space-Flight-H-O-T-A-S-Software) say is changed through
Game Controllers in Windows. We sent one read request for the mini-stick X axis (`0B 02 00 33`) to a stick at revision 0014. Windows accepted it, but no reply arrived
in 4 seconds. All nine documented axes do reply, so this suggests that nothing is stored, but one unanswered request doesn't prove it.
The throttle's mini-stick and the Y axes haven't been asked.

The owner of one X56 (stick revision 0014, throttle revision 0015) tried the various settings on every axis from this tab, and they all
seemed to work. No recordings were made to check them.

### Mapping controls to keys

The Mapping tab makes the X56's buttons, hats and switches press keys or mouse buttons. Press a control on the X56 to pick it, or
click it on the Live input picture, then choose what it presses. Changes are saved as you make them, in `Documents\OpenX56\Profiles`.

- **It's off each time the app starts.** Turn on **Send keys** to use it. Nothing is sent to the X56, and no driver is needed.
- It works only while OpenX56 is running, and pauses while OpenX56's own window is in front.
- **The Mode switch chooses the profile.** M1, M2 and S1 each use one, and turning the switch changes to it. The switch can't press keys
  itself. Positions can share a profile, and all three start with the same one. Choose a position in the app to set up its profile without
  turning the switch. The choices are kept in `Documents\OpenX56\Mode switch.json`. Until the throttle has reported the switch's position,
  M1's profile applies.
- A key is held for as long as its control is on, repeating at the speed set in Windows as a real keyboard's would, or tapped once for 50 ms if you choose that. Switches that are already on when the X56
  connects do nothing until they're used.
- Held keys are let go when mapping is turned off, the switch changes to another profile, that half is unplugged or the app closes. If the app is ended from
  Task Manager, a key can stay down until you press it on the keyboard.
- The game still sees the X56's own buttons.
- Windows ignores the keys, without saying so, while a program running as administrator is in front, unless OpenX56 is too.
- Some games' anti-cheat systems may not allow simulated keys.
- Keys are sent by position and named as on a US keyboard. Pause can't be mapped. To map the number pad's Enter, choose it from the list.

Every key and button was checked by catching what Windows received. It hasn't been tried in a game yet.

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
documented settings (see App above).

## Changing axis settings (experimental)

    dotnet run --project src/OpenX56.Cli -- config --device throttle --axis Dial --set xsat=1000,ysat=1000,deadband=100,curvature=500,profile=S,center=0 --dry-run

This prints everything that would change an axis, and sends nothing. It works for the
throttle's levers (`X` and `Y`) and four rotaries (`Z`, `Rz`, `Slider` and `Dial`), and the stick's `X`, `Y` and `Rz` (twist). `--set`
needs all six values because the change replaces them all, but the stored center can't be changed. Some combinations are refused
because they'd make an axis useless: the deadband can be up to 900, `ysat` must be at least 100, and `xsat` must be at least 50 more
than the deadband.

- The settings message has the same layout as the reply to a request, apart from its command byte. That was checked against
  the replies from all nine axes, and the throttle stores what it's sent (see below).
- The response table is what makes the settings take effect (see below). OpenX56 builds its own: a straight line with a
  flat middle. It's within one position of both tables recorded from the Logitech profiler.
- **Confirmed on one throttle (revision 0015), for the right base rotary:** with a deadband of 500 it reported 127
  throughout the middle half of its travel, and with 0 it reported all 256 positions again. All nine axes kept their
  original settings afterwards.
- **It survives unplugging:** after a replug, with the Logitech profiler closed, the middle half still reported 127.
- **A deadband can't be felt.** It only changes the position that the X56 reports; the control moves as before.

Replacing `--dry-run` with `--send` **changes the axis**. It:

1. reads the current settings, trying up to three times, and stops if it can't;
2. stops if the stored center would change, because that's part of the calibration;
3. saves the current settings to a new file in `Documents\OpenX56\Axis backups`, and stops if it can't;
4. sends the table and four messages once, in the Logitech profiler's order;
5. reads the settings back, trying up to three times, compares them, and prints the command that would put the old ones back.

It refuses while the Logitech profiler is running, and never resends or restores by itself.

The response table can't be read back, so check it by moving the control and watching its reported position in `monitor` or the app.

Found on one throttle (revision 0015), for the right base rotary only, before OpenX56 could send the table:

- It stores new values: deadbands of 100 and 500, and then 0 again, were all read back from the throttle.
- Stored settings survive unplugging: a deadband of 500 was still there after a replug.
- **The stored deadband had no visible effect,** before or after the replug. With it at 500, turning the rotary still
  gave smooth movement from 0 to 255, with no flat spot in the middle, just as at 0.
- **The Logitech profiler's deadband does work,** although it stores exactly the same settings. It left a flat spot at
  127 with the profiler closed. Storing 0 with OpenX56 afterwards didn't remove the flat spot.
- The notes' "end of config ?" message (`01 01`, sent with `config --device throttle --finish`) didn't apply the stored
  setting either.
- After the tests, all nine axes had their original settings.
- The throttle sometimes misses a read: once straight after a change, and once while its rotary was being turned.

The other three rotaries were later tried from the app (see above), but not recorded.

### The table decides, not the settings

The axis follows its response table, and the stored settings only describe it. That includes the profile and the deadband.
**Confirmed on one throttle (revision 0015), for the upper handle rotary,** by sending tables that disagreed with the settings:

| Table | Stored settings | What the rotary reported |
|---|---|---|
| Flat across the middle half | J, deadband 0 | Exactly the table's 129 positions |
| No deadband | S, deadband 500 | All 256 positions |

So the profile is only a choice of curve. With **S** the deadband is in the middle, and with **J** it's at the start. OpenX56 keeps the
axis's profile and stores settings that match its table, so that the Logitech profiler shows the right thing. The J shape was
recorded for a lever only; OpenX56 uses the same one for rotaries. Saturation and curvature weren't tested this way,
but both seemed to work when changed from the app.

Because the table decides, OpenX56 can use any curve, not just the recorded ones. It uses the recorded formula for every curvature. All
the recordings had a saturation of 1000, so the meaning of the others is OpenX56's own choice: `xsat` is where in the travel the highest
position is reached, and `ysat` is the furthest position reported. The Logitech profiler may draw them differently.

### The missing step: a response table

A USB recording of the Logitech profiler setting this rotary's deadband showed this sequence:

1. `0B 03 00 37` to interface 2: start
2. a 256-byte table to endpoint `0x04` (the "Bulk" interface), as four 64-byte writes
3. `0B 04 00 37` to interface 2: end
4. `0B 01 00 37 ...` to interface 2: the settings, in the format OpenX56 already used
5. `01 01` to interface 2: finish

The table has one output position for each of the rotary's 256 input positions. With deadband 0 it holds 223 different
values, and the rotary then reported exactly those 223 positions. The recording was made below Logitech's drivers, so
the throttle itself applies the table. The recorded tables are in `tests/OpenX56.Tests/Captures`.

A second recording, of the stick's X axis (revision 0014), showed the same five steps with a bigger table:

- It has 65536 entries of two bytes each (big-endian), sent as 2048 64-byte writes. That took the profiler almost 5 seconds.
- The table includes the deadband, the curve and the stored center: each side is scaled separately from the center.
- Every position the stick reported afterwards was in the table.
- The curve is half of a cubic B-spline whose control points are the center, both ends, and (c, 1 - c) on each side, where c is
  curvature / 1000. OpenX56 builds its own tables this way. They're within 8 of 65535 positions of all three recorded tables.

**Confirmed on one stick (revision 0014), for the X and Y axes:** with a deadband of 150 the middle reported exactly 32767, and with 0
it was smooth again. Each axis was tested on its own. Each change took about 6.5 seconds, and all nine axes had their original stored settings afterwards. Every
position the stick reported was in the table OpenX56 had sent.

One attempt failed safely with "Access is denied" while Logitech's `HUD.exe` was running, and worked once it had closed. OpenX56
doesn't check for the HUD, so close it before changing an axis.

A third recording, of the stick's twist axis, used curvature 800 and deadbands of 159 and 0:

- Its table has 4096 two-byte entries (128 writes, about half a second), matching the axis's 12 bits.
- Its stored center is 0, and the table is centered on the middle of the travel.
- The same formula, unchanged, comes within 4 of 4095 positions of both tables, so it holds at two curvatures so far.

**Confirmed on one stick (revision 0014), for twist:** a deadband of 150, then 0, each took about 2 seconds. Every position reported while
twisting from end to end was in the table just sent, and many weren't in the other one. All nine axes had their original stored settings afterwards.

The stick's tables are assumed to survive unplugging, as the rotary's table, the stored settings and the colors do. This wasn't tested separately.

A fourth recording, of the throttle's left lever (`X`), used curvature 500, profile J and deadbands of 199 and 0:

- Its table has 1024 two-byte entries (32 writes, about 0.1 seconds), matching the axis's 10 bits.
- **With profile J, the deadband is at the start of the travel,** not in the middle: with 199, the first 204 positions all report 0.
- The rest is a straight line to the end. OpenX56's own tables are within 2 of 1023 positions of both recorded ones.
- Both levers reported almost the same positions throughout, even while only the left one had a deadband, because they were probably
  locked together (see below).

**Confirmed on one throttle (revision 0015), for both levers:** each got a deadband of 150, then 0, while both were moving separately. Every
position the changed lever reported was in the table just sent, and the other lever kept its own table. Each change took about 1.6 seconds,
and all nine axes had their original stored settings afterwards.

**Locking the levers together makes the left lever's table apply to both.** Tested on the same throttle, with a deadband of 150 on one lever
and 0 on the other:

| Deadband on | Levers separate | Levers locked |
|---|---|---|
| Left | Only the left lever has it | Both have it |
| Right | Only the right lever has it | Neither has it |

While locked, both levers report the same position, within 5 of 1023. The right lever's deadband works again once they're unlocked.
So to use a deadband with the levers locked, set it on the left lever.

Not known: what an axis does with part of a table. If sending fails partway, OpenX56 says so even if the stored settings look right.

## If the X56 is missing from Game Controllers

Run `doctor`. If HID passes and DirectInput fails, restart Windows first, because it is the least invasive step.

On the first PC we diagnosed, several things changed before the X56 came back: a Windows update finished
installing, both halves were replugged, the two Logitech "Bulk" (WinUSB) driver packages were removed in Device
Manager, and Windows restarted again. We don't know which of these fixed it.

## Report layout

Bit positions come from the device's HID descriptor, and `doctor` compares them with the connected device.
Control names come from recording each physical control on one X56 (stick revision 0014, throttle revision 0015).
They are defined in `src/OpenX56.Core/Input/ReportLayout.cs`. Notes:

- Throttle buttons 28 and 29 are the K1 rocker's directions 1 and 2. The app draws 2 above 1, to match one real throttle.
- Stick buttons 15 to 17 are declared by the device, but no physical control was found for them. Button 15 has since been
  seen staying on. They may mirror the throttle's M1 to M3 mode dial, but that hasn't been tested. The app leaves them out; `monitor` still shows them.

## Tests

    dotnet test

The tests don't need an X56.

`build/publish.ps1` builds the files for a release into `artifacts\OpenX56`.

## Code signing policy

Releases aren't signed yet. The [code signing policy](CODE_SIGNING.md) says how they will be, who approves them, and what OpenX56 does with
your data: it sends nothing over the network.

## License and credits

OpenX56 is available under the [MIT License](LICENSE). See [CONTRIBUTING.md](CONTRIBUTING.md) to help.

The formats of the lighting and axis messages were first documented by the [x56linux](https://github.com/Chryseus/x56linux) project. OpenX56
uses those facts, but none of its code, which has a different license (GPL-3.0). The response tables were worked out from USB recordings of
Logitech's software setting up an X56.
