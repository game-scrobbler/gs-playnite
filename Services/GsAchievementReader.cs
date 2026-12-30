using System;
using System.Collections.Generic;
using System.Linq;
using GsPlugin.Api;
using Playnite;

namespace GsPlugin.Services {
    /// <summary>
    /// Reads the achievements Playnite 11 stores in its own library, from any source that
    /// imported them.
    /// </summary>
    public sealed class GsAchievementReader {
        private static readonly ILogger _logger = LogManager.GetLogger<GsAchievementReader>();
        private readonly Func<IEnumerable<GameAchievement>> _getAll;

        /// <param name="getAll">
        /// Returns every achievement of the library. Playnite does not keep this collection in
        /// memory, so one enumeration reads all of it from the database: call it once per sync,
        /// never once per game.
        /// </param>
        public GsAchievementReader(Func<IEnumerable<GameAchievement>> getAll) {
            _getAll = getAll;
        }

        /// <summary>
        /// All achievements by Playnite game ID. Games without achievements have no entry.
        /// Null means the data could not be read, which callers must never treat as "no
        /// achievements": that would delete what the server already holds.
        /// </summary>
        public Dictionary<string, List<AchievementItemDto>>? ReadAll() {
            try {
                List<GameAchievement> all;
                try {
                    all = _getAll().ToList();
                }
                catch (InvalidOperationException ex) {
                    _logger.Warn(ex, "Achievements changed while they were read; retrying once");
                    all = _getAll().ToList();
                }

                return all
                    .Where(a => !string.IsNullOrEmpty(a?.GameId) && !string.IsNullOrWhiteSpace(a.Name))
                    .GroupBy(a => a.GameId!)
                    .ToDictionary(game => game.Key, game => ToDtos(game));
            }
            catch (Exception ex) {
                _logger.Error(ex, "Could not read achievements from the Playnite library");
                return null;
            }
        }

        /// <summary>
        /// The server identifies an achievement by its name within a game, so entries that share a
        /// name become one. An unlocked entry wins, and the order is fixed so that the same data
        /// always gives the same payload.
        /// </summary>
        private static List<AchievementItemDto> ToDtos(IEnumerable<GameAchievement> achievements) =>
            achievements
                .GroupBy(a => a.Name!, StringComparer.Ordinal)
                .Select(sameName => ToDto(sameName
                    .OrderByDescending(a => a.UnlockDate.HasValue)
                    .ThenBy(a => a.AchievementId, StringComparer.Ordinal)
                    .First()))
                .OrderBy(a => a.name, StringComparer.Ordinal)
                .ToList();

        private static AchievementItemDto ToDto(GameAchievement a) => new AchievementItemDto {
            name = a.Name!,
            description = a.Description!,

            // Playnite has no separate flag: its own UI also shows an achievement as unlocked
            // exactly when it has an unlock date.
            is_unlocked = a.UnlockDate.HasValue,
            date_unlocked = a.UnlockDate?.UtcDateTime,

            // Percent of players, where 0 is what a source without rarity data leaves behind.
            rarity_percent = a.Rarity > 0 && a.Rarity <= 100 ? (float)a.Rarity : null
        };
    }
}
