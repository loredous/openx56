# Build and test

You need Windows 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Any editor works.

```powershell
git clone https://github.com/loredous/openx56.git
cd openx56
dotnet run --project src/OpenX56.App
```

## Test

```powershell
dotnet test
```

The tests don't need an X56, and send nothing to one. Warnings count as errors, so the build fails on them.

## Where things are

| Folder | What's in it |
|---|---|
| `src/OpenX56.Core` | Reading input, sending settings, mapping and diagnostics |
| `src/OpenX56.App` | The Windows app |
| `src/OpenX56.Cli` | The command-line tool |
| `src/OpenX56.Driver` | The driver, in C++ |
| `build` | Scripts that build, sign and package everything |
| `tests/OpenX56.Tests` | Tests, and response tables recorded from real hardware |
| `tests/OpenX56.Driver.Tests` | Tests for the driver |
| `docs` | These pages |

The mapping rules in `OpenX56.Core.Mapping` don't depend on how keys are sent. The [driver](../driver/index.md) follows the same rules and uses the same
profiles. `Mapper.cpp` has its own copy of where each control is, and the tests check that it matches the app's.

## Build the driver

You need Visual Studio's C++ tools. The driver kit is about 330 MB, comes from Microsoft under its own license terms, and is only unpacked to a
folder:

```powershell
powershell -ExecutionPolicy Bypass -File build/get-driver-kit.ps1 -Kit C:\openx56-kit
powershell -ExecutionPolicy Bypass -File build/driver.ps1 -Kit C:\openx56-kit
```

This puts the driver in `artifacts\driver`, with the scripts that install and remove it. It installs nothing. It also builds a test driver with a pretend
X56 and `PretendX56.exe`, which checks that driver from outside. Use those in a virtual machine.

`build/test-driver.ps1` tests the driver's mapping without the kit, and without installing anything.

## Build the installer

You also need [Inno Setup](https://jrsoftware.org/isinfo.php) 6.4 or later. Build the driver first, then run:

```powershell
powershell -ExecutionPolicy Bypass -File build/publish.ps1
powershell -ExecutionPolicy Bypass -File build/sign.ps1 -Folder artifacts/setup-files
powershell -ExecutionPolicy Bypass -File build/installer.ps1
```

The installer is in `artifacts\release`. Your own builds are version 0.0.0, and each script signs with a certificate that it makes for that run.

## Publish a release

Only maintainers can do this:

1. On GitHub, open **Releases** and choose **Draft a new release**.
2. Enter a new tag that starts with `v`, such as `v0.2.0`, on `main`. OpenX56 takes its version from the tag.
3. Write what's changed, then choose **Publish release**.

GitHub Actions then tests, builds and signs that version, and attaches the installer and the zip file. Until that's done, the release is marked
as a pre-release, so nobody is offered an empty one as the latest. If something fails, it stays that way: fix the cause, then open **Actions**
and choose **Re-run failed jobs**. To try the files before everyone gets them, choose **Set as a pre-release** yourself, and clear it when you're happy.

The repository can't use GitHub's *immutable releases*, because the files are added after publishing.

### The signing certificate

Releases are signed with a certificate from two repository secrets, `SIGNING_CERTIFICATE` and `SIGNING_PASSWORD`. To make one:

```powershell
powershell -ExecutionPolicy Bypass -File build/new-certificate.ps1 -Path $HOME\openx56-signing.pfx
```

It copies the first secret to the clipboard and says where to paste it. Pull requests never get these secrets, so their builds are signed with a
certificate made for that run. SignPath will replace this for releases, as the [code signing policy](../code-signing.md) explains.

## The documentation

The site is built with [Zensical](https://zensical.org), which needs Python 3.11 or later:

```powershell
python -m venv .venv
.venv\Scripts\activate
pip install -r requirements-docs.txt
zensical serve
```

Open <http://localhost:8000> to see the pages update as you edit them. Before you open a pull request, check for broken links:

```powershell
zensical build --clean --strict
```

The menu is in `zensical.toml`, so add new pages there. GitHub Actions publishes the site when a change reaches `main`.

When you write, use short sentences and the same names as the app. Say what has been tested and what hasn't.
