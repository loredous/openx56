# Getting started

## What you need

- Windows 11
- An X56 stick, throttle or both
- Microsoft's [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) for x64

## Install

1. Download the zip file from the [latest release](https://github.com/loredous/openx56/releases/latest).
2. Extract it to a folder of your choice, such as `OpenX56` in your user folder.
3. Start `OpenX56.App.exe` from that folder.

There's no installer. The app adds no driver or service, and doesn't start with Windows.

### Check the signature

!!! note "The first releases aren't signed by SignPath"

    Until [SignPath approves OpenX56](code-signing.md), the signer is **OpenX56 (self-signed)**. Windows doesn't trust that certificate and may warn
    about an unknown publisher. Anyone could make a certificate with the same name, so check the zip file instead. This command's result
    should match the SHA-256 on the release page:

    ```powershell
    Get-FileHash .\OpenX56-0.1.0.zip
    ```

Once SignPath signs releases, you can check that a file is genuine:

1. Right-click `OpenX56.App.exe` and choose **Properties**, then **Digital Signatures**.
2. The signer should be **SignPath Foundation**. Select it and choose **Details**, which should say that the signature is OK.

If the tab is missing or the signer is different, don't run the file. Download it again from the release page.

Windows can still show a SmartScreen warning for a new release that few people have downloaded. Check the signature before you continue.

The [code signing policy](code-signing.md) explains how releases are signed.

### Run it from the source code

You can also [build OpenX56 yourself](contributing/building.md). Your own build won't be signed.

## Update

1. Close OpenX56.
2. Delete the files in its folder, then extract the new release there.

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
2. Close OpenX56 and delete its folder.
3. Delete `Documents\OpenX56` too, if you don't want to keep your presets, profiles and backups.
