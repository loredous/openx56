# OpenX56

A free, open-source replacement for the abandoned Windows utilities for the Saitek and Logitech X56 HOTAS. It shows live input, sets the lighting,
changes how each axis responds, makes the X56's controls press keys, and finds out why Windows can't see it.

![The Live input tab, with a drawing of the throttle beside one of the stick](https://loredous.github.io/openx56/images/live-input.png)

**Documentation:** <https://loredous.github.io/openx56/>

OpenX56 is an independent project. It isn't made or supported by Logitech or Saitek, whose names belong to their owners. Changing axis settings
is experimental and has only been tested on one stick and one throttle, so use it at your own risk.

## Installing and removing

1. Install Microsoft's [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) for x64. OpenX56 needs Windows 11.
2. Download the zip file from the [latest release](https://github.com/loredous/openx56/releases/latest) and extract it to a folder.
3. Start `OpenX56.App.exe`.

There's no installer. OpenX56 adds no driver or service, and doesn't start with Windows. [Getting started](https://loredous.github.io/openx56/getting-started/) shows how to
check a download's signature and how to update.

To remove it, close OpenX56 and delete its folder. Your presets, mapping profiles and axis backups are in `Documents\OpenX56`; delete that
folder too if you don't want them. The lighting color and axis settings are stored in the X56 itself, so they stay as you left them. To
change those, do it in OpenX56 before removing it.

## App

- **[Live input](https://loredous.github.io/openx56/app/live-input/):** see every control as you use it, with the names on the X56 or the ones games show.
- **[Lighting](https://loredous.github.io/openx56/app/lighting/):** set the color of the stick, the throttle or both.
- **[Mapping](https://loredous.github.io/openx56/app/mapping/):** make controls press keys or mouse buttons, with a profile for each Mode switch position. It's off each time
  the app starts.
- **[Axis settings](https://loredous.github.io/openx56/app/axis-settings/) (experimental):** change an axis's deadband, saturation and curve. The old settings are saved first.
- **[Health check](https://loredous.github.io/openx56/app/health-check/):** find out why Windows or a game can't see the X56.

There's also a [command-line tool](https://loredous.github.io/openx56/command-line/). If something doesn't work, see [Troubleshooting](https://loredous.github.io/openx56/troubleshooting/).

A [driver](https://loredous.github.io/openx56/driver/) that maps controls without the app running is planned. It doesn't exist yet.

What we've learned about the hardware, and how sure we are, is in the [hardware notes](https://loredous.github.io/openx56/contributing/hardware-notes/).

## What it sends to the X56

OpenX56 only sends something when you ask it to:

- The Lighting buttons and `openx56 rgb --send` set the color. `openx56 rgb --read` asks for it.
- Choosing an axis and `openx56 config --request` ask for its settings.
- **Apply** and `openx56 config --set ... --send` change an axis's settings.
- `openx56 config --finish` sends one undocumented message.

## Building and testing

You need the .NET 10 SDK.

    dotnet run --project src/OpenX56.App
    dotnet test

The tests don't need an X56. See [Build and test](https://loredous.github.io/openx56/contributing/building/) for more.

`build/publish.ps1` builds the files for a release into `artifacts\OpenX56`.

## Code signing policy

> **SignPath doesn't sign releases yet.** It only accepts projects that already have a release, so we'll apply after the first one.
> Until then, releases have a self-made certificate that Windows doesn't trust.

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

The [code signing policy](CODE_SIGNING.md) says what gets signed, who approves it, and what OpenX56 does with your data: it sends nothing over
the network.

## License and credits

OpenX56 is available under the [MIT License](LICENSE). [Contributing](https://loredous.github.io/openx56/contributing/) says how to help.

The formats of the lighting and axis messages were first documented by the [x56linux](https://github.com/Chryseus/x56linux) project. OpenX56
uses those facts, but none of its code, which has a different license (GPL-3.0). The response tables were worked out from USB recordings of
Logitech's software setting up an X56.
