using System;
using System.Globalization;
using System.Web;
using BlueBillywig.Sitecore.Core;
using BlueBillywig.Sitecore.Core.Embedding;
using BlueBillywig.Sitecore.Core.Library;
using BlueBillywig.Sitecore.Core.Sapi;
using Sitecore.Diagnostics;
using SitecoreSettings = Sitecore.Configuration.Settings;

namespace BlueBillywig.Sitecore.Configuration
{
    /// <summary>
    /// The module's services, one set per process. Sitecore creates fields, dialogs and commands by reflection, so there is nothing to
    /// inject into.
    /// </summary>
    public static class BlueBillywigContext
    {
        /// <summary>
        /// A site with a strict content security policy puts its nonce here (in <c>HttpContext.Items</c>) before the page renders. Turn
        /// off HTML caching for the rendering then: a cached nonce is an old one.
        /// </summary>
        public const string NonceItem = "BlueBillywig.CspNonce";

        public const string FieldTypeKey = "blue billywig video";
        public const string EditorPath = "/sitecore%20modules/Shell/BlueBillywig";
        public const string AssetPath = "/sitecore%20modules/Web/BlueBillywig";

        private static readonly SapiClient Client = new SapiClient(ReadSettings, WriteLog);

        public static VideoLibrary Library { get; } = new VideoLibrary(Client, ReadSettings);

        public static PlayerRenderer Renderer { get; } = new PlayerRenderer(ReadSettings, Library);

        public static BlueBillywigSettings ReadSettings() => new BlueBillywigSettings
        {
            Publication = Read("Publication").ToLowerInvariant(),
            BaseUrl = Read("BaseUrl"),
            ApiId = Read("ApiId"),
            ApiSecret = Read("ApiSecret"),
            DefaultPlayout = Read("DefaultPlayout"),
            UseIframe = Read("EmbedType").Equals("iframe", StringComparison.OrdinalIgnoreCase),
            RequireConsent = SitecoreSettings.GetBoolSetting("BlueBillywig.RequireConsent", false),
            ConsentMessage = Read("ConsentMessage"),
            Timeout = TimeSpan.FromSeconds(Clamp(SitecoreSettings.GetIntSetting("BlueBillywig.TimeoutSeconds", 5), 1, 60)),
            ClipCache = TimeSpan.FromSeconds(Clamp(SitecoreSettings.GetIntSetting("BlueBillywig.CacheSeconds", 300), 1, 86400)),
        };

        public static RenderContext CreateRenderContext(CultureInfo culture, bool editing) => new RenderContext
        {
            Culture = culture,
            Editing = editing,
            AssetPath = AssetPath,
            Nonce = HttpContext.Current?.Items[NonceItem] as string,
        };

        private static string Read(string name) => SitecoreSettings.GetSetting("BlueBillywig." + name, string.Empty).Trim();

        private static int Clamp(int value, int min, int max) => Math.Max(min, Math.Min(max, value));

        private static void WriteLog(string message, Exception exception)
        {
            if (exception == null)
            {
                Log.Warn(message, typeof(BlueBillywigContext));
            }
            else
            {
                Log.Warn(message, exception, typeof(BlueBillywigContext));
            }
        }
    }
}
