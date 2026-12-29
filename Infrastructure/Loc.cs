using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace GsPlugin.Infrastructure {
    /// <summary>
    /// The plugin's texts by name, for code that uses many of them. Reads the same
    /// Localization/*.xaml dictionaries as <see cref="GsLocalization"/>. Without a running
    /// Playnite it reads the English file, so no English text is repeated in code.
    /// </summary>
    internal static partial class Loc {
        internal const string KeyPrefix = "LOCGsPlugin";

        private static readonly Lazy<Dictionary<string, string>> _english = new Lazy<Dictionary<string, string>>(
            () => ReadFile(Path.Combine(PluginFolder, "Localization", "en_US.xaml")));

        /// <summary>Replaces Playnite's dictionaries in tests, which have none.</summary>
        internal static Func<string, string> Lookup { get; set; } = key => GsLocalization.Get(key, string.Empty);

        /// <summary>The language the texts are shown in, such as "de" or "pt-BR".</summary>
        public static string Language => language_code();

        /// <summary>The culture for month and day names, so that they match the language of the text around them.</summary>
        public static CultureInfo Culture {
            get {
                var language = CultureInfo.GetCultureInfo(Language);
                var current = CultureInfo.CurrentCulture;
                return current.TwoLetterISOLanguageName == language.TwoLetterISOLanguageName ? current : language;
            }
        }

        /// <summary>CodeBase, because Location is a temporary copy without the other files in a test run.</summary>
        private static string PluginFolder => Path.GetDirectoryName(new Uri(typeof(Loc).Assembly.CodeBase).LocalPath);

        internal static Dictionary<string, string> ReadFile(string path) {
            XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
            try {
                return XDocument.Load(path).Root.Elements()
                    .Where(e => e.Attribute(xaml + "Key") != null)
                    .ToDictionary(e => (string)e.Attribute(xaml + "Key"), e => e.Value);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) {
                return new Dictionary<string, string>();
            }
        }

        private static string Text(string name, params object[] args) {
            var key = KeyPrefix + name;
            var text = Lookup(key);
            if (string.IsNullOrEmpty(text) && !_english.Value.TryGetValue(key, out text)) {
                return key;
            }

            return args.Length == 0 ? text : string.Format(CultureInfo.CurrentCulture, text, args);
        }
    }
}
