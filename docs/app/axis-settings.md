# Axis settings

The Axis settings tab changes how the stick, twist, levers and rotaries respond. The settings are stored in the X56, so they work without
OpenX56 and stay after unplugging.

![The Axis settings tab, with a graph of the axis's curve beside its settings](../images/axis-settings.png)

!!! warning "Experimental"

    This has only been tested on one stick and one throttle. Close Logitech's profiler and HUD first, and don't unplug the X56 during a change.

## Change an axis

1. Choose an axis. OpenX56 reads its settings from the X56.
2. Choose a preset, or change the settings. The solid curve shows the new settings, and the dashed one shows what's stored now.
3. Choose **Apply**. This can take several seconds.
4. Move the control and check it against the graph. The level line shows the position that the X56 is reporting.

Nothing changes until you choose **Apply**. Axes with changes that you haven't applied are highlighted in the list.

## What the settings do

| Setting | What it does |
|---|---|
| Profile | **Centered (S)** moves both ways from the middle, like a stick. **One-way (J)** runs from one end to the other, like a throttle |
| Deadband | The part of the travel where the reported position stays the same: in the middle for Centered, and at the start for One-way |
| Input saturation (X) | How far the control moves before it reports its highest position |
| Output saturation (Y) | The furthest position the axis can report |
| Curvature | 50 is a straight line. Higher is gentler at first, and lower is quicker |

You can't feel a deadband. The control moves as before, and only the position it reports changes.

The stored center is part of the calibration, so OpenX56 doesn't change it.

## Presets

Choose a preset to fill in the settings, then **Apply** it. To save your own, enter a name under **Save these settings as a preset named** and
choose **Save**. You can use a preset on any axis. To delete one, delete its file from `Documents\OpenX56\Presets`.

## Go back to the old settings

OpenX56 saves an axis's old settings in `Documents\OpenX56\Axis backups` before each change. To put them back, open the newest file for that
axis, enter its values in the app and choose **Apply**. The file counts to 1000 where the app shows
percentages, so `150` is 15%. Its `Profile` is 0 for Centered and 1 for One-way.

## Locked throttle levers

While the levers are locked together, both use the **left** lever's settings. If you fly with them locked, set the deadband on the left one.

## Mini-sticks

You can see the mini-sticks here but not change them, because the X56 isn't known to store settings for them. Logitech's Windows driver has a
deadzone for them instead. To change it, choose **Open Game Controllers**, then the stick or throttle, then **Properties**.
