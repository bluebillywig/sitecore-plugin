# Install and configure

> **Alpha, without any guarantee.** Never tried in a real Sitecore. Do not use it on a production site. See the [README](../README.md).

You need Sitecore XM or XP 10.0 or later on .NET Framework 4.8 or 4.8.1, and a Blue Billywig API key. A key that can only read is enough.

## Install

1. In Sitecore, open **Control Panel > Install a package** and install `BlueBillywig.Sitecore-<version>.zip`. Sitecore restarts, because the package adds DLLs.
2. In `App_Config/Include/BlueBillywig`, copy `BlueBillywig.Local.config.example` to `BlueBillywig.Local.config` and fill in your publication, API key ID and secret.
3. Publish `/sitecore/templates/Blue Billywig` and `/sitecore/layout/Renderings/Blue Billywig` with their subitems.
4. With separate content delivery servers, copy these to each of them: the two `BlueBillywig.*.dll` files in `bin`, `App_Config/Include/BlueBillywig`, `Views/BlueBillywig` and `sitecore modules/Web/BlueBillywig`. Do not copy `sitecore modules/Shell/BlueBillywig`: only editors need it.

The servers must be able to reach `https://<publication>.bbvms.com`.

The example file reads the secret from the environment variable `BLUEBILLYWIG_API_SECRET` with `$(env:...)`. If your Sitecore does not replace that text, use the way your installation already handles secrets. Do not commit a secret to source control.

Do not edit `BlueBillywig.config`. An update overwrites it.

## Settings

| Setting | Default | Meaning |
| --- | --- | --- |
| `BlueBillywig.Publication` | | `demo` for `demo.bbvms.com` |
| `BlueBillywig.BaseUrl` | | Only for a publication that is not on `bbvms.com` |
| `BlueBillywig.ApiId`, `BlueBillywig.ApiSecret` | | The API key. Without it the player still works, but the picker, posters, transcripts and chapters do not. |
| `BlueBillywig.DefaultPlayout` | `default` | Used when an editor does not choose a playout |
| `BlueBillywig.EmbedType` | `javascript` | `javascript` or `iframe` |
| `BlueBillywig.RequireConsent` | `false` | `true` asks the visitor first |
| `BlueBillywig.ConsentMessage` | | Replaces the built-in message, in every language |
| `BlueBillywig.CacheSeconds` | `300` | How long video details are kept in memory, 1 to 86400 |
| `BlueBillywig.TimeoutSeconds` | `5` | How long to wait for one answer from Blue Billywig, 1 to 60 |

## Use it on a page

**The ready-made rendering.** Add `Blue Billywig Video` to the allowed controls of a placeholder. Its data source is an item of the template `Blue Billywig Video`.

**Your own template.** Add a field of type `Blue Billywig Video` and render it like any other field:

```cshtml
@Html.Sitecore().Field("Video")
```

## Consent

With `RequireConsent` on, a visitor sees a message and a button instead of the player. Nothing is loaded from Blue Billywig before the visitor agrees, not even the poster. The transcript and chapters do show, because your own server sends them.

| How the visitor agrees | How long it counts |
| --- | --- |
| The button in the message | All videos on that page. The next page asks again. |
| Your consent tool calls `window.BlueBillywigVideo.grantConsent()` | Until the browser closes, in the session cookie `bb_consent` |
| Your page sets `window.BlueBillywigVideoConsent = true` before the player's script runs | That page |

Call `window.BlueBillywigVideo.revokeConsent()` when a visitor withdraws consent. The object exists only on pages with a video. Your tool can also set or remove the cookie `bb_consent=1` itself.

`revokeConsent()` does not remove a player that is already on the page. Reload the page for that.

## HTML caching and content security policy

The output is the same for every visitor, so Sitecore's HTML cache can be used. Vary by data source.

A site with a strict content security policy must allow your publication's host. For a policy with nonces, set `HttpContext.Items["BlueBillywig.CspNonce"]` before the page renders, and turn off HTML caching for renderings with a video.

## What to check first

This version has not been tried in a running Sitecore. On a test installation, check these in order:

1. The package installs without errors, and `Blue Billywig Video` is in the list of field types in the Template Builder.
2. **Choose video** opens the dialog, and the search shows videos with thumbnails. If not, look in the Sitecore log for `Blue Billywig`.
3. **Insert** shows the video in the field. Save, reopen the item, and check that it is still there. Then try **Clear**.
4. The published page shows the player.
5. In the Experience Editor, the field's buttons choose and clear a video, and **Save** keeps the change.

## Problems

The module writes to the Sitecore log. Search for `Blue Billywig`.

| What you see | Likely cause |
| --- | --- |
| The dialog says *Blue Billywig is not configured* | Publication, API ID or secret is empty, or the publication or `BaseUrl` is not valid. Only addresses on Blue Billywig's own domains are accepted. |
| The dialog says *Blue Billywig refused the API key* | Wrong ID or secret, or the server's clock is off. The key's token is only valid for about two minutes. |
| *Could not reach Blue Billywig* | A firewall or proxy blocks `https://<publication>.bbvms.com`, or it did not answer within `TimeoutSeconds`. |
| *Your session may have ended* | Sign in to Sitecore again. The dialog needs the role `sitecore\Sitecore Client Users`, or an administrator. |
| The page shows JSON instead of a player | `BlueBillywig.config` or the DLLs are missing on that server. |
| The page shows nothing | The publication is not set on that server, or the field's value is not valid. |
| The player works, but there is no poster, transcript or chapters | No API key on the delivery server, or the video is a draft or protected. The module does not show details of those. |
| A change in Blue Billywig does not show | Wait for `CacheSeconds`, then clear Sitecore's HTML cache. |

After a failed call, the module does not repeat that call for 30 seconds. When Blue Billywig cannot be reached at all, pages skip all calls for 30 seconds and show the player without extras.

## Update

Install the newer package over the old one. Your `BlueBillywig.Local.config` stays. Fields that you added to the module's own templates may be affected, so make your own template instead of changing `Blue Billywig Video`. Read the [changelog](../CHANGELOG.md) first.

## Remove

Remove fields of this type from your templates first. Then delete the `Blue Billywig` folders under `/sitecore/templates` and `/sitecore/layout/Renderings` in master and under `/sitecore/system/Field types` in core, and the module's files in `bin`, `App_Config/Include/BlueBillywig`, `Views/BlueBillywig`, `sitecore modules/Shell/BlueBillywig` and `sitecore modules/Web/BlueBillywig`.
