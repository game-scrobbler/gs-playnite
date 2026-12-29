using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Playnite;

namespace GsPlugin.Tests {
    /// <summary>
    /// Stands in for a running Playnite that shows one language, until disposed. Like Playnite it
    /// answers with a marker when there is no file for the language or no message in it.
    /// </summary>
    internal sealed class PlayniteLanguage : IDisposable {
        private PlayniteLanguage(IPlayniteApi api) => Loc.Api = api;

        public static PlayniteLanguage Use(string languageId) {
            var file = Path.Combine(AppContext.BaseDirectory, "Localization", languageId + ".ftl");
            var api = DispatchProxy.Create<IPlayniteApi, Api>();
            ((Api)(object)api).Messages = File.Exists(file) ? Loc.ParseMessages(File.ReadAllText(file)) : new Dictionary<string, string>();
            return new PlayniteLanguage(api);
        }

        public void Dispose() => Loc.Api = null;

        public class Api : DispatchProxy {
            internal Dictionary<string, string> Messages { get; set; }

            protected override object? Invoke(MethodInfo? method, object?[]? args) {
                if (method!.Name != nameof(IPlayniteApi.GetLocalizedString)) {
                    throw new NotSupportedException(method.Name);
                }

                var id = (string)args![0]!;
                if (!Messages.TryGetValue(id, out var text)) {
                    return $"<!{id}!>";
                }

                var values = args.Length > 1 ? ((string name, object value)[])args[1]! : Array.Empty<(string name, object value)>();
                return values.Aggregate(text, (t, v) => t.Replace($"{{ ${v.name} }}", v.value.ToString()));
            }
        }
    }
}
