# Blue Billywig for Sitecore (alpha)

Choose videos, channels and Shorts from a Blue Billywig publication in Sitecore XM or XP 10, and show them with the Blue Billywig player.

> [!WARNING]
> **Alpha software, without any guarantee.** This module has never run in a real Sitecore and has never been used with a real publication. Do not use it on a production site. It may not work, it may change without notice, and later versions may not read what this one stores. There is no support and no promise of updates. It comes "as is", without warranty of any kind; see the [license](LICENSE).

What is known: it compiles against Sitecore 10.0.0, 10.2.0, 10.4.1 and 10.5.1, its unit and browser tests pass with made-up data, and Sitecore's own package reader can read the package. The field, the dialog and the Experience Editor buttons still have to be tried in a running Sitecore. See [What to check first](docs/install.md#what-to-check-first) and [What is still unproven](docs/architecture.md#what-is-still-unproven).

## What it does

- A **Blue Billywig Video** field type. Editors search the publication in a dialog, in the Content Editor and in the Experience Editor.
- The player wherever the field is rendered: Razor, SXA rendering variants, web forms.
- A ready-made **Blue Billywig Video** rendering and data source template with a caption.
- Per video: playout, transcript, chapters, and loading only when the player comes into view.
- A consent message that keeps everything from Blue Billywig off the page until the visitor agrees.
- Texts for visitors in English, Danish, Dutch, Finnish, French, German, Norwegian and Swedish.

Not in this version: uploading and editing videos, folders, protected videos, a video sitemap, analytics, a button in the rich text editor, and headless sites (JSS).

## Documentation

- [Install and configure](docs/install.md): installation, settings, consent, problems and removal.
- [For editors](docs/editors.md): choose a video and set how it plays.
- [How it works](docs/architecture.md): the parts, what is stored, security, and what is still unproven.
- [Development](docs/development.md): build, test and release.
- [Changelog](CHANGELOG.md)

## Quick start

1. Install the package `BlueBillywig.Sitecore-<version>.zip` in Sitecore.
2. Set your publication and API key in `App_Config/Include/BlueBillywig/BlueBillywig.Local.config`.
3. Add a field of type **Blue Billywig Video** to a template, and render it: `@Html.Sitecore().Field("Video")`.

[Install and configure](docs/install.md) has the details. To build the package yourself, run `./build.sh`; see [Development](docs/development.md).

## License

[MIT](LICENSE), without warranty of any kind.

Sitecore is a trademark of Sitecore. This module is not made, tested or endorsed by Sitecore.
