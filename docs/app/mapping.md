# Mapping controls to keys

The Mapping tab makes the X56's buttons, hats and switches press keys or mouse buttons. It works without a driver, and nothing is sent to the
X56. The optional [OpenX56 driver](../driver/index.md) does the same job better.

![The Mapping tab, with the trigger set to press Space](../images/mapping.png)

## Map a control

1. Press the control on the X56, click it on the [Live input](live-input.md) picture, or choose it from the list.
2. Choose **Press a key to map**, then press the key. For a combination, hold the keys together, such as Ctrl and F.
3. Turn on **Send keys** and switch to your game.

Changes are saved as you make them. To remove a mapping, choose **Clear**.

For mouse buttons, and keys that can't be captured such as the number pad's Enter, use the **Or choose a key or mouse button** list.

!!! note "Mapping is off each time OpenX56 starts"

    Turn on **Send keys** when you want it. Mapping stops when you close OpenX56, and pauses while OpenX56's own window is in front.

    With the driver, it keeps working after you close OpenX56, until you turn it off or restart Windows.

## Hold or tap

A key is normally held for as long as the control is on, and repeats as it would on a keyboard. For a switch that stays on, choose
**Tap once instead of holding**, which presses the key once, briefly.

Switches that are already on when the X56 connects do nothing until you use them.

## Use the Mode switch to change profiles

Each Mode switch position, M1, M2 and S1, uses one profile. Turning the switch changes to that profile. All three start with the same one.

To give a position its own profile:

1. Turn the switch to that position, or choose it in the Mapping tab.
2. Enter a name under **New profile named** and choose **Create**, or choose an existing profile.
3. Map the controls you want.

If positions share a profile, a change in one applies to the others, and the tab tells you. A key that's held when the profile changes is
let go. Until the throttle has reported where the switch is, M1's profile applies.

## Things to know

- **The X56's own buttons:** without the driver, the game still sees them too. If a control does two things, clear its binding in the game.
  With the driver, games see only the key.
- **Programs running as administrator** don't receive the keys unless you use the driver, or OpenX56 runs as administrator too. Windows gives
  no warning.
- **Anti-cheat:** some online games don't allow mapped keys. Check the game's rules first.
- **Key names** are the ones on a US keyboard. Pause can't be mapped.
- **Long combinations:** the driver can press up to 8 keys for a control.
- **Stuck keys:** without the driver, OpenX56 lets go of everything when it closes or the X56 is unplugged. If you end it from Task Manager, a key can stay
  down. Press that key on your keyboard to clear it.

Mapping hasn't been tested in a game yet. [Tell us](../contributing/index.md) how it goes.
