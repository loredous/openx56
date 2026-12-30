# Health check

The Health check tab finds out why Windows or a game can't see the X56. It only reads information, and changes nothing.

It checks:

- that both halves are connected by USB
- that Windows can use them as game controllers, through the ways that games read them: HID, Raw Input and DirectInput
- that live input arrives
- for other software that sits between Windows and the X56
- whether Windows is waiting to restart

If it finds a problem, it lists what to try, in order. After each step, choose **Check again**.

See [Troubleshooting](../troubleshooting.md) for common problems.
