# Contributing

You can help without writing code. OpenX56 has only been tested on one stick and one throttle, so reports from other X56 owners are especially
useful.

## Report a problem

[Open an issue on GitHub](https://github.com/loredous/openx56/issues) and include:

- what you did, what you expected and what happened
- your OpenX56 and Windows versions
- whether Logitech's software is installed or running
- what `openx56 doctor` prints

Issues are public. Read the output first, and take out anything you don't want to share.

It also helps to hear what works, such as a game that accepts mapped keys or a different hardware revision.

## Change the code

1. For anything big, open an issue first so we can agree on the approach.
2. Fork the repository and make a branch.
3. [Build and test](building.md) your change.
4. Open a pull request that says what changed and how you tested it, including the hardware revision if it affects the X56.

A maintainer reviews every change before it's merged.

### Sending data to the X56

A wrong message could leave the hardware with settings that are hard to undo. So:

- Send nothing unless the user asks for it.
- Explain where the message format comes from.
- Read and save the old settings before changing them, and check the result.
- Offer a dry run that shows the bytes.
- Write down what you confirmed, on which revision, in the [hardware notes](hardware-notes.md). Say what's only a guess.

### Licensing

OpenX56 uses the [MIT License](https://github.com/loredous/openx56/blob/main/LICENSE). Only contribute work that you may license that way.

Don't copy code from Logitech's software, or from projects under other licenses such as x56linux, which uses the GPL. Facts about how the
hardware behaves are fine, as long as you say where they come from.

## Improve these pages

Every page is a Markdown file in the `docs` folder. See [how to build the site](building.md#the-documentation).
