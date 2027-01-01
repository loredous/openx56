# The OpenX56 driver

The driver is optional. With it, Windows and games see an X56 whose controls are already mapped, instead of the app pressing keys for you.

| | Mapping in the app | With the driver |
|---|---|---|
| Works while OpenX56 is closed | No | Yes |
| Hides a mapped control's own button from games | No | Yes |
| Sends keys to programs running as administrator | Only if OpenX56 is too | Yes |
| Removes the throttle's false presses | No | Most of them |

!!! warning "The driver is new"

    It has only been tested on one X56 so far, so expect some problems. You can [remove it](install.md#remove-the-driver) at any time, and Windows goes back to
    the driver it used before.

It's a *user-mode* driver, which runs outside the Windows kernel. If it fails, it's much less likely to crash the whole PC. It replaces the
driver for the joystick part of the X56 only. Lighting and axis settings use other parts, which it leaves alone.

It uses the profiles you make on the app's [Mapping](../app/mapping.md) tab.

[How to install it](install.md){ .md-button }

## False presses on the throttle

Some X56 throttles now and then report buttons that nobody pressed, or a dial that jumps, usually while the left lever moves. In the
recordings we've made, one byte of a report had been replaced by a copy of the left lever's position.

The driver holds back a change that looks like such a copy until the next report confirms it. A real press can arrive one report late,
but isn't lost. A single false press can still get through if the throttle goes quiet right after it.

[Lofwyr](https://github.com/Lofwyr-ch/x56-throttle-ghosting-fix) worked out and described this fault. The driver has its own fix, written from that description.
