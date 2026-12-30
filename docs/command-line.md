# Command-line tool

The command-line tool, `openx56`, runs the same checks as the app and shows more detail. It's in the same folder as the app. Open a terminal in
that folder and run:

```powershell
.\openx56 doctor
```

The commands below leave out the `.\`. If you're working from the source code, use `dotnet run` instead:

```powershell
dotnet run --project src/OpenX56.Cli -- doctor
```

## Commands that change nothing

| Command | What it does |
|---|---|
| `openx56 doctor` | Checks that Windows can see and read the X56 |
| `openx56 list` | Shows each X56 device with its drivers |
| `openx56 monitor` | Shows live axes and buttons. Press Ctrl+C to stop |
| `openx56 monitor --events` | Prints each change on its own line |
| `openx56 monitor --raw` | Prints each changed report as hex |
| `openx56 rgb --color 00FF00 --dry-run` | Shows the bytes that would set a color, and sends nothing |
| `openx56 config --device stick --axis X --request` | Asks the stick for its X axis settings and shows them |

Add `--device stick` or `--device throttle` to `monitor` to show one half, and `--seconds 10` to stop after 10 seconds.

## Commands that change the X56

Close Logitech's software first.

Set the stick's color to green:

```powershell
openx56 rgb --color 00FF00 --device stick --send
```

Change an axis. `--set` needs all six values, and `center` must be the one that's stored now, so run `--request` first. Values run
from 0 to 1000.

```powershell
openx56 config --device throttle --axis Dial --set xsat=1000,ysat=1000,deadband=100,curvature=500,profile=S,center=0 --send
```

Use `--dry-run` instead of `--send` to see what would be sent. With `--send`, OpenX56 saves the old settings, makes the change, reads it back
and prints the command that would undo it.

| Half | Axes you can change |
|---|---|
| Stick | `X`, `Y`, `Rz` (twist) |
| Throttle | `X` and `Y` (levers), `Z` and `Rz` (handle rotaries), `Dial` (RTY3), `Slider` (RTY4) |

`openx56 config --finish` sends an undocumented message that had no visible effect in our tests. You don't need it.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | OK |
| 1 | A problem was found |
| 2 | The command isn't valid |
