# How it works

> **Alpha, without any guarantee.** Never tried in a real Sitecore. Do not use it on a production site. See the [README](../README.md).

## Overview

```mermaid
flowchart LR
  editor[Editor] --> dialog[Picker dialog] --> ashx[Picker.ashx] --> library[VideoLibrary]
  dialog --> field[(Field: JSON)]
  field --> pipeline[renderField processor] --> renderer[PlayerRenderer] --> page[Page HTML]
  renderer --> library --> client[SapiClient] --> sapi[(Blue Billywig API)]
  page --> script[bb-video.js] --> player[Blue Billywig player]
```

| Part | Where | What it does |
| --- | --- | --- |
| `VideoValue` | Core | Reads, checks and writes the stored value |
| `PlayerRenderer` | Core | Makes all HTML: player, consent message, transcript, chapters, structured data |
| `VideoLibrary`, `ClipInfo` | Core | Searches the publication and reads the details of a video |
| `SapiClient`, `RpcToken` | Core | The only code that calls the Blue Billywig API. Only reads. |
| `VisitorText` | Core | Texts for visitors, one JSON file per language |
| `Fields/Video` | Sitecore | The field in the Content Editor |
| `Dialogs/VideoPicker`, `Picker.xml`, `picker.js` | Sitecore | The dialog |
| `Dialogs/PickerHandler`, `Picker.ashx` | Sitecore | Gives the dialog its lists and thumbnails |
| `Commands/EditVideo` | Sitecore | The Experience Editor buttons |
| `Pipelines/RenderVideoField` | Sitecore | Replaces the stored value by the player wherever the field is rendered |
| `Configuration/BlueBillywigContext` | Sitecore | Reads the settings and holds the services |
| `bb-video.js`, `bb-video.css` | Browser | Lazy loading, consent and chapters |

Core knows nothing of Sitecore. That is why its tests run anywhere.

## What is stored

The field holds JSON, in the format that the Blue Billywig package for Umbraco also uses:

```json
{"type":"clip","id":123,"playout":"default","showTranscript":true,"showChapters":false,"lazyLoad":true}
```

| Key | For | Value |
| --- | --- | --- |
| `type` | all | `clip`, `channel` or `shorts` |
| `id` | all | The ID in Blue Billywig |
| `playout` | clip | Left out for the site default |
| `showTranscript`, `showChapters` | clip | `true` or `false` |
| `lazyLoad` | clip, channel | `true` or `false` |
| `height` | channel, shorts | A number with `px`, `vh`, `em`, `rem` or `%` |
| `fullscreen` | shorts | `true` uses the full width |

The value is checked every time it is read. An unknown type or ID gives no player. An option that is not valid gets its default.

## API calls

All calls are `GET` requests to `https://<publication>.bbvms.com` with an `rpctoken` header.

| Call | For | Kept in memory |
| --- | --- | --- |
| `/sapi/mediaclip`, `/sapi/channel`, `/sapi/shorts` | Search | No |
| The same with `/<id>` | Details | `CacheSeconds` |
| `/sapi/subtitle/<id>/contents` | Transcript from a subtitle | `CacheSeconds` |
| `/sapi/playout/`, `/sapi/publication` | Playouts, address of images | 1 hour |

Thumbnails come from the publication's image host, without the token.

## Decisions

**HTML caching.** Sitecore can keep a rendering's HTML and show it to every visitor. So the HTML never depends on the visitor. The browser checks consent, and each player brings its own script and style tags. The script may run more than once.

**No Blue Billywig .NET SDK.** `BlueBillywig.Sapi` needs .NET 8. Sitecore 10 runs on .NET Framework 4.8 and cannot load it. The module has a small client of its own. A test compares its token with the SDK's, so the two cannot drift apart. A .NET Standard 2.0 build of the SDK could replace the client, if its dependencies do not clash with Sitecore's.

**Nothing extra in `bin`.** The package adds two DLLs. `Newtonsoft.Json` is Sitecore's own copy.

**Thumbnails go through Sitecore.** Sitecore's content security policy for its own screens blocks images from other hosts.

## Security

- The API secret stays on the server. The dialog never gets it.
- `Picker.ashx` answers only signed-in Sitecore users, and only reads.
- The API address must be `https` on one of Blue Billywig's own domains. Redirects are not followed, so the token cannot go to another host.
- `bb-video.js` loads scripts from those domains only, whatever the page says.
- Everything from Blue Billywig is shown as text. A title or transcript cannot add markup to the site.
- Title, poster, transcript and chapters are shown only for a published video without a content protection policy.
- SVG thumbnails are refused, because they can contain scripts.

## Sitecore items

| Database | Path | Contents |
| --- | --- | --- |
| core | `/sitecore/system/Field types/Blue Billywig` | The field type, its menu and its Experience Editor buttons |
| master | `/sitecore/templates/Blue Billywig` | The data source template |
| master | `/sitecore/layout/Renderings/Blue Billywig` | The view rendering |

The IDs are fixed. Never change them: customers' content points to them.

## Limits

- The player box has a 16:9 shape. A portrait video gets black bars.
- The dialog and the field are in English only.
- The visitor texts other than English were not checked by native speakers.
- Every call to Blue Billywig makes the page wait. That is why details are kept in memory and why a failure is remembered.
- Each content delivery server keeps its own copy in memory.

## What is still unproven

No version has run in a real Sitecore or called a real publication. These parts rest on public examples and documentation, and are the first suspects when something does not work:

| Part | What could be wrong |
| --- | --- |
| Experience Editor buttons | The arguments of Sitecore's `scSetHtmlValue`, and saving an emptied field |
| Dialog | Whether Sitecore finds `Picker.xml` by its place, and passes the hidden field back |
| `Picker.ashx` | Whether Sitecore knows the signed-in user on that address, in particular with Identity Server |
| `BlueBillywig.Local.config.example` | The `$(env:...)` notation |
| Icons | The names `movie_clapper_open.png` and `delete.png` in Sitecore's Office icon set |
| Package | Installing it. Sitecore's own reader can read it, but no items were created from it. |
| `sitecore.json` | Pushing the items with the Sitecore CLI. The package does not depend on it. |
