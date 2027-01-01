# OpenX56

OpenX56 is a free, open-source replacement for the abandoned Windows utilities for the Saitek and Logitech X56 HOTAS. It shows what your
stick and throttle are doing, sets their lighting, changes how each axis responds, and makes their controls press keys.

![The Live input tab, with a drawing of the throttle beside one of the stick](images/live-input.png)

[Download OpenX56](https://github.com/loredous/openx56/releases/latest){ .md-button .md-button--primary }
[Get started](getting-started.md){ .md-button }

OpenX56 is free and sends nothing over the network. See [how releases are signed](#code-signing-policy).

## What it does

| | |
|---|---|
| [Live input](app/live-input.md) | See every button, hat, switch and axis as you use it, with the names on the X56 or the ones games show |
| [Lighting](app/lighting.md) | Set the color of the stick, the throttle or both |
| [Mapping](app/mapping.md) | Make controls press keys or mouse buttons, with a profile for each Mode switch position |
| [Axis settings](app/axis-settings.md) | Change an axis's deadband, saturation and curve |
| [Health check](app/health-check.md) | Find out why Windows or a game can't see the X56 |

There's also a [command-line tool](command-line.md), and an optional [driver](driver/index.md) that maps
controls without the app running and removes most of the throttle's false presses.

!!! warning "Early software"

    OpenX56 has only been tested on one stick (revision 0014) and one throttle (revision 0015). Changing axis settings is experimental.
    Use it at your own risk.

## Where to start

- [Install OpenX56](getting-started.md)
- [Fix a problem](troubleshooting.md)
- [Contribute](contributing/index.md)

## Code signing policy

!!! note "SignPath doesn't sign releases yet"

    It only accepts projects that already have a release, so we'll apply after the first one. Until then, releases have
    OpenX56's own certificate, which Windows doesn't trust.

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

The [code signing policy](code-signing.md) says what gets signed, who approves it, and what OpenX56 does with your data.

OpenX56 is an independent project. It isn't made or supported by Logitech or Saitek, whose names belong to their owners.
