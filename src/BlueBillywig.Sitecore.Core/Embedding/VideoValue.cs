using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BlueBillywig.Sitecore.Core.Embedding
{
    public enum VideoType
    {
        Clip,
        Channel,
        Shorts,
    }

    /// <summary>
    /// What the "Blue Billywig Video" field stores, as JSON. The format is the one the Umbraco package uses. Editors can type in the raw
    /// value, so everything is validated when it is read.
    /// </summary>
    public sealed class VideoValue
    {
        public const string DefaultChannelHeight = "600px";
        public const string DefaultShortsHeight = "700px";

        private static readonly Regex PlayoutPattern = new Regex(@"\A[A-Za-z0-9_-]{1,64}\z", RegexOptions.CultureInvariant);
        private static readonly Regex HeightPattern = new Regex(@"\A[0-9]{1,4}(\.[0-9]{1,2})?(px|vh|em|rem|%)\z", RegexOptions.CultureInvariant);

        public VideoType Type { get; set; }

        public long Id { get; set; }

        /// <summary>Clip only. Null means the site's default playout.</summary>
        public string Playout { get; set; }

        public bool ShowTranscript { get; set; } = true;

        public bool ShowChapters { get; set; }

        public bool LazyLoad { get; set; } = true;

        /// <summary>Channel and shorts only: a CSS length.</summary>
        public string Height { get; set; }

        /// <summary>Shorts only.</summary>
        public bool Fullscreen { get; set; }

        public static bool IsValidId(long id) => id > 0 && id < 1000000000000;

        public static bool IsValidPlayout(string value) => value != null && PlayoutPattern.IsMatch(value);

        public static bool IsValidHeight(string value) => value != null && HeightPattern.IsMatch(value);

        /// <summary>Null for an empty, malformed or incomplete value.</summary>
        public static VideoValue Parse(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw) || raw.Length > 4000)
            {
                return null;
            }

            JObject json;
            try
            {
                json = JsonConvert.DeserializeObject<JToken>(raw, new JsonSerializerSettings { DateParseHandling = DateParseHandling.None, MaxDepth = 8 }) as JObject;
            }
            catch (JsonException)
            {
                return null;
            }

            if (json == null || !TryType(Text(json, "type"), out var type))
            {
                return null;
            }

            var id = ReadId(json["id"]);
            if (!IsValidId(id))
            {
                return null;
            }

            var playout = Text(json, "playout");
            var height = Text(json, "height");
            return new VideoValue
            {
                Type = type,
                Id = id,
                Playout = type == VideoType.Clip && IsValidPlayout(playout) ? playout : null,
                ShowTranscript = Flag(json, "showTranscript") ?? true,
                ShowChapters = Flag(json, "showChapters") ?? false,
                // A channel is usually the main thing on its page, so it does not wait.
                LazyLoad = Flag(json, "lazyLoad") ?? type != VideoType.Channel,
                Height = type == VideoType.Clip ? null : IsValidHeight(height) ? height : DefaultHeight(type),
                Fullscreen = Flag(json, "fullscreen") ?? false,
            };
        }

        public string ToJson()
        {
            var json = new JObject { ["type"] = this.Type.ToString().ToLowerInvariant(), ["id"] = this.Id };
            switch (this.Type)
            {
                case VideoType.Clip:
                    if (this.Playout != null)
                    {
                        json["playout"] = this.Playout;
                    }

                    json["showTranscript"] = this.ShowTranscript;
                    json["showChapters"] = this.ShowChapters;
                    json["lazyLoad"] = this.LazyLoad;
                    break;
                case VideoType.Channel:
                    json["height"] = this.Height ?? DefaultChannelHeight;
                    json["lazyLoad"] = this.LazyLoad;
                    break;
                default:
                    json["height"] = this.Height ?? DefaultShortsHeight;
                    json["fullscreen"] = this.Fullscreen;
                    break;
            }

            return json.ToString(Formatting.None);
        }

        internal static string DefaultHeight(VideoType type) => type == VideoType.Shorts ? DefaultShortsHeight : DefaultChannelHeight;

        private static bool TryType(string value, out VideoType type)
        {
            type = VideoType.Clip;
            switch ((value ?? "clip").ToLowerInvariant())
            {
                case "clip": return true;
                case "channel": type = VideoType.Channel; return true;
                case "shorts": type = VideoType.Shorts; return true;
                default: return false;
            }
        }

        private static string Text(JObject json, string name) =>
            json[name] is JValue value && value.Type == JTokenType.String ? ((string)value).Trim() : null;

        private static bool? Flag(JObject json, string name)
        {
            if (!(json[name] is JValue value))
            {
                return null;
            }

            if (value.Type == JTokenType.Boolean)
            {
                return (bool)value;
            }

            return value.Type == JTokenType.String && bool.TryParse((string)value, out var parsed) ? parsed : (bool?)null;
        }

        private static long ReadId(JToken token)
        {
            if (!(token is JValue value) || (value.Type != JTokenType.Integer && value.Type != JTokenType.String))
            {
                return 0;
            }

            var text = Convert.ToString(value.Value, CultureInfo.InvariantCulture);
            return text.Length <= 12 && text.All(c => c >= '0' && c <= '9') && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0;
        }
    }
}
