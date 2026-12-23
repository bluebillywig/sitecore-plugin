using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace BlueBillywig.Sitecore.Core
{
    /// <summary>The connection and the site-wide defaults. The Sitecore layer fills it from the configuration.</summary>
    public sealed class BlueBillywigSettings
    {
        private static readonly Regex PublicationPattern = new Regex(@"\A[a-z0-9](?:[a-z0-9.-]{0,61}[a-z0-9])?\z", RegexOptions.CultureInvariant);

        /// <summary>
        /// Domains the API may be on. The API token goes to this host with every call and pages load scripts from it, so a typo or a
        /// tampered setting must not point it elsewhere. <c>bbovp.eu</c> is for development.
        /// </summary>
        internal static readonly string[] TrustedDomains = { "bbvms.com", "bluebillywig.eu", "bluebillywig.com", "bbovp.eu" };

        public string Publication { get; set; } = "";

        /// <summary>Only for a publication that is not on <c>{publication}.bbvms.com</c>.</summary>
        public string BaseUrl { get; set; } = "";

        public string ApiId { get; set; } = "";

        public string ApiSecret { get; set; } = "";

        public string DefaultPlayout { get; set; } = "default";

        /// <summary>True renders the player as an iframe instead of the JavaScript embed.</summary>
        public bool UseIframe { get; set; }

        /// <summary>True keeps everything from the player host off the page until the visitor consents.</summary>
        public bool RequireConsent { get; set; }

        /// <summary>Replaces the built-in consent sentence. Plain text.</summary>
        public string ConsentMessage { get; set; } = "";

        public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(5);

        public TimeSpan ClipCache { get; set; } = TimeSpan.FromMinutes(5);

        public bool HasPublication => IsValidPublication(this.Publication);

        /// <summary>True when the API can be called. Without it the player still renders, without poster, transcript and chapters.</summary>
        public bool HasCredentials => this.HasPublication && this.ApiSecret.Length > 0 && int.TryParse(this.ApiId, out _) && this.ResolveBaseUrl() != null;

        public static bool IsValidPublication(string value) => value != null && PublicationPattern.IsMatch(value) && !value.Contains("..");

        /// <summary>The origin without a trailing slash, or null when the publication or <see cref="BaseUrl"/> is not usable.</summary>
        public string ResolveBaseUrl()
        {
            if (string.IsNullOrWhiteSpace(this.BaseUrl))
            {
                return this.HasPublication ? "https://" + this.Publication + ".bbvms.com" : null;
            }

            return Uri.TryCreate(this.BaseUrl.Trim(), UriKind.Absolute, out var uri)
                && uri.Scheme == Uri.UriSchemeHttps
                && uri.IsDefaultPort
                && uri.UserInfo.Length == 0
                && uri.PathAndQuery == "/"
                && uri.Fragment.Length == 0
                && IsTrustedHost(uri.IdnHost)
                    ? "https://" + uri.IdnHost.ToLowerInvariant()
                    : null;
        }

        public static bool IsTrustedHost(string host) =>
            !string.IsNullOrEmpty(host)
            && TrustedDomains.Any(d => host.Equals(d, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + d, StringComparison.OrdinalIgnoreCase));
    }
}
