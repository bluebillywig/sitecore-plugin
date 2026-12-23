using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace BlueBillywig.Sitecore.Core.Localization
{
    /// <summary>The texts a visitor sees, one embedded JSON file per language. English is the source and the fallback.</summary>
    public static class VisitorText
    {
        internal static readonly string[] Languages = { "en", "da", "de", "fi", "fr", "nb", "nl", "sv" };

        private static readonly ConcurrentDictionary<string, IDictionary<string, string>> Tables = new ConcurrentDictionary<string, IDictionary<string, string>>();

        public static string Get(string key, CultureInfo culture, string argument = null)
        {
            var text = Lookup(LanguageOf(culture), key) ?? Lookup("en", key) ?? key;
            return argument == null ? text : text.Replace("{0}", argument);
        }

        internal static string LanguageOf(CultureInfo culture)
        {
            var language = (culture ?? CultureInfo.InvariantCulture).TwoLetterISOLanguageName.ToLowerInvariant();
            if (language == "no" || language == "nn")
            {
                language = "nb";
            }

            return Languages.Contains(language) ? language : "en";
        }

        internal static IDictionary<string, string> Table(string language) => Tables.GetOrAdd(language, Load);

        private static string Lookup(string language, string key) =>
            Table(language).TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

        private static IDictionary<string, string> Load(string language)
        {
            using (var stream = typeof(VisitorText).Assembly.GetManifestResourceStream("BlueBillywig.Visitor." + language + ".json"))
            using (var reader = new StreamReader(stream ?? throw new InvalidOperationException("Missing texts for " + language)))
            {
                return JsonConvert.DeserializeObject<Dictionary<string, string>>(reader.ReadToEnd());
            }
        }
    }
}
