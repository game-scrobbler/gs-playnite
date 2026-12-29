using System;
using GsPlugin.Api;
using GsPlugin.View;
using Xunit;

namespace GsPlugin.Tests {
    [Collection("StaticManagerTests")]
    public class GsGameStatsTests {
        [Fact]
        public void Format_ListsWhatTheServerKnows() {
            using (PlayniteLanguage.Use("en_US")) {
                var text = GsGameStats.Format("Celeste", new GameDataRes {
                    success = true,
                    game = new GameDataDto {
                        playtime_sec = 7200,
                        play_count = 4,
                        completion_status_name = "Beaten",
                        achievement_count_unlocked = 3,
                        achievement_count_total = 25
                    }
                });

                Assert.Equal(string.Join(Environment.NewLine,
                    "Celeste", "", "Playtime: 2 h", "Times played: 4", "Completion status: Beaten", "Achievements: 3 of 25"), text);
            }
        }

        [Fact]
        public void Format_LeavesOutWhatIsMissing() {
            using (PlayniteLanguage.Use("en_US")) {
                var text = GsGameStats.Format("Celeste", new GameDataRes { success = true, game = new GameDataDto() });

                Assert.Equal(string.Join(Environment.NewLine, "Celeste", "", "Playtime: 0 h", "Times played: 0"), text);
            }
        }

        [Fact]
        public void Format_TellsAFailureFromAGameThatIsNotSynced() {
            using (PlayniteLanguage.UseNames()) {
                Assert.Equal("game_stats_unavailable", GsGameStats.Format("Celeste", null));
                Assert.Equal("game_stats_not_synced", GsGameStats.Format("Celeste", new GameDataRes { success = true, reason = "not_synced" }));
            }
        }
    }
}
