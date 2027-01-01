using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Playnite.SDK;

namespace GsPlugin.Services {
    /// <summary>
    /// Retrieves per-game achievement data from SuccessStory by reading its on-disk JSON files.
    /// Each game's achievements are stored in {ExtensionsDataPath}/{PluginGuid}/SuccessStory/{GameId}.json.
    /// All methods return null if SuccessStory is not installed or the game has no data.
    /// </summary>
    public class GsSuccessStoryHelper : AchievementProviderBase {
        private static readonly Guid SuccessStoryId = new Guid(
            "cebe6d32-8c46-4459-b993-5a5189d60788"
        );

        private readonly string _dataPath;

        public GsSuccessStoryHelper(IPlayniteAPI api) : base(SuccessStoryId, api) {
            _dataPath = ResolveDataPath(api.Paths.ExtensionsDataPath);
        }

        internal GsSuccessStoryHelper(string dataPathOverride) : base(SuccessStoryId, null) {
            _dataPath = dataPathOverride;
        }

        internal const string Name = "SuccessStory";
        public override string ProviderName => Name;

        protected override bool HasLocalData => _dataPath != null && Directory.Exists(_dataPath);

        protected override string ReadDataStamp() {
            // A sum, because the order of the files is not fixed. The newest time alone would miss
            // a change while any file has a time in the future.
            long count = 0, files = 0;
            foreach (var file in new DirectoryInfo(_dataPath).EnumerateFiles("*.json")) {
                count++;
                files = unchecked(files + (((((file.Name.GetHashCode() * 397L) ^ file.Length) * 397L) ^ file.LastWriteTimeUtc.Ticks) * 397L));
            }

            return $"{count}:{files}";
        }

        public override (int unlocked, int total)? GetCounts(Guid gameId) {
            var achievements = GetAchievements(gameId);
            if (achievements == null || achievements.Count == 0) return null;
            return (achievements.Count(a => a.IsUnlocked), achievements.Count);
        }

        protected override List<AchievementItem> ReadAchievementsCore(Guid gameId) {
            if (_dataPath == null || !Directory.Exists(_dataPath)) return null;

            var filePath = Path.Combine(_dataPath, $"{gameId}.json");
            if (!File.Exists(filePath)) return null;

            // Read as text and parse the string overload. JsonDocument.Parse(byte[]) /
            // Parse(ReadOnlyMemory<byte>) is missing from older System.Text.Json builds
            // that another Playnite extension may already have loaded into this AppDomain
            // (GS-PLAYNITE-PE). Parse(string) has existed since 4.6.0.
            string json;
            using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read,
                       FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true)) {
                json = reader.ReadToEnd();
            }

            using (var doc = JsonDocument.Parse(json)) {
                var root = doc.RootElement;

                if (root.TryGetProperty("IsIgnored", out var ignored) && ignored.GetBoolean())
                    return null;

                if (!root.TryGetProperty("Items", out var items) || items.ValueKind != JsonValueKind.Array)
                    return null;

                var result = new List<AchievementItem>();
                foreach (var item in items.EnumerateArray()) {
                    var name = item.TryGetProperty("Name", out var n) ? n.GetString() : null;
                    var description = item.TryGetProperty("Description", out var d) ? d.GetString() : null;

                    DateTime? dateUnlocked = null;
                    if (item.TryGetProperty("DateUnlocked", out var du) && du.ValueKind != JsonValueKind.Null) {
                        if (du.TryGetDateTime(out var parsed)
                            && parsed > DateTime.MinValue && parsed.Year > 1) {
                            dateUnlocked = parsed;
                        }
                    }

                    float? rarityPercent = null;
                    if (item.TryGetProperty("Percent", out var pct) && pct.ValueKind == JsonValueKind.Number) {
                        rarityPercent = (float)pct.GetDouble();
                    }

                    bool isUnlocked = dateUnlocked.HasValue;

                    result.Add(new AchievementItem {
                        Name = name,
                        Description = description,
                        DateUnlocked = isUnlocked ? dateUnlocked : null,
                        IsUnlocked = isUnlocked,
                        RarityPercent = rarityPercent
                    });
                }

                return result.Count > 0 ? result : null;
            }
        }

        /// <summary>
        /// Wording for the failure types these file reads distinguish; null means the
        /// generic "{operation} failed" message applies.
        /// </summary>
        protected override string DescribeAchievementReadFailure(Exception ex) {
            if (ex is JsonException) return "JSON parse error";
            if (ex is IOException) return "File read error";
            if (ex is MissingMethodException) return "Incompatible JSON parser";
            return null;
        }

        private static string ResolveDataPath(string extensionsDataPath) {
            if (string.IsNullOrEmpty(extensionsDataPath)) return null;

            // SuccessStory stores data under {pluginGuid}/SuccessStory/{gameId}.json
            var path = Path.Combine(extensionsDataPath, SuccessStoryId.ToString(), "SuccessStory");
            if (Directory.Exists(path)) return path;

            return path;
        }
    }
}
