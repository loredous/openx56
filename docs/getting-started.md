# Getting started

## What you need

- Windows 11 on an x64 PC
- An X56 stick, throttle or both

## Install

1. Download `OpenX56-Setup` from the [latest release](https://github.com/loredous/openx56/releases/latest).
2. [Check the download](#check-the-download), then run it.
3. Choose whether to install the [driver](driver/index.md) too. It's optional, and you can add it later by running the installer again.

OpenX56 doesn't start with Windows. The installer includes everything it needs, and downloads nothing.

### Check the download

!!! note "Windows will probably warn you"

    Until [SignPath approves OpenX56](code-signing.md), releases have OpenX56's own certificate, **OpenX56 (self-signed)**. Windows doesn't trust it, so it may
    warn about an unknown publisher. Anyone could make a certificate with the same name, so check the file itself before you continue.

In the folder with the download, run this. The result should match the SHA-256 on the release page:

```powershell
Get-FileHash .\OpenX56-Setup-*.exe
```

Once SignPath signs releases, you can check that a file is genuine another way: right-click it and choose **Properties**, then
**Digital Signatures**. The signer should be **SignPath Foundation**.

The [code signing policy](code-signing.md) explains how releases are signed.

### Without the installer

The release also has a zip file with only the app. It needs Microsoft's
[.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) for x64. Extract it to a folder and start `OpenX56.App.exe`.

### Run it from the source code

You can also [build OpenX56 yourself](contributing/building.md). Your own build won't be signed.

## Update

Download the new installer and run it. If you use the driver, keep it chosen, because the app and driver have to be from the same release.

If you use the zip file, delete the old files first, then extract the new ones.

Your presets, profiles and backups are kept in `Documents\OpenX56`, so updating doesn't touch them. OpenX56 doesn't check for updates itself.

## First steps

1. Close Logitech's X56 software, including its HUD. OpenX56 won't send anything while the Logitech profiler is running, and the HUD can
   stop axis changes from working.
2. Start OpenX56 and move a control. It should respond on the [Live input](app/live-input.md) tab. The X56 only reports changes, so an idle
   one may show nothing at first.
3. If nothing happens, open the [Health check](app/health-check.md) tab.

## Where your files are

Everything is in `Documents\OpenX56`:

| File or folder | What's in it |
|---|---|
| `Presets` | Axis presets you've saved |
| `Profiles` | Mapping profiles |
| `Mode switch.json` | Which profile each Mode switch position uses |
| `Axis backups` | An axis's old settings, saved before each change |

To back up or move your setup, copy the folder.

## Remove OpenX56

1. If you want different lighting or axis settings, change them first. They're stored in the X56 itself, so they stay as you left them.
2. Uninstall OpenX56 in **Settings**, under **Apps**, then **Installed apps**. That removes the driver too. If you used the zip file, delete its folder instead.
3. Delete `Documents\OpenX56` too, if you don't want to keep your presets, profiles and backups.
