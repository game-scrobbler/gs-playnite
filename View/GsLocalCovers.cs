#nullable enable annotations
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GsPlugin.Infrastructure;
using Playnite.SDK.Models;

namespace GsPlugin.View {
    /// <summary>
    /// Finds the covers Playnite already has on disk, so the dashboard does not download them again.
    /// Only pictures come from the local library; every figure still comes from the server.
    /// </summary>
    internal sealed class GsLocalCovers(Func<IEnumerable<Game>?> getGames, Func<string, string> getFullPath) {
        private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(1);

        /// <summary>The cover files by title. Two entries can have the same title, for example from two stores.</summary>
        private Dictionary<string, List<string>> _covers = [];

        /// <summary>The title and cover file of each entry, by Playnite ID.</summary>
        private Dictionary<string, (string title, string file)> _entries = [];
        private DateTime _readAt;

        /// <summary>The cover file of the game, or null.</summary>
        /// <param name="title">Used when no entry in <paramref name="ids"/> has a cover.</param>
        /// <param name="ids">The Playnite IDs of the game, when they are known. They go first, because titles differ between stores.</param>
        public string? Find(string title, IReadOnlyList<string>? ids = null) {
            if (DateTime.UtcNow - _readAt > MaxAge) {
                (_covers, _entries) = Read();
                _readAt = DateTime.UtcNow;
            }

            // Playnite can still name a file that is gone, and then the server's cover is needed.
            var own = (ids ?? []).Where(_entries.ContainsKey).Select(id => _entries[id]).Where(e => File.Exists(e.file)).ToList();
            if (own.Count > 0) {
                // Editions of one game can have different covers.
                var same = own.FindIndex(e => Key(e.title) == Key(title));
                if (same < 0) {
                    same = own.FindIndex(e => Key(WithoutYear(e.title)) == Key(WithoutYear(title)));
                }

                return own[Math.Max(same, 0)].file;
            }

            return (_covers.GetValueOrDefault(Key(title)) ?? _covers.GetValueOrDefault(Key(WithoutYear(title))))?.FirstOrDefault(File.Exists);
        }

        private (Dictionary<string, List<string>> covers, Dictionary<string, (string title, string file)> entries) Read() {
            var entries = new Dictionary<string, (string title, string file)>(StringComparer.OrdinalIgnoreCase);
            var covers = new Dictionary<string, List<string>>();
            var withoutYear = new Dictionary<string, List<string>>();
            try {
                foreach (var game in getGames() ?? []) {
                    var path = game.CoverImage;
                    if (string.IsNullOrEmpty(path) || path.StartsWith("http", StringComparison.OrdinalIgnoreCase)) {
                        continue;
                    }

                    var file = Path.IsPathRooted(path) ? path : getFullPath(path);
                    if (string.IsNullOrEmpty(file)) {
                        continue;
                    }

                    entries[game.Id.ToString()] = (game.Name, file);
                    if (Key(game.Name) is { Length: > 0 } key) {
                        Add(covers, key, file);
                        Add(withoutYear, Key(WithoutYear(game.Name)), file);
                    }
                }

                // A remake and its original can differ only in the year, so an exact title goes first.
                foreach (var (key, files) in withoutYear) {
                    covers.TryAdd(key, files);
                }
            }
            catch (Exception ex) {
                // The library can change while it is read. The dashboard works without covers.
                GsLogger.Warn($"Could not read the local covers: {ex.Message}");
            }

            return (covers, entries);
        }

        private static void Add(Dictionary<string, List<string>> covers, string key, string file) {
            if (!covers.TryGetValue(key, out var files)) {
                covers[key] = files = [];
            }

            files.Add(file);
        }

        /// <summary>Some stores add the year: "Beneath a Steel Sky (1994)".</summary>
        internal static string WithoutYear(string? title) {
            var text = (title ?? string.Empty).TrimEnd();
            return text.Length >= 6 && text[^6] == '(' && text[^1] == ')' && text[^5..^1].All(c => c is >= '0' and <= '9')
                ? text[..^6].TrimEnd()
                : text;
        }

        /// <summary>Stores spell titles differently in case, punctuation and trademark signs.</summary>
        private static string Key(string? title) =>
            string.Concat((title ?? string.Empty).Where(char.IsLetterOrDigit)).ToUpperInvariant();
    }
}
