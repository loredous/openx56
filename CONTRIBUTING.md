# Contributing

Bug reports from other X56 owners are especially useful, because OpenX56 has only been tested on one stick and one throttle. Please include
your Windows version and what `doctor` prints. Read it first, and take out anything you don't want to share.

To build and test, install the .NET 10 SDK on Windows and run `dotnet test`. The tests don't need an X56, and send nothing to one.

For code changes:

- Say how you tested them, and on which hardware revision if they affect the X56.
- Be careful with anything that sends data to the X56. Explain where the format comes from, and make sure nothing is sent unless the user asks.
- Only contribute work that you may license under the [MIT License](LICENSE). Don't copy code from Logitech's software, or from projects
  under other licenses, such as x56linux (GPL). Facts about how the hardware behaves are fine; say where they come from.
- A maintainer reviews every change before it's merged.
