# Install the unsigned driver

!!! danger "Draft: don't follow these steps yet"

    The driver isn't available yet, and these steps haven't been tested. `openx56.inf` is a placeholder name. We'll test the steps on a clean copy
    of Windows 11 with the first test version, then update this page.

Windows normally only installs drivers signed by a publisher it trusts. Test versions of the
driver won't have a signature that Windows trusts, so you have to turn that check off for one restart. You don't need any of this to use the app.

## Before you start

- **Only do this for testing**, preferably on a spare PC or a virtual machine. An unsigned driver has no proof of who made it.
- **Only use a driver from the [OpenX56 releases page](https://github.com/loredous/openx56/releases)**, or one you built yourself.
- **Have your BitLocker recovery key ready.** Windows may ask for it when you change how it starts. You can find it in your Microsoft account.
- Create a restore point, and keep a keyboard and mouse connected that don't depend on the X56.
- Close OpenX56, Logitech's software and any games.

## Turn off the signature check for one restart

1. Open **Settings**, then **System**, then **Recovery**.
2. Next to **Advanced startup**, choose **Restart now**.
3. Choose **Troubleshoot**, **Advanced options**, **Startup Settings**, then **Restart**.
4. Press ++7++ for **Disable driver signature enforcement**.

The check comes back by itself the next time Windows restarts.

!!! note "You shouldn't need test mode"

    Some guides use `bcdedit /set testsigning on` instead. That leaves the check weakened until you turn it off again, and Secure Boot has to be
    off. We plan to avoid it.

## Install the driver

1. Extract the driver's zip file.
2. Right-click **Start** and choose **Terminal (Admin)**.
3. Go to the extracted folder and run:

    ```powershell
    pnputil /add-driver .\openx56.inf /install
    ```

4. If Windows says it can't verify the publisher, check that the file came from OpenX56 before you choose to install it.
5. Unplug the X56 and plug it back in.

Then open [Live input](../app/live-input.md) and check that every control still works.

We still have to confirm that the driver keeps working after the next restart, when the signature check is back on.

## Remove the driver

1. In **Terminal (Admin)**, list the installed drivers:

    ```powershell
    pnputil /enum-drivers
    ```

2. Find the entry whose original name is `openx56.inf`, and note its published name, such as `oem42.inf`.
3. Remove it, using **your** published name. Removing the wrong one can stop other hardware from working.

    ```powershell
    pnputil /delete-driver oem42.inf /uninstall
    ```

4. Restart Windows. It should go back to the driver that the X56 used before.

## If something goes wrong

- **The X56 stops working:** remove the driver as above, then replug the X56.
- **Windows doesn't start properly:** use System Restore from the same **Troubleshoot** menu, or start in Safe Mode and remove the driver there.
- **Windows refuses to install it:** the signature check is probably back on, because it only stays off for one restart.

Please [report problems](../contributing/index.md#report-a-problem) with what `openx56 list` prints.
