using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BlueBillywig.Sitecore.Core.Library
{
    /// <summary>The parts of a SAPI mediaclip the module uses. SAPI is loose about types: numbers may come as strings.</summary>
    public sealed class ClipInfo
    {
        private readonly JObject json;

        private ClipInfo(JObject json) => this.json = json;

        public long Id => Number(this.json["id"]);

        public string Title => FirstNonEmpty(Text(this.json["title"]), Text(this.json["originalfilename"]), "Clip " + this.Id.ToString(CultureInfo.InvariantCulture));

        public string Description => Text(this.json["description"]);

        public string Status => Text(this.json["status"]);

        public string CreatedDate => Text(this.json["createddate"]);

        /// <summary>Seconds, 0 when unknown.</summary>
        public long Length => Math.Max(0, Number(this.json["length"]));

        public string Transcript => Text(this.json["transcript"]);

        public string Language => Text(this.json["isocode"]);

        public bool IsInteractive => this.json["timelines"] is JArray timelines && timelines.Count > 0;

        /// <summary>
        /// Whether title, poster and transcript may be shown to anyone: a published clip without a content protection policy. The
        /// player decides for itself who may watch; the page must not give away what the policy or a draft status keeps back.
        /// </summary>
        public bool IsPublic => this.Status == "published" && IsEmpty(this.json["cpp"]);

        public static ClipInfo From(JToken token) => token is JObject json && Number(json["id"]) > 0 ? new ClipInfo(json) : null;

        /// <summary>The main thumbnail: the crop of the clip's own orientation, then any main flag, then the first image.</summary>
        public string ThumbnailSource
        {
            get
            {
                var images = (this.json["thumbnails"] as JArray ?? new JArray()).OfType<JObject>().Where(t => Text(t["src"]).Length > 0).ToList();
                var orientation = Number(this.json["height"]) > Number(this.json["width"]) ? "portrait" : "landscape";
                var main = images.FirstOrDefault(t => IsTrue(((t["crops"] as JObject)?[orientation] as JObject)?["main"]))
                    ?? images.FirstOrDefault(t => IsTrue(t["main"]))
                    ?? images.FirstOrDefault(t => t["crops"] is JObject crops && crops.Properties().Any(p => IsTrue((p.Value as JObject)?["main"])))
                    ?? images.FirstOrDefault();
                return main == null ? null : Text(main["src"]);
            }
        }

        public IEnumerable<Chapter> Chapters
        {
            get
            {
                var chapters = this.json["chapters"];
                if (chapters?.Type == JTokenType.String && Text(chapters).Length > 0)
                {
                    try
                    {
                        chapters = JToken.Parse(Text(chapters));
                    }
                    catch (JsonException)
                    {
                        yield break;
                    }
                }

                foreach (var chapter in (chapters as JArray ?? new JArray()).OfType<JObject>())
                {
                    if (Text(chapter["title"]).Length > 0)
                    {
                        yield return new Chapter { Title = Text(chapter["title"]), Seconds = Math.Max(0, Number(chapter["time"])) };
                    }
                }
            }
        }

        /// <summary>The first published subtitle, which stands in for a missing transcript.</summary>
        public SubtitleInfo Subtitle =>
            (this.json["subtitles"] as JArray ?? new JArray()).OfType<JObject>()
                .Where(s => Number(s["id"]) > 0 && (Text(s["status"]).Length == 0 || Text(s["status"]) == "published"))
                .Select(s => new SubtitleInfo { Id = Number(s["id"]), Language = Text(s["isocode"]), LanguageName = Text(s["languagename"]) })
                .FirstOrDefault();

        internal static string Text(JToken token) =>
            token is JValue value && value.Value != null ? Convert.ToString(value.Value, CultureInfo.InvariantCulture).Trim() : "";

        internal static long Number(JToken token) =>
            double.TryParse(Text(token), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && Math.Abs(number) < 1e15 ? (long)number : 0;

        private static bool IsTrue(JToken token) => token is JValue value && (value.Type == JTokenType.Boolean ? (bool)value : Number(value) != 0);

        /// <summary>
        /// PHP's idea of empty for a policy: nothing, 0, "", [], {}. Anything else counts as a policy, so an unknown shape withholds.
        /// </summary>
        private static bool IsEmpty(JToken token)
        {
            switch (token)
            {
                case null: return true;
                case JContainer container: return container.Count == 0;
                case JValue value: return value.Value == null || value.Value is false || Text(value).Length == 0 || Text(value) == "0";
                default: return false;
            }
        }

        private static string FirstNonEmpty(params string[] values) => values.First(v => v.Length > 0);
    }

    public sealed class Chapter
    {
        public string Title { get; set; }

        public long Seconds { get; set; }
    }

    public sealed class SubtitleInfo
    {
        public long Id { get; set; }

        public string Language { get; set; }

        public string LanguageName { get; set; }
    }
}
