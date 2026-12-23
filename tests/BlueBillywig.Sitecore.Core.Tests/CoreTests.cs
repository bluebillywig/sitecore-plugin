using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BlueBillywig.Sitecore.Core.Embedding;
using BlueBillywig.Sitecore.Core.Library;
using BlueBillywig.Sitecore.Core.Localization;
using BlueBillywig.Sitecore.Core.Sapi;
using Newtonsoft.Json.Linq;
using Xunit;

namespace BlueBillywig.Sitecore.Core.Tests
{
    public class SettingsTests
    {
        [Theory]
        [InlineData("demo", "", "https://demo.bbvms.com")]
        [InlineData("demo", "https://demo.dev.bbovp.eu/", "https://demo.dev.bbovp.eu")]
        [InlineData("demo", "http://demo.bbvms.com", null)]
        [InlineData("demo", "https://evilbbvms.com", null)]
        [InlineData("demo", "https://demo.bbvms.com/path", null)]
        [InlineData("demo", "https://user@demo.bbvms.com", null)]
        [InlineData("demo", "https://demo.bbvms.com:8443", null)]
        [InlineData("evil.com/x", "", null)]
        [InlineData("", "", null)]
        public void Base_url_stays_on_a_blue_billywig_host(string publication, string baseUrl, string expected) =>
            Assert.Equal(expected, new BlueBillywigSettings { Publication = publication, BaseUrl = baseUrl }.ResolveBaseUrl());
    }

    public class VideoValueTests
    {
        [Fact]
        public void Reads_and_writes_a_clip()
        {
            const string json = "{\"type\":\"clip\",\"id\":123,\"playout\":\"wide\",\"showTranscript\":false,\"showChapters\":true,\"lazyLoad\":false}";
            Assert.Equal(json, VideoValue.Parse(json).ToJson());
        }

        [Fact]
        public void Reads_the_value_the_umbraco_package_stores()
        {
            var value = VideoValue.Parse("{\"type\":\"channel\",\"id\":\"7\",\"height\":\"50vh\",\"publication\":\"x\"}");
            Assert.Equal(VideoType.Channel, value.Type);
            Assert.Equal(7, value.Id);
            Assert.Equal("50vh", value.Height);
            Assert.False(value.LazyLoad);
        }

        [Theory]
        [InlineData("")]
        [InlineData("123")]
        [InlineData("not json")]
        [InlineData("[]")]
        [InlineData("{\"id\":0}")]
        [InlineData("{\"id\":-5}")]
        [InlineData("{\"id\":1.5}")]
        [InlineData("{\"id\":\"1 or 1\"}")]
        [InlineData("{\"id\":99999999999999999999}")]
        [InlineData("{\"type\":\"other\",\"id\":1}")]
        public void Refuses_anything_else(string raw) => Assert.Null(VideoValue.Parse(raw));

        [Fact]
        public void Drops_options_that_would_break_out_of_the_markup()
        {
            Assert.Null(VideoValue.Parse("{\"id\":1,\"playout\":\"../../x\"}").Playout);
            Assert.Equal("600px", VideoValue.Parse("{\"type\":\"channel\",\"id\":1,\"height\":\"1px;background:url(x)\"}").Height);
        }
    }

    public class SapiClientTests
    {
        [Fact]
        public void Token_is_the_full_hmac_of_the_time_window()
        {
            // RFC 4226 appendix D: the intermediate HMAC values for this secret.
            Assert.Equal("cc93cf18508d94934c64b65d8ba7667fb7cde4b0", RpcToken.Digest("12345678901234567890", 0));
            Assert.Equal("75a48a19d4cbe100644e8ac1397eea747a2d33ab", RpcToken.Digest("12345678901234567890", 1));
            Assert.Equal("9-75a48a19d4cbe100644e8ac1397eea747a2d33ab", RpcToken.Create("9", "12345678901234567890", DateTimeOffset.FromUnixTimeSeconds(239)));
        }

        [Fact]
        public void Token_is_the_one_the_official_sdk_sends()
        {
            const string Secret = "geheim-\u00e9\u4e2d";
            var sdk = new global::BlueBillywig.Sapi.Authentication.RpcTokenAuthenticator(9, Secret);
            // Twice, in case the 120 second window turns between the two calls.
            Assert.True(Same() || Same());
            bool Same() => sdk.Authenticate()["rpctoken"] == RpcToken.Create("9", Secret, DateTimeOffset.UtcNow);
        }

