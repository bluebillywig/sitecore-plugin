# Development

> **Alpha, without any guarantee.** Never tried in a real Sitecore. Do not use it on a production site. See the [README](../README.md).

## Build

```sh
./build.sh
```

This runs the tests, compiles the module and writes the install package to `artifacts/`. You need the .NET SDK 8 or later, Python 3 and PyYAML. It works on Linux, macOS and Windows (Git Bash), without Sitecore.

NuGet gets Sitecore's assemblies from `nuget.sitecore.com`, which downloads from `artifacts.sitecore.com`. They are only used to compile and are never shipped.

The oldest supported version is the default. Check another one with:

```sh
./build.sh -p:SitecoreVersion=10.4.1
```

NuGet warns that `Newtonsoft.Json` 11.0.2 has a known vulnerability. The module compiles against that version so that it runs on Sitecore 10.0, and does not ship it.

## Folders

| Folder | Contents |
| --- | --- |
| `src/BlueBillywig.Sitecore.Core` | API client, stored value and player HTML, without Sitecore |
| `src/BlueBillywig.Sitecore` | Field, dialog, commands, pipeline processor, configuration and browser files. The folders below it are those of the website. |
| `items` | The Sitecore items, in Sitecore Content Serialization format |
| `build/package.py` | Writes the install package from the DLLs, files and items |
| `tests` | Tests |

## Tests

| Tests | Run | Cover |
| --- | --- | --- |
| Unit tests | `dotnet test tests/BlueBillywig.Sitecore.Core.Tests` | Core, with a fake API |
| Browser tests | `cd tests/browser && npm install && npx playwright install chromium && npm test` | `picker.js` and `bb-video.js`, with made-up answers |

`build.sh` does not run the browser tests. Nothing tests the code in `src/BlueBillywig.Sitecore` itself: it needs a running Sitecore. Use [What to check first](install.md#what-to-check-first) for that.

Use a development publication for tests with a real API, never a customer's.

## Change something

- **An item:** edit the YAML. Give a new item a new, fixed ID. `package.py` needs a line in `TEMPLATE_NAMES` for a Sitecore template that it does not know yet.
- **A visitor text:** change all files in `Localization/Visitor`. A test checks that every language has every text.
- **A setting:** add it to `BlueBillywig.config`, `BlueBillywigSettings`, `BlueBillywigContext.ReadSettings` and the table in `docs/install.md`.
- **The stored value:** existing content must stay readable. Give a new option a default for values without it.

## Release

1. Set the version in `Directory.Build.props`. Browsers get new scripts and styles because the version number is in their address. That is the number without `-alpha.1`, so raise the number itself when a script or style changes after people installed it.
   Keep `-alpha` in it until the module has passed [What to check first](install.md#what-to-check-first).
2. Update `CHANGELOG.md`.
3. Run `./build.sh` for the oldest and newest supported Sitecore, and run the browser tests.
4. Install the package on a test Sitecore and go through [What to check first](install.md#what-to-check-first).
5. Build with the default Sitecore version, tag the commit, and publish the zip from `artifacts/`.
