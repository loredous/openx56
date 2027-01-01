# Install the driver

You need Windows 11 on an x64 PC, and both halves of the X56. You don't need the driver to use the app.

## Before you start

- Close Logitech's X56 software, any games, and other programs that use the X56, such as VR overlays.
- Plug in both halves of the X56.
- Keep a normal keyboard and mouse connected.

You don't have to remove Logitech's driver. Its joystick part isn't used while OpenX56's driver is installed, so the profiler's button mapping
probably won't work.

## Install it

1. Run the [OpenX56 installer](../getting-started.md#install), even if you already have OpenX56.
2. Choose **Install the OpenX56 driver**.
3. Restart Windows if it asks you to.
4. Open OpenX56 and check every control on the [Live input](../app/live-input.md) tab. The [Health check](../app/health-check.md) tab should find both halves in Game
   Controllers.

If a program is using the X56 during an update, the installer leaves the old driver in place and tells you which program to close. Then run the
installer again.

If the driver doesn't start properly, the installer removes it again and tells you why.

!!! note "What happens with the certificate"

    Windows only installs drivers from publishers it trusts, and it doesn't know OpenX56's [own certificate](../code-signing.md). The installer trusts that certificate
    while it installs the driver, then removes that trust again. You don't have to turn off any protection, and Secure Boot can stay on.

## Remove the driver

To remove the driver and keep the app:

1. Right-click **Start** and choose **Terminal (Admin)**.
2. Run:

    ```powershell
    powershell -ExecutionPolicy Bypass -File "C:\Program Files\OpenX56\driver\uninstall.ps1"
    ```

It tells you which driver the X56 uses now, or that Windows has to restart first. Uninstalling OpenX56 removes the driver too.

## If something goes wrong

- **A half is missing from Game Controllers:** restart Windows, then run the health check. If it's still missing, remove the driver.
- **The X56 stops working:** remove the driver, then replug the X56.
- **The app says the driver is a different version:** run the latest installer again with the driver chosen.

Please [report problems](../contributing/index.md#report-a-problem) with what `openx56 list` prints.
