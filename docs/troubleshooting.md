# Troubleshooting

Start with the [Health check](app/health-check.md) tab, or run `openx56 doctor`.

## The X56 isn't in Game Controllers

1. Restart Windows.
2. Unplug both halves, plug them straight into the PC instead of a hub, and check again.
3. Follow the steps that the health check lists.

On the first PC we looked at, the X56 came back after a Windows update, replugging, removing two of Logitech's driver packages and another
restart. We don't know which of those fixed it, so start with the simplest.

## Live input shows nothing

The X56 only reports changes, so move a control. If the tab says the half wasn't found, check its cable.

## OpenX56 won't change the lighting or an axis

- Close the Logitech profiler. OpenX56 won't send anything while it's running.
- If an axis change fails with "Access is denied", close Logitech's HUD (`HUD.exe`) too.

## An axis change stopped partway

OpenX56 tells you if this happens. Choose **Read again**, check the settings and **Apply** them again. Then move the control through its whole
travel to check it, because the curve itself can't be read back.

## A mapped key does nothing

Check these in order:

1. **Send keys** is on. It's off each time OpenX56 starts.
2. The game's window is in front. Mapping pauses while OpenX56's is.
3. The [Mode switch](app/mapping.md#use-the-mode-switch-to-change-profiles) is at the position whose profile you set up.
4. The game isn't running as administrator. If it is, OpenX56 must be too, unless you use the driver.
5. The key works in Notepad. If it does, the game may be ignoring simulated keys.

## A control does two things in a game

Without the [driver](driver/index.md), the game sees both the mapped key and the X56's own button. Clear the button's binding in the game.

## The throttle presses buttons by itself

If it happens while you move the levers, the [driver](driver/index.md#false-presses-on-the-throttle) removes most of these false presses.

## A key is stuck

Press that key on your keyboard. This can happen if OpenX56 was ended from Task Manager.