        [Fact]
        public void Sends_the_token_and_encodes_the_query()
        {
            var handler = new StubHandler("{}");
            Client(handler).Get("/sapi/mediaclip", new Dictionary<string, string> { ["q"] = "a&b=c d" });
            var request = Assert.Single(handler.Requests);
            Assert.Equal("https://demo.bbvms.com/sapi/mediaclip?q=a%26b%3Dc%20d", request.RequestUri.AbsoluteUri);
            Assert.StartsWith("9-", request.Headers.GetValues("rpctoken").Single());
        }

        [Fact]
        public void Caches_success_and_remembers_failure_only_briefly()
        {
            var now = DateTimeOffset.UtcNow;
            var handler = new StubHandler("secret internals", HttpStatusCode.InternalServerError);
            var client = Client(handler, () => now);
            var failed = client.Get("/x", null, TimeSpan.FromMinutes(5));
            client.Get("/x", null, TimeSpan.FromMinutes(5));
            Assert.Single(handler.Requests);
            Assert.DoesNotContain("internals", failed.Error);

            now += SapiClient.FailureCache;
            handler.Status = HttpStatusCode.OK;
            handler.Body = "{\"id\":1}";
            Assert.True(client.Get("/x", null, TimeSpan.FromMinutes(5)).Ok);
            now += TimeSpan.FromMinutes(4);
            client.Get("/x", null, TimeSpan.FromMinutes(5));
            Assert.Equal(2, handler.Requests.Count);
        }

        [Fact]
        public void An_outage_costs_a_page_one_timeout()
        {
            var now = DateTimeOffset.UtcNow;
            var handler = new StubHandler("{\"id\":1}") { Delay = TimeSpan.FromSeconds(20) };
            var settings = Fakes.Settings();
            settings.Timeout = TimeSpan.FromMilliseconds(100);
            var client = new SapiClient(() => settings, null, new HttpClient(handler), () => now);
            Assert.False(client.Get("/a", null, TimeSpan.FromMinutes(5)).Ok);
            Assert.False(client.Get("/b", null, TimeSpan.FromMinutes(5)).Ok);
            Assert.Single(handler.Requests);
            // The picker's own searches always try.
            Assert.False(client.Get("/c").Ok);
            Assert.Equal(2, handler.Requests.Count);

            handler.Delay = TimeSpan.Zero;
            settings.Timeout = TimeSpan.FromSeconds(5);
            now += SapiClient.FailureCache;
            Assert.True(client.Get("/b", null, TimeSpan.FromMinutes(5)).Ok);
        }

