using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BlueBillywig.Sitecore.Core.Sapi
{
    /// <summary>The answer of one call. <see cref="Error"/> is safe to show to an editor; SAPI's own error text only goes to the log.</summary>
    public sealed class SapiResult
    {
        public bool Ok { get; private set; }

        public int StatusCode { get; private set; }

        public JToken Json { get; private set; }

        public string Body { get; private set; } = "";

        public string Error { get; private set; } = "";

        public static SapiResult Success(int status, string body) => new SapiResult { Ok = true, StatusCode = status, Body = body, Json = Parse(body) };

        public static SapiResult Failure(int status, string error) => new SapiResult { StatusCode = status, Error = error };

        private static JToken Parse(string body)
        {
            try
            {
                // Dates stay text: SAPI's own format is what the page and the JSON-LD need.
                return JsonConvert.DeserializeObject<JToken>(body, new JsonSerializerSettings { DateParseHandling = DateParseHandling.None });
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    public interface ISapiClient
    {
        /// <summary>Never throws: a failure is a result with <see cref="SapiResult.Ok"/> false.</summary>
        SapiResult Get(string path, IDictionary<string, string> query = null, TimeSpan? cacheFor = null);

        /// <summary>An image from the publication's media host, or null. No API token is sent.</summary>
        SapiImage GetImage(string url);
    }

    public sealed class SapiImage
    {
        public byte[] Content { get; set; }

        public string ContentType { get; set; }
    }

    /// <summary>
    /// The only code that talks to SAPI, and it only reads. Calls are synchronous because Sitecore's renderField pipeline is.
    /// Cached calls are the ones a page makes. When one of them fails it is not repeated for a short time, and when Blue Billywig cannot be
    /// reached at all the others are skipped too, so an outage costs a page one timeout and not one per video.
    /// </summary>
    public sealed class SapiClient : ISapiClient
    {
        internal static readonly TimeSpan FailureCache = TimeSpan.FromSeconds(30);
        private const string Unreachable = "Could not reach Blue Billywig.";
        private const int MaxCacheEntries = 2000;
        private const long MaxImageBytes = 5 * 1024 * 1024;
        private const long MaxResponseBytes = 10 * 1024 * 1024;

        // One for the process: a client per call would exhaust sockets. No redirects: the token header would go along to the new host.
        private static readonly HttpClient SharedHttp = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };

        private readonly Func<BlueBillywigSettings> settings;
        private readonly HttpClient http;
        private readonly Action<string, Exception> log;
        private readonly Func<DateTimeOffset> clock;
        private readonly ConcurrentDictionary<string, CacheEntry> cache = new ConcurrentDictionary<string, CacheEntry>(StringComparer.Ordinal);
        private long unreachableUntilTicks;

        public SapiClient(Func<BlueBillywigSettings> settings, Action<string, Exception> log = null, HttpClient http = null, Func<DateTimeOffset> clock = null)
        {
            this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
            this.log = log ?? ((message, exception) => { });
            this.http = http ?? SharedHttp;
            this.clock = clock ?? (() => DateTimeOffset.UtcNow);
        }

        public SapiResult Get(string path, IDictionary<string, string> query = null, TimeSpan? cacheFor = null)
        {
            var current = this.settings();
            if (!current.HasCredentials)
            {
                return SapiResult.Failure(0, "Blue Billywig is not configured. Set the publication, API ID and API secret.");
            }

            var url = current.ResolveBaseUrl() + path + ToQueryString(query);
            if (cacheFor == null)
            {
                return this.Send(current, url, path);
            }

            var now = this.clock();
            var key = current.ApiId + "|" + url;
            if (this.cache.TryGetValue(key, out var hit) && hit.Expires > now)
            {
                return hit.Result;
            }

            if (now.UtcTicks < Interlocked.Read(ref this.unreachableUntilTicks))
            {
                return SapiResult.Failure(0, Unreachable);
            }

            var result = this.Send(current, url, path);
            // Counted from the end of the call: a timeout can be longer than the time a failure is remembered.
            now = this.clock();
            if (result.StatusCode == 0)
            {
                Interlocked.Exchange(ref this.unreachableUntilTicks, (now + FailureCache).UtcTicks);
            }

            if (this.cache.Count >= MaxCacheEntries)
            {
                this.Trim(now);
            }

            this.cache[key] = new CacheEntry(result, now + (result.Ok ? cacheFor.Value : FailureCache));
            return result;
        }

        public SapiImage GetImage(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                return null;
            }

            try
            {
                return Run(async token =>
                {
                    using (var request = new HttpRequestMessage(HttpMethod.Get, uri))
                    using (var response = await this.http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                    {
                        var type = response.Content?.Headers.ContentType?.MediaType ?? "";
                        // SVG can carry script and is served from the editor's own origin, so only bitmap types pass.
                        if (!response.IsSuccessStatusCode || !new[] { "image/jpeg", "image/png", "image/webp", "image/gif", "image/avif" }.Contains(type))
                        {
                            return null;
                        }

                        await response.Content.LoadIntoBufferAsync(MaxImageBytes).ConfigureAwait(false);
                        return new SapiImage { ContentType = type, Content = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false) };
                    }
                }, this.settings().Timeout);
            }
            catch (Exception exception) when (exception is HttpRequestException || exception is OperationCanceledException)
            {
                this.log("Blue Billywig: could not load a thumbnail", exception);
                return null;
            }
        }

        private SapiResult Send(BlueBillywigSettings current, string url, string path)
        {
            try
            {
                return Run(async token =>
                {
                    using (var request = new HttpRequestMessage(HttpMethod.Get, url))
                    {
                        request.Headers.TryAddWithoutValidation("rpctoken", RpcToken.Create(current.ApiId, current.ApiSecret, this.clock()));
                        request.Headers.TryAddWithoutValidation("Accept", "application/json");
                        using (var response = await this.http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                        {
                            await response.Content.LoadIntoBufferAsync(MaxResponseBytes).ConfigureAwait(false);
                            var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                            var status = (int)response.StatusCode;
                            if (response.IsSuccessStatusCode)
                            {
                                return SapiResult.Success(status, body);
                            }

                            this.log("Blue Billywig: GET " + path + " returned " + status + ": " + (body.Length > 500 ? body.Substring(0, 500) : body), null);
                            return SapiResult.Failure(status, status == 401 || status == 403
                                ? "Blue Billywig refused the API key. Check the API ID, the secret and the server clock."
                                : "Blue Billywig answered with an error (" + status + ").");
                        }
                    }
                }, current.Timeout);
            }
            catch (Exception exception) when (exception is HttpRequestException || exception is OperationCanceledException)
            {
                this.log("Blue Billywig: GET " + path + " failed", exception);
                return SapiResult.Failure(0, Unreachable);
            }
        }

        // Task.Run leaves ASP.NET's synchronization context, so blocking on the result cannot deadlock the request.
        private static T Run<T>(Func<CancellationToken, Task<T>> action, TimeSpan timeout)
        {
            using (var source = new CancellationTokenSource(timeout))
            {
                var token = source.Token;
                return Task.Run(async () =>
                {
                    var work = action(token);
                    // LoadIntoBufferAsync has no token on .NET Framework, so a stalled body is cut off here.
                    if (await Task.WhenAny(work, Task.Delay(Timeout.Infinite, token)).ConfigureAwait(false) != work)
                    {
                        _ = work.ContinueWith(t => t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                        throw new OperationCanceledException("Timed out.");
                    }

                    return await work.ConfigureAwait(false);
                }).GetAwaiter().GetResult();
            }
        }

        private static string ToQueryString(IDictionary<string, string> query) =>
            query == null || query.Count == 0
                ? ""
                : "?" + string.Join("&", query.Select(p => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(p.Value ?? "")));

        private void Trim(DateTimeOffset now)
        {
            foreach (var pair in this.cache.Where(p => p.Value.Expires <= now).ToList())
            {
                this.cache.TryRemove(pair.Key, out _);
            }

            if (this.cache.Count >= MaxCacheEntries)
            {
                this.cache.Clear();
            }
        }

        private sealed class CacheEntry
        {
            public CacheEntry(SapiResult result, DateTimeOffset expires)
            {
                this.Result = result;
                this.Expires = expires;
            }

            public SapiResult Result { get; }

            public DateTimeOffset Expires { get; }
        }
    }
}
