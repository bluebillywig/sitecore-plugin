using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using BlueBillywig.Sitecore.Core.Library;
using BlueBillywig.Sitecore.Core.Localization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BlueBillywig.Sitecore.Core.Embedding
{
    public sealed class RenderContext
    {
        /// <summary>The language of the page, for the texts around the player.</summary>
        public CultureInfo Culture { get; set; } = CultureInfo.InvariantCulture;

        /// <summary>Where bb-video.js and bb-video.css are, without a trailing slash.</summary>
        public string AssetPath { get; set; } = "";

        /// <summary>The page's CSP nonce, when the site uses one.</summary>
        public string Nonce { get; set; }

        /// <summary>True in the Experience Editor: a still card instead of a player.</summary>
        public bool Editing { get; set; }
    }

    /// <summary>
    /// Produces every player on the site.
    /// <para>
    /// Sitecore may keep the output in its HTML cache and show it to other visitors on other pages. So nothing here depends on the
    /// visitor or the request: consent is checked in the browser, and each player brings its own script and style tags (the script
    /// copes with being included more than once).
    /// </para>
    /// </summary>
    public sealed class PlayerRenderer
    {
        private static readonly string AssetVersion = typeof(PlayerRenderer).Assembly.GetName().Version.ToString();
        private static readonly string[] RightToLeft = { "ar", "he", "fa", "ur", "yi", "ps", "ku", "dv" };
        private readonly Func<BlueBillywigSettings> settings;
        private readonly VideoLibrary library;

        public PlayerRenderer(Func<BlueBillywigSettings> settings, VideoLibrary library)
        {
            this.settings = settings;
            this.library = library;
        }

        /// <summary>The HTML for a stored field value; empty when there is nothing to show.</summary>
        public string Render(VideoValue video, RenderContext context)
        {
            var current = this.settings();
            var baseUrl = current.ResolveBaseUrl();
            if (video == null || !VideoValue.IsValidId(video.Id))
            {
                return "";
            }

            if (context.Editing)
            {
                return this.RenderCard(video, context);
            }

            if (baseUrl == null)
            {
                return "";
            }

            var html = new StringBuilder(AssetTags(context));
            switch (video.Type)
            {
                case VideoType.Channel:
                    html.Append(Player(video, context, current, "script", baseUrl + "/ch/" + Id(video) + ".js", baseUrl + "/ch/" + Id(video) + ".html", null, null, false));
                    break;
                case VideoType.Shorts:
                    html.Append(Player(video, context, current, "iframe", baseUrl + "/sh/" + Id(video) + ".html", baseUrl + "/sh/" + Id(video) + ".html", null, null, false));
                    break;
                default:
                    this.RenderClip(html, video, context, current, baseUrl);
                    break;
            }

            return html.ToString();
        }

        /// <summary>The still card for the Experience Editor. Also shown when the video cannot be read, so the editor sees which one it is.</summary>
        private string RenderCard(VideoValue video, RenderContext context)
        {
            var clip = video.Type == VideoType.Clip ? this.library.GetClip(video.Id) : null;
            var title = clip?.Title ?? this.library.Find(video.Type, video.Id)?.Title ?? "";
            var poster = this.library.ThumbnailUrl(clip);
            return "<link rel=\"stylesheet\" href=\"" + E(context.AssetPath + "/bb-video.css?v=" + AssetVersion) + "\" />"
                + "<div class=\"bb-video-card\">"
                + (poster == null ? "" : "<img class=\"bb-video-card__image\" src=\"" + E(poster) + "\" alt=\"\" />")
                + "<div class=\"bb-video-card__text\"><strong>" + E(title.Length > 0 ? title : "Blue Billywig video") + "</strong>"
                + "<span>Blue Billywig " + E(video.Type.ToString().ToLowerInvariant()) + " " + Id(video) + "</span></div></div>";
        }

        private void RenderClip(StringBuilder html, VideoValue video, RenderContext context, BlueBillywigSettings current, string baseUrl)
        {
            var clip = current.HasCredentials ? this.library.GetClip(video.Id) : null;
            var isPublic = clip != null && clip.IsPublic;
            var playout = video.Playout ?? (VideoValue.IsValidPlayout(current.DefaultPlayout) ? current.DefaultPlayout : "default");
            var url = baseUrl + "/p/" + playout + "/c/" + Id(video);
            // Before consent nothing may come from the video host, and that includes the poster.
            var poster = isPublic && video.LazyLoad && !current.RequireConsent ? this.library.ThumbnailUrl(clip) : null;

            html.Append(Player(
                video,
                context,
                current,
                current.UseIframe ? "iframe" : "script",
                current.UseIframe ? url + ".html?inheritDimensions=true" : url + ".js",
                url + ".html",
                isPublic ? clip.Title : null,
                poster,
                clip != null && clip.IsInteractive));

            if (!isPublic)
            {
                return;
            }

            // The JavaScript embed adds its own structured data.
            if (current.UseIframe)
            {
                html.Append(StructuredData(clip, this.library.ThumbnailUrl(clip), context));
            }

            if (video.ShowChapters)
            {
                html.Append(Chapters(clip, context));
            }

            if (video.ShowTranscript)
            {
                html.Append(this.Transcript(clip, context));
            }
        }

        private static string Player(VideoValue video, RenderContext context, BlueBillywigSettings current, string kind, string source, string page, string title, string poster, bool interactive)
        {
            var isClip = video.Type == VideoType.Clip;
            var label = Text(context, isClip ? "labelVideoPlayer" : video.Type == VideoType.Channel ? "labelVideoChannel" : "labelShorts");
            var load = Text(context, isClip ? "loadVideo" : video.Type == VideoType.Channel ? "loadChannel" : "loadShorts");
            var frameTitle = string.IsNullOrEmpty(title) ? label : title;
            var html = new StringBuilder("<div class=\"bb-video");
            html.Append(isClip ? " bb-video--ratio" : " bb-video--height");
            html.Append(interactive ? " bb-video--interactive" : "");
            html.Append(video.Type == VideoType.Shorts && !video.Fullscreen ? " bb-video--narrow" : "");
            html.Append("\" role=\"region\" aria-label=\"").Append(E(label)).Append("\" data-bb-id=\"").Append(Id(video)).Append('"');
            if (!isClip)
            {
                html.Append(" style=\"height:").Append(E(video.Height ?? VideoValue.DefaultHeight(video.Type))).Append('"');
            }

            // Shorts always wait in an iframe the browser loads by itself, unless consent has to come first.
            var deferred = current.RequireConsent || (video.Type != VideoType.Shorts && video.LazyLoad);
            if (!deferred)
            {
                return html.Append("><div class=\"bb-video__player\">").Append(kind == "iframe" ? Frame(source, frameTitle) : ScriptTag(source, context.Nonce)).Append("</div></div>").ToString();
            }

            html.Append(" data-bb-src=\"").Append(E(source)).Append("\" data-bb-kind=\"").Append(kind).Append("\" data-bb-title=\"").Append(E(frameTitle)).Append('"');
            if (!current.RequireConsent)
            {
                return html.Append('>')
                    .Append("<button type=\"button\" class=\"bb-video__play\" aria-label=\"")
                    .Append(E(string.IsNullOrEmpty(title) ? Text(context, isClip ? "playVideo" : "loadChannel") : Text(context, "playTitle", title)))
                    .Append("\">")
                    .Append(poster == null ? "" : "<img class=\"bb-video__poster\" src=\"" + E(poster) + "\" alt=\"\" loading=\"lazy\" />")
                    .Append("</button></div>")
                    .Append(NoScript(page, frameTitle))
                    .ToString();
            }

            var message = string.IsNullOrWhiteSpace(current.ConsentMessage) ? Text(context, "consentMessage") : current.ConsentMessage.Trim();
            return html.Append(video.LazyLoad ? " data-bb-lazy=\"1\"" : "").Append(" data-bb-consent=\"required\"><div class=\"bb-video__consent\"><p>")
                .Append(E(message)).Append("</p><button type=\"button\" class=\"bb-video__consent-button\">").Append(E(load)).Append("</button></div></div>")
                .Append(NoScript(page, frameTitle))
                .ToString();
        }

        private string Transcript(ClipInfo clip, RenderContext context)
        {
            var text = clip.Transcript;
            var language = clip.Language;
            var summary = Text(context, "transcript");
            if (text.Length == 0)
            {
                var subtitle = clip.Subtitle;
                if (subtitle == null)
                {
                    return "";
                }

                text = StripSubtitleTiming(this.library.GetSubtitleText(subtitle.Id));
                language = subtitle.Language;
                summary = Text(context, "transcriptLang", subtitle.LanguageName.Length > 0 ? subtitle.LanguageName : Text(context, "subtitles"));
            }

            if (text.Length == 0)
            {
                return "";
            }

            language = Regex.Replace(language, "[^A-Za-z0-9-]", "");
            var direction = RightToLeft.Contains(language.Split('-')[0].ToLowerInvariant()) ? "rtl" : "ltr";
            // Shown as text: whoever can edit a clip must not be able to put markup on the site.
            return "<details class=\"bb-video-transcript\"><summary>" + E(summary) + "</summary><div"
                + (language.Length > 0 ? " lang=\"" + E(language) + "\"" : "") + " dir=\"" + direction + "\">"
                + string.Join("<br />", text.Replace("\r\n", "\n").Split('\n').Select(E)) + "</div></details>";
        }

        private static string Chapters(ClipInfo clip, RenderContext context)
        {
            var items = string.Concat(clip.Chapters.Select(c =>
                "<li><button type=\"button\" class=\"bb-video-chapter\" data-bb-time=\"" + c.Seconds.ToString(CultureInfo.InvariantCulture) + "\"><span>"
                + Timestamp(c.Seconds) + "</span> " + E(c.Title) + "</button></li>"));
            return items.Length == 0
                ? ""
                : "<nav class=\"bb-video-chapters\" data-bb-for=\"" + clip.Id.ToString(CultureInfo.InvariantCulture) + "\" aria-label=\"" + E(Text(context, "videoChapters")) + "\"><ul>" + items + "</ul></nav>";
        }

        private static string StructuredData(ClipInfo clip, string thumbnail, RenderContext context)
        {
            var data = new JObject
            {
                ["@context"] = "https://schema.org",
                ["@type"] = "VideoObject",
                ["name"] = clip.Title,
                ["description"] = clip.Description.Length > 0 ? clip.Description : clip.Title,
            };
            if (clip.CreatedDate.Length > 0)
            {
                data["uploadDate"] = clip.CreatedDate;
            }

            if (thumbnail != null)
            {
                data["thumbnailUrl"] = thumbnail;
            }

            if (clip.Length > 0)
            {
                data["duration"] = "PT" + clip.Length.ToString(CultureInfo.InvariantCulture) + "S";
            }

            // EscapeHtml writes < > & ' " as \uXXXX, so a title cannot close the script element.
            var json = JsonConvert.SerializeObject(data, new JsonSerializerSettings { StringEscapeHandling = StringEscapeHandling.EscapeHtml });
            return "<script type=\"application/ld+json\"" + NonceAttribute(context.Nonce) + ">" + json + "</script>";
        }

        internal static string StripSubtitleTiming(string subtitles)
        {
            var text = (subtitles ?? "").Replace("\r\n", "\n").Trim('\uFEFF', '\n', ' ');
            text = Regex.Replace(text, @"\AWEBVTT[^\n]*\n", "");
            // The optional number line above a timing goes with it; a number that is spoken text stays.
            text = Regex.Replace(text, @"^(?:\d+[ \t]*\n)?(?:\d{1,2}:)?\d{2}:\d{2}[,.]\d{3}[ \t]*-->[^\n]*\n?", "", RegexOptions.Multiline);
            return Regex.Replace(text, @"\n{3,}", "\n\n").Trim();
        }

        private static string AssetTags(RenderContext context) =>
            "<link rel=\"stylesheet\" href=\"" + E(context.AssetPath + "/bb-video.css?v=" + AssetVersion) + "\" />"
            + "<script src=\"" + E(context.AssetPath + "/bb-video.js?v=" + AssetVersion) + "\" defer=\"defer\"" + NonceAttribute(context.Nonce) + "></script>";

        private static string ScriptTag(string source, string nonce) => "<script src=\"" + E(source) + "\"" + NonceAttribute(nonce) + "></script>";

        private static string Frame(string source, string title) =>
            "<iframe src=\"" + E(source) + "\" title=\"" + E(title) + "\" allow=\"autoplay; fullscreen\" allowfullscreen=\"allowfullscreen\" loading=\"lazy\"></iframe>";

        private static string NoScript(string page, string title) => "<noscript><a href=\"" + E(page) + "\">" + E(title) + "</a></noscript>";

        private static string NonceAttribute(string nonce) =>
            nonce != null && Regex.IsMatch(nonce, @"\A[A-Za-z0-9+/=_-]{1,256}\z") ? " nonce=\"" + nonce + "\"" : "";

        private static string Timestamp(long seconds) =>
            seconds >= 3600
                ? string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", seconds / 3600, seconds / 60 % 60, seconds % 60)
                : string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", seconds / 60, seconds % 60);

        private static string Text(RenderContext context, string key, string argument = null) => VisitorText.Get(key, context.Culture, argument);

        private static string Id(VideoValue video) => video.Id.ToString(CultureInfo.InvariantCulture);

        private static string E(string value) => WebUtility.HtmlEncode(value);
    }
}