        [Fact]
        public void A_slow_answer_is_cut_off()
        {
            var handler = new StubHandler("{}") { Delay = TimeSpan.FromSeconds(20) };
            var settings = Fakes.Settings();
            settings.Timeout = TimeSpan.FromMilliseconds(100);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Assert.False(new SapiClient(() => settings, null, new HttpClient(handler)).Get("/x").Ok);
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5));
        }

        [Fact]
        public void Does_not_call_without_credentials()
        {
            var handler = new StubHandler("{}");
            Assert.False(new SapiClient(() => new BlueBillywigSettings { Publication = "demo" }, null, new HttpClient(handler)).Get("/x").Ok);
            Assert.Empty(handler.Requests);
        }

        [Fact]
        public void Images_get_no_token_and_must_be_bitmaps()
        {
            var handler = new StubHandler("x") { ContentType = "image/jpeg" };
            Assert.NotNull(Client(handler).GetImage("https://cdn.example/x.jpg"));
            Assert.False(handler.Requests.Single().Headers.Contains("rpctoken"));
            handler.ContentType = "image/svg+xml";
            Assert.Null(Client(handler).GetImage("https://cdn.example/x.svg"));
            Assert.Null(Client(handler).GetImage("http://cdn.example/x.jpg"));
        }

        private static SapiClient Client(StubHandler handler, Func<DateTimeOffset> clock = null) => new SapiClient(Fakes.Settings, null, new HttpClient(handler), clock);

        private sealed class StubHandler : HttpMessageHandler
        {
            public StubHandler(string body, HttpStatusCode status = HttpStatusCode.OK)
            {
                this.Body = body;
                this.Status = status;
            }

            public string Body { get; set; }

            public HttpStatusCode Status { get; set; }

            public string ContentType { get; set; } = "application/json";

            public TimeSpan Delay { get; set; }

            public List<HttpRequestMessage> Requests { get; } = new List<HttpRequestMessage>();

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                this.Requests.Add(request);
                await Task.Delay(this.Delay, cancellationToken);
                return new HttpResponseMessage(this.Status) { Content = new StringContent(this.Body, null, this.ContentType) };
            }
        }
    }

    public class LibraryTests
    {
        [Fact]
        public void Search_escapes_solr_and_pages()
        {
            var sapi = new FakeSapi { ["/sapi/mediaclip"] = "{\"numfound\":\"60\",\"items\":[{\"id\":\"5\",\"title\":\"A\",\"length\":\"61.4\",\"status\":\"draft\"},{\"title\":\"no id\"}]}" };
            var page = new VideoLibrary(sapi, Fakes.Settings).Search(VideoType.Clip, " title:x\t* ", "video", 1);
            Assert.Equal("title\\:x \\*", sapi.LastQuery["q"]);
            Assert.Equal("24", sapi.LastQuery["offset"]);
            Assert.Equal("video", (string)JArray.Parse(sapi.LastQuery["filterset"])[0]["filters"][0]["value"]);
            Assert.Equal(60, page.Total);
            var item = Assert.Single(page.Items);
            Assert.Equal(5, item.Id);
            Assert.Equal(61, item.Length);
        }

        [Fact]
        public void A_failure_is_not_an_empty_list() =>
            Assert.NotNull(new VideoLibrary(new FakeSapi(), Fakes.Settings).Search(VideoType.Clip, "", "video", 0).Error);

        [Theory]
        [InlineData("summer-2026", "\"summer-2026\"")]
        [InlineData("a-\"b", "\"a-\\\"b\"")]
        [InlineData("a b-c", "a b\\-c")]
        public void Hyphenated_words_are_phrases(string search, string expected) => Assert.Equal(expected, VideoLibrary.ToQuery(search));

        [Theory]
        [InlineData("\"published\"", "null", true)]
        [InlineData("\"published\"", "0", true)]
        [InlineData("\"published\"", "[]", true)]
        [InlineData("\"published\"", "\"3\"", false)]
        [InlineData("\"published\"", "{\"id\":3}", false)]
        [InlineData("\"draft\"", "null", false)]
        [InlineData("null", "null", false)]
        public void Only_a_published_clip_without_policy_is_public(string status, string cpp, bool expected) =>
            Assert.Equal(expected, ClipInfo.From(JToken.Parse("{\"id\":1,\"status\":" + status + ",\"cpp\":" + cpp + "}")).IsPublic);
    }

    public class RendererTests
    {
        private const string Clip = "{\"id\":1,\"title\":\"A <b>\\\"title\\\"</b></script>\",\"status\":\"published\",\"length\":90,\"createddate\":\"2026-01-02T03:04:05Z\","
            + "\"transcript\":\"Hi <script>x</script>\",\"thumbnails\":[{\"src\":\"/a.jpg\"},{\"src\":\"/b.jpg\",\"main\":true}],\"chapters\":[{\"title\":\"One\",\"time\":3661}]}";

        [Fact]
        public void A_clip_waits_with_a_poster_and_escapes_everything()
        {
            var html = Render("{\"id\":1,\"showChapters\":true}");
            Assert.Contains("data-bb-src=\"https://demo.bbvms.com/p/default/c/1.js\"", html);
            Assert.Contains("src=\"https://media.example/b.jpg\"", html);
            Assert.Contains("1:01:01", html);
            Assert.DoesNotContain("<b>", html);
            Assert.Contains("Hi &lt;script&gt;x&lt;/script&gt;", html);
        }

        [Fact]
        public void An_eager_clip_is_a_plain_script_with_the_nonce() =>
            Assert.Contains("<script src=\"https://demo.bbvms.com/p/wide/c/1.js\" nonce=\"abc=\"></script>", Render("{\"id\":1,\"playout\":\"wide\",\"lazyLoad\":false}", nonce: "abc="));

        [Fact]
        public void A_bad_nonce_is_left_out() => Assert.DoesNotContain("nonce", Render("{\"id\":1}", nonce: "\"><script>"));

        [Theory]
        [InlineData("\"status\":\"draft\"")]
        [InlineData("\"status\":\"published\",\"cpp\":4")]
        public void A_draft_or_protected_clip_shows_only_the_player(string state)
        {
            var html = Render("{\"id\":1,\"showChapters\":true}", clip: Clip.Replace("\"status\":\"published\"", state));
            Assert.Contains("data-bb-src", html);
            Assert.DoesNotContain("title&quot;", html);
            Assert.DoesNotContain("b.jpg", html);
            Assert.DoesNotContain("Hi ", html);
            Assert.DoesNotContain("One", html);
        }

        [Theory]
        [InlineData("{\"id\":1}")]
        [InlineData("{\"id\":1,\"lazyLoad\":false}")]
        [InlineData("{\"type\":\"channel\",\"id\":1}")]
        [InlineData("{\"type\":\"shorts\",\"id\":1}")]
        public void Without_consent_nothing_loads_from_the_video_host(string value)
        {
            var html = Render(value, change: s => s.RequireConsent = true);
            Assert.Contains("data-bb-consent=\"required\"", html);
            Assert.DoesNotContain(" src=\"https://", html);
        }

        [Fact]
        public void Renders_the_player_when_sapi_is_down()
        {
            var html = new PlayerRenderer(Fakes.Settings, new VideoLibrary(new FakeSapi(), Fakes.Settings)).Render(VideoValue.Parse("{\"id\":1}"), new RenderContext());
            Assert.Contains("data-bb-src=\"https://demo.bbvms.com/p/default/c/1.js\"", html);
        }

        [Fact]
        public void The_iframe_brings_structured_data_that_cannot_close_its_script()
        {
            var html = Render("{\"id\":1}", change: s => s.UseIframe = true);
            var start = html.IndexOf("ld+json\">", StringComparison.Ordinal) + 9;
            var json = html.Substring(start, html.IndexOf("</script>", start, StringComparison.Ordinal) - start);
            Assert.DoesNotContain("<", json);
            var data = JObject.Parse(json);
            Assert.EndsWith("</script>", (string)data["name"]);
            Assert.Equal("PT90S", (string)data["duration"]);
            Assert.Contains("\"uploadDate\":\"2026-01-02T03:04:05Z\"", json);
        }

        [Fact]
        public void The_editor_gets_a_card_and_never_a_player()
        {
            var html = Render("{\"id\":1}", editing: true);
            Assert.Contains("bb-video-card", html);
            Assert.DoesNotContain("<script", html);
        }

        [Fact]
        public void The_output_is_the_same_every_time_so_it_can_be_cached() => Assert.Equal(Render("{\"id\":1}"), Render("{\"id\":1}"));

        [Fact]
        public void Subtitles_lose_their_timing_but_not_their_numbers()
        {
            Assert.Equal("Hello\n\n1984\nwas a book", PlayerRenderer.StripSubtitleTiming("\uFEFF1\r\n00:00:01,000 --> 00:00:02,000\r\nHello\r\n\r\n2\r\n00:00:03,000 --> 00:00:04,000\r\n1984\r\nwas a book\r\n"));
            Assert.Equal("Hello", PlayerRenderer.StripSubtitleTiming("WEBVTT\n\n00:01.000 --> 00:02.000 align:start\nHello"));
        }

        [Fact]
        public void Every_language_has_every_text()
        {
            var keys = VisitorText.Table("en").Keys.OrderBy(k => k);
            foreach (var language in VisitorText.Languages)
            {
                Assert.Equal(keys, VisitorText.Table(language).Keys.OrderBy(k => k));
            }

            Assert.Equal(VisitorText.Table("nl")["playVideo"], VisitorText.Get("playVideo", new CultureInfo("nl-BE")));
            Assert.Equal(VisitorText.Table("en")["playVideo"], VisitorText.Get("playVideo", new CultureInfo("ja-JP")));
        }

        private static string Render(string value, string clip = Clip, string nonce = null, bool editing = false, Action<BlueBillywigSettings> change = null)
        {
            var settings = Fakes.Settings();
            change?.Invoke(settings);
            var sapi = new FakeSapi { ["/sapi/mediaclip/1"] = clip, ["/sapi/publication"] = "{\"defaultMediaAssetPath\":\"https://media.example\"}" };
            return new PlayerRenderer(() => settings, new VideoLibrary(sapi, () => settings))
                .Render(VideoValue.Parse(value), new RenderContext { Culture = new CultureInfo("en"), Nonce = nonce, Editing = editing, AssetPath = "/assets" });
        }
    }

    internal static class Fakes
    {
        public static BlueBillywigSettings Settings() => new BlueBillywigSettings { Publication = "demo", ApiId = "9", ApiSecret = "secret" };
    }

    internal sealed class FakeSapi : Dictionary<string, string>, ISapiClient
    {
        public IDictionary<string, string> LastQuery { get; private set; }

        public SapiResult Get(string path, IDictionary<string, string> query = null, TimeSpan? cacheFor = null)
        {
            this.LastQuery = query;
            return this.TryGetValue(path, out var body) ? SapiResult.Success(200, body) : SapiResult.Failure(0, "Could not reach Blue Billywig.");
        }

        public SapiImage GetImage(string url) => null;
    }
}
