# For editors

> **Alpha, without any guarantee.** Never tried in a real Sitecore. Do not use it on a production site. See the [README](../README.md).

## Choose a video

**Content Editor:** click **Choose video** above the field.
**Experience Editor:** click the video on the page, then **Choose video** in the small toolbar.

1. Choose **Videos**, **Channels** or **Shorts**, and search.
2. Click the one you want.
3. Set how it plays, and click **Insert**. Save the item as usual.

**Clear** empties the field.

![The dialog, with made-up videos](images/picker.png)

## Options

| Option | For | Meaning |
| --- | --- | --- |
| Playout | Videos | The player's look and behavior. *Site default* follows the site's setting. |
| Transcript | Videos | Shows the spoken text below the player, when the video has subtitles. |
| Chapters | Videos | Shows a list of chapters that visitors can click, when the video has them. |
| Load when visible | Videos, channels | Loads the player when the visitor scrolls to it. Keeps pages fast. |
| Height | Channels, Shorts | A number with a unit, such as `600px` or `80vh`. |
| Full width | Shorts | Uses the full width of the page. |

A changed title, poster or subtitle in Blue Billywig shows on the site after a few minutes, or later when the page itself is cached.

## Good to know

- You can choose a draft. Visitors then see the player without title, poster or transcript, and the player itself decides whether it plays.
- The transcript is the one stored with the video. Without one, the first published subtitle is used.
- In the Experience Editor you see a card with the title and poster instead of the player. Use **Preview** to see the player.
- *Details not available* under a video means that it was deleted, or that Sitecore cannot reach Blue Billywig.
- Copying an item copies the choice of video, not the video.
