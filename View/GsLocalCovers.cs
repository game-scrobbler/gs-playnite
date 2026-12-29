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
        private DateTime _readAt;

        /// <summary>The cover file of the game with this title, or null.</summary>
        public string? Find(string title) {
            if (DateTime.UtcNow - _readAt > MaxAge) {
                _covers = Read();
                _readAt = DateTime.UtcNow;
            }

            // Playnite can still name a file that is gone, and then the server's cover is needed.
            return (_covers.GetValueOrDefault(Key(title)) ?? _covers.GetValueOrDefault(Key(WithoutYear(title))))?.FirstOrDefault(File.Exists);
        }

        private Dictionary<string, List<string>> Read() {
            var covers = new Dictionary<string, List<string>>();
            var withoutYear = new Dictionary<string, List<string>>();
            try {
                foreach (var game in getGames() ?? []) {
                    var path = game.CoverImage;
                    if (string.IsNullOrEmpty(path) || path.StartsWith("http", StringComparison.OrdinalIgnoreCase) || Key(game.Name) is not { Length: > 0 } key) {
                        continue;
                    }

                    var file = Path.IsPathRooted(path) ? path : getFullPath(path);
                    if (!string.IsNullOrEmpty(file)) {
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

            return covers;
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
