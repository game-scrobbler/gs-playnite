using System;
using System.IO;
using System.Text.RegularExpressions;
using GsPlugin.Infrastructure;

namespace GsPlugin.Tests {
    /// <summary>Stands in for the texts of a running Playnite, until disposed.</summary>
    internal sealed class PlayniteLanguage : IDisposable {
        private readonly Func<string, string> _previous = Loc.Lookup;

        private PlayniteLanguage(Func<string, string> lookup) => Loc.Lookup = lookup;

        /// <summary>Shows one language. Like in Playnite, a text is missing when there is no file for it.</summary>
        public static PlayniteLanguage Use(string languageId) {
            var texts = Loc.ReadFile(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Localization", languageId + ".xaml"));
            return new PlayniteLanguage(key => texts.TryGetValue(key, out var text) ? text : string.Empty);
        }

        public static PlayniteLanguage Use(Func<string, string> lookup) => new PlayniteLanguage(lookup);

        /// <summary>Shows the name of every text instead, such as "hub_copy".</summary>
        public static PlayniteLanguage UseNames() => new PlayniteLanguage(key => {
            var name = Regex.Replace(key.Substring(Loc.KeyPrefix.Length), "(?<!^)(?=[A-Z])|(?<=[A-Za-z])(?=[0-9])", "_").ToLowerInvariant();
            return name == nameof(Loc.language_code) ? "en" : name;
        });

        public void Dispose() => Loc.Lookup = _previous;
    }
}
