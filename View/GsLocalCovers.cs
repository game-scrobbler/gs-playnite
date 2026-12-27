using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GsPlugin.Infrastructure;
using Playnite;

namespace GsPlugin.View {
    /// <summary>
    /// Finds the covers Playnite already has on disk, so the dashboard does not download them again.
    /// Only pictures come from the local library; every figure still comes from the server.
    /// </summary>
    internal sealed class GsLocalCovers(Func<IEnumerable<Game>?> getGames, Func<string, string> getFullPath) {
        private const string CoverType = "Playnite.DesktopCover";
        private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(1);

        private Dictionary<string, string> _covers = [];
        private DateTime _readAt;

        /// <summary>The cover file of the game with this title, or null.</summary>
        public string? Find(string title) {
            if (DateTime.UtcNow - _readAt > MaxAge) {
                _covers = Read();
                _readAt = DateTime.UtcNow;
            }

            return _covers.GetValueOrDefault(Key(title)) ?? _covers.GetValueOrDefault(Key(WithoutYear(title)));
        }

        private Dictionary<string, string> Read() {
            var covers = new Dictionary<string, string>();
            var withoutYear = new Dictionary<string, string>();
            try {
                foreach (var game in getGames() ?? []) {
                    var path = game.MediaFiles?.FirstOrDefault(f => f.Type == CoverType)?.Path;
                    if (string.IsNullOrEmpty(path) || Key(game.Name) is not { Length: > 0 } key) {
                        continue;
                    }

                    var file = Path.IsPathRooted(path) ? path : getFullPath(path);
                    if (!string.IsNullOrEmpty(file)) {
                        covers.TryAdd(key, file);
                        withoutYear.TryAdd(Key(WithoutYear(game.Name)), file);
                    }
                }

                // A remake and its original can differ only in the year, so an exact title goes first.
                foreach (var (key, file) in withoutYear) {
                    covers.TryAdd(key, file);
                }
            }
            catch (Exception ex) {
                // The library can change while it is read. The dashboard works without covers.
                GsLogger.Warn($"Could not read the local covers: {ex.Message}");
            }

            return covers;
        }

        /// <summary>Some stores add the year: "Beneath a Steel Sky (1994)".</summary>
        private static string WithoutYear(string? title) => Regex.Replace(title ?? string.Empty, @"\s*\([0-9]{4}\)\s*$", string.Empty);

        /// <summary>Stores spell titles differently in case, punctuation and trademark signs.</summary>
        private static string Key(string? title) =>
            string.Concat((title ?? string.Empty).Where(char.IsLetterOrDigit)).ToUpperInvariant();
    }
}
