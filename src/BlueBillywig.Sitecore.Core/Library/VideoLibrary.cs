using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using BlueBillywig.Sitecore.Core.Embedding;
using BlueBillywig.Sitecore.Core.Sapi;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BlueBillywig.Sitecore.Core.Library
{
    /// <summary>One choice in the picker.</summary>
    public sealed class LibraryItem
    {
        [JsonProperty("id")]
        public long Id { get; set; }

        [JsonProperty("title")]
        public string Title { get; set; }

        [JsonProperty("status")]
        public string Status { get; set; }

        [JsonProperty("length")]
        public long Length { get; set; }

        [JsonProperty("created")]
        public string Created { get; set; }

        [JsonProperty("hasThumbnail")]
        public bool HasThumbnail { get; set; }
    }

    public sealed class LibraryPage
    {
        [JsonProperty("items")]
        public IList<LibraryItem> Items { get; set; } = new List<LibraryItem>();

        [JsonProperty("total")]
        public long Total { get; set; }

        [JsonProperty("page")]
        public int Page { get; set; }

        [JsonProperty("pageSize")]
        public int PageSize { get; set; }

        /// <summary>Set when the call failed. An empty list without it really is empty.</summary>
        [JsonProperty("error", NullValueHandling = NullValueHandling.Ignore)]
        public string Error { get; set; }
    }

    public sealed class PlayoutOption
    {
        [JsonProperty("value")]
        public string Value { get; set; }

        [JsonProperty("label")]
        public string Label { get; set; }
    }

    /// <summary>Everything the picker and the renderer read from the publication.</summary>
    public sealed class VideoLibrary
    {
        public const int PageSize = 24;
        private const int MaxPage = 10000;
        private const string SolrSpecial = "+-&|!(){}[]^\"~*?:\\/";
        private static readonly string[] MediaTypes = { "video", "audio" };
        private readonly ISapiClient client;
        private readonly Func<BlueBillywigSettings> settings;

        public VideoLibrary(ISapiClient client, Func<BlueBillywigSettings> settings)
        {
            this.client = client;
            this.settings = settings;
        }

        public LibraryPage Search(VideoType type, string search, string mediaType, int page)
        {
            page = Math.Max(0, Math.Min(page, MaxPage));
            search = CleanSearch(search);
            var query = new Dictionary<string, string>
            {
                ["limit"] = PageSize.ToString(CultureInfo.InvariantCulture),
                ["offset"] = (page * PageSize).ToString(CultureInfo.InvariantCulture),
                ["sort"] = type == VideoType.Clip ? "createddate desc" : "name asc",
            };

            if (search.Length > 0)
            {
                query["q"] = ToQuery(search);
            }
            else if (type != VideoType.Clip)
            {
                query["q"] = "*";
            }

            if (type == VideoType.Clip)
            {
                query["filterset"] = JsonConvert.SerializeObject(new[]
                {
                    new
                    {
                        filters = new[]
                        {
                            new Dictionary<string, string>
                            {
                                ["type"] = "mediaclip", ["field"] = "mediatype", ["operator"] = "is", ["value"] = MediaTypes.Contains(mediaType) ? mediaType : MediaTypes[0],
                            },
                        },
                    },
                });
            }

            var result = this.client.Get(PathOf(type), query);
            if (!result.Ok)
            {
                return new LibraryPage { Page = page, PageSize = PageSize, Error = result.Error };
            }

            var items = (result.Json as JObject)?["items"] as JArray;
            if (items == null)
            {
                return new LibraryPage { Page = page, PageSize = PageSize, Error = "Blue Billywig sent an unexpected answer." };
            }

            var list = (type == VideoType.Clip ? items.Select(ClipInfo.From).Where(c => c != null).Select(ToItem) : items.OfType<JObject>().Select(e => ToItem(type, e)))
                .Where(i => VideoValue.IsValidId(i.Id))
                .ToList();
            return new LibraryPage
            {
                Items = list,
                Page = page,
                PageSize = PageSize,
                Total = Math.Max(ClipInfo.Number(result.Json["numfound"]), page * PageSize + list.Count),
            };
        }

        /// <summary>The item behind a stored value, or null when it cannot be read (deleted, or no connection).</summary>
        public LibraryItem Find(VideoType type, long id)
        {
            if (type == VideoType.Clip)
            {
                var clip = this.GetClip(id);
                return clip == null ? null : ToItem(clip);
            }

            var result = this.client.Get(PathOf(type) + "/" + id.ToString(CultureInfo.InvariantCulture), null, this.settings().ClipCache);
            return result.Ok && result.Json is JObject json && ClipInfo.Number(json["id"]) == id ? ToItem(type, json) : null;
        }

        public ClipInfo GetClip(long id)
        {
            var result = this.client.Get("/sapi/mediaclip/" + id.ToString(CultureInfo.InvariantCulture), null, this.settings().ClipCache);
            var clip = result.Ok ? ClipInfo.From(result.Json) : null;
            return clip?.Id == id ? clip : null;
        }

        public string GetSubtitleText(long id)
        {
            var result = this.client.Get("/sapi/subtitle/" + id.ToString(CultureInfo.InvariantCulture) + "/contents", null, this.settings().ClipCache);
            return result.Ok ? result.Body : "";
        }

        public IList<PlayoutOption> GetPlayouts()
        {
            var result = this.client.Get("/sapi/playout/", null, TimeSpan.FromHours(1));
            return ((result.Json as JObject)?["items"] as JArray ?? new JArray()).OfType<JObject>()
                .Select(p => new PlayoutOption { Value = ClipInfo.Text(p["label"]), Label = ClipInfo.Text(p["name"]) })
                .Where(p => VideoValue.IsValidPlayout(p.Value))
                .Select(p => p.Label.Length > 0 ? p : new PlayoutOption { Value = p.Value, Label = p.Value })
                .ToList();
        }

        /// <summary>The absolute https URL of the clip's main thumbnail, or null.</summary>
        public string ThumbnailUrl(ClipInfo clip)
        {
            var source = clip?.ThumbnailSource;
            if (string.IsNullOrEmpty(source))
            {
                return null;
            }

            if (!source.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                var publication = this.client.Get("/sapi/publication", null, TimeSpan.FromHours(1));
                source = ClipInfo.Text((publication.Json as JObject)?["defaultMediaAssetPath"]) + source;
            }

            return Uri.TryCreate(source, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri.AbsoluteUri : null;
        }

        /// <summary>
        /// The thumbnail itself, for the editor screens. Sitecore's content security policy blocks images from other hosts there.
        /// </summary>
        public SapiImage GetThumbnail(long clipId)
        {
            var url = this.ThumbnailUrl(this.GetClip(clipId));
            return url == null ? null : this.client.GetImage(url);
        }

        internal static string CleanSearch(string search)
        {
            var text = new string((search ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray());
            text = Regex.Replace(text, @"\s+", " ").Trim();
            return text.Length > 200 ? text.Substring(0, 200) : text;
        }

        /// <summary>SAPI reads a hyphenated word as several OR-ed words, so a single one goes as a phrase. The rest is escaped for Solr.</summary>
        internal static string ToQuery(string search) =>
            search.Contains("-") && !search.Contains(" ")
                ? "\"" + search.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""
                : string.Concat(search.Select(c => SolrSpecial.IndexOf(c) >= 0 ? "\\" + c : c.ToString()));

        private static string PathOf(VideoType type) => type == VideoType.Clip ? "/sapi/mediaclip" : type == VideoType.Channel ? "/sapi/channel" : "/sapi/shorts";

        private static LibraryItem ToItem(ClipInfo clip) => new LibraryItem
        {
            Id = clip.Id,
            Title = clip.Title,
            Status = clip.Status,
            Length = clip.Length,
            Created = clip.CreatedDate,
            HasThumbnail = !string.IsNullOrEmpty(clip.ThumbnailSource),
        };

        private static LibraryItem ToItem(VideoType type, JObject json)
        {
            var id = ClipInfo.Number(json["id"]);
            var name = ClipInfo.Text(json["name"]);
            return new LibraryItem
            {
                Id = id,
                Title = name.Length > 0 ? name : type + " " + id.ToString(CultureInfo.InvariantCulture),
                Status = ClipInfo.Text(json["status"]),
                Created = ClipInfo.Text(json["createddate"]),
            };
        }
    }
}
