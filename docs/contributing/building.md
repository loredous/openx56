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
| `tests/OpenX56.Tests` | Tests, and response tables recorded from real hardware |
| `docs` | These pages |

The mapping rules in `OpenX56.Core.Mapping` don't depend on how keys are sent, so that the planned [driver](../driver/index.md) can use the same
profiles.

## Build a release

```powershell
powershell -ExecutionPolicy Bypass -File build/publish.ps1
```

This puts the release files in `artifacts\OpenX56` and checks their product name and version. It publishes and signs nothing.

`build/sign.ps1` signs a folder of built files with a certificate that it makes for that run, and doesn't add to Windows. GitHub Actions runs it on
every build. SignPath will replace it for releases, as the [code signing policy](../code-signing.md) explains.

### Publish a release

Only maintainers can do this:

1. Change `Version` in `Directory.Build.props`, and merge that into `main`.
2. On GitHub, open **Actions**, then **Release**, and choose **Run workflow** on `main`. It tests, builds and signs OpenX56, then makes a draft
   release with the zip file.
3. Download the zip file from the draft and try it.
4. Add what's changed to the notes, then publish the draft. That also creates the version's tag.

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
