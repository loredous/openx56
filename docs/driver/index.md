# The OpenX56 driver

!!! info "Not available yet"

    The driver is still being designed, so releases don't include it. This page describes what it's meant to do, which may change.
    [Mapping in the app](../app/mapping.md) works today and needs no driver.

The driver would let Windows and games see an X56 whose controls are already mapped, instead of the app pressing keys for you.

| | Mapping in the app | With the driver (planned) |
|---|---|---|
| Works while OpenX56 is closed | No | Yes |
| Hides the X56's own button from the game | No | Yes |
| Sends keys to programs running as administrator | Only if OpenX56 is too | Yes |
| Needs a driver installed | No | Yes |

It's planned as a *user-mode* driver, which runs outside the Windows kernel. If it fails, it's much less likely to crash the whole PC. It
would replace the driver for the joystick part of the X56 only, so lighting and axis settings should keep working.

Profiles you make in the app are meant to work with the driver too.

[How to install it](install.md){ .md-button }
