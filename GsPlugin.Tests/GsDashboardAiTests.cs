using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using GsPlugin.View;
using Playnite;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>The Dossier, Roast, Recommendations and Wrapped pages.</summary>
    public partial class GsDashboardTests {
        private const string FullYear = """
            {"year":2026,"availableYears":[2026,2024],"aiNarrative":"**Big** year","data":{"totalPlaytimeHours":100,"uniqueGamesPlayed":9,"totalSessions":50,"newGamesAdded":5,"newGamesAddedReliable":false,
             "personaId":"devotee","personaEvidence":[{"kind":"topGameShare","value":60,"label":"Hades"},{"kind":"nightShare","value":40}],"mostActiveMonth":"March",
             "topGames":[{"title":"Hades","gameId":8,"playtimeHours":60},{"title":"Portal","gameId":7,"playtimeHours":20},{"title":"Celeste","playtimeHours":10}],
             "monthlyPlaytime":[{"month":1,"playtimeHours":40},{"month":3,"playtimeHours":60},{"month":13,"playtimeHours":9}],"monthlyGames":[{"month":3,"games":[{"title":"Hades"}]}],
             "gameAge":{"age":7,"oldest":{"title":"Portal","releaseYear":2007}},"hiddenGem":{"title":"Celeste","players":3},
             "brags":[{"kind":"hours","topPct":4,"beatPct":96,"value":100}],"longestSessionHours":9,"longestSessionGame":"Hades"}}
            """;

        private static List<string> Saved(FakeHub hub) =>
            hub.Requests.Where(r => r.request.StartsWith("PUT", StringComparison.Ordinal)).Select(r => r.body).ToList();

        [Fact]
        public async Task Wrapped_TellsAStoryThatAsksBeforeItShows() {
            var hub = Hub();
            hub.Answers["hub/wrapped"] = FullYear;
            var content = await LoadAsync(hub, "wrapped");

            var story = content.Blocks.OfType<HubStory>().Single();
            var question = story.Slides.First(s => s.Overline == LocId.hub_story_top_game).Quiz!;
            Assert.Equal(["Celeste", "Hades", "Portal"], question.Options.Order());
            Assert.Equal("Hades", question.Options[question.Answer]);
            Assert.All(story.Slides.Where(s => s.Quiz != null), s => Assert.Equal(3, s.Quiz!.Options.Distinct().Count()));
            Assert.Equal(["2026", "2024"], content.Filters.Single(f => f.Key == "year").Options.Select(o => o.Value));
        }

        [Fact]
        public async Task WrappedReport_LeavesOutAnUnreliableCount() {
            var hub = Hub();
            hub.Answers["hub/wrapped"] = FullYear;
            var content = await LoadAsync(hub, "wrapped", Query("view", "report"));

            Assert.DoesNotContain(content.Blocks.OfType<HubTiles>().Single().Tiles, t => t.Label == LocId.hub_wrapped_new_games);
            var months = content.Blocks.OfType<HubRows>().Single(r => r.Title == LocId.hub_wrapped_months).Rows;
            Assert.Equal(2, months.Count);
            Assert.Equal("Hades", months[1].Game);
            Assert.Contains(content.Blocks, b => b is HubMarkdown);
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("""{"quick":{"isPrivateProfile":true,"libraryHours":90,"libraryTopGames":[{"title":"Hades","gameId":8,"allTimeHours":50}]}}""")]
        public async Task Wrapped_WorksWithoutSessions(string data) {
            var hub = Hub();
            hub.Answers["hub/wrapped"] = $$"""{"year":2026,"data":{{data}}}""";
            foreach (var view in new[] { "story", "report" }) {
                Assert.Contains((await LoadAsync(hub, "wrapped", Query("view", view))).Blocks, b => b is HubText or HubStory or HubStart);
            }
        }

        [Fact]
        public async Task WrappedMonth_ShowsAndAddsGoals() {
            var hub = Hub();
            hub.Answers["hub/wrapped"] = """{"earliestMonth":"2026-01","current":{"hours":12,"sessions":3},"previous":{"hours":10}}""";
            hub.Answers["hub/workspace"] = """{"revision":3,"value":{"version":1,"goals":[{"id":"a","title":"Play more","metric":"hours","target":10,"month":"2026-02","source":null},{"id":"b","title":"Other","metric":"hours","target":10,"month":"2026-01","source":null}]}}""";
            var query = Query("view", "month");
            query.Set("month", "2026-02");
            var content = await LoadAsync(hub, "wrapped", query);

            var goal = Assert.Single(content.Blocks.OfType<HubRows>().Single(r => r.Title == LocId.hub_goals).Rows);
            Assert.Equal(1.2, goal.Progress);
            Assert.Equal(LocId.hub_goals_reached, goal.Detail);

            var form = content.Blocks.OfType<HubForm>().Single();
            Assert.Equal(LocId.hub_goals_invalid, await form.Submit.Run(CancellationToken.None));
            Assert.Empty(Saved(hub));
            form.Fields[0].Text = "Ten sessions";
            form.Fields[1].Text = "sessions";
            Assert.Null(await form.Submit.Run(CancellationToken.None));
            var saved = JsonDocument.Parse(Saved(hub).Single()).RootElement;
            Assert.Equal(3, saved.GetProperty("revision").GetInt32());
            Assert.Equal(3, saved.GetProperty("value").GetProperty("goals").GetArrayLength());
            Assert.Equal("2026-02", saved.GetProperty("value").GetProperty("goals")[2].GetProperty("month").GetString());
        }

        [Fact]
        public async Task WrappedCard_SendsTheChosenOptions() {
            var hub = Hub();
            hub.Answers["hub/wrapped"] = FullYear;
            var query = new HubQuery();
            var save = (await LoadAsync(hub, "wrapped", query)).Blocks.OfType<HubButtons>().First().Actions.Single(a => a.Label == LocId.hub_share_save_card);
            await save.Run(CancellationToken.None);
            var form = (await query.Current.Load!(hub, query.Current, CancellationToken.None)).Blocks.OfType<HubForm>().Single();
            form.Fields[0].Text = "square";
            form.Fields[2].Text = "7";

            var ask = GsHubShell.AskSavePath;
            GsHubShell.AskSavePath = _ => "unused";
            try {
                await form.Submit.Run(CancellationToken.None);
                form.Fields[1].Text = "identity";
                await form.Submit.Run(CancellationToken.None);
            }
            finally {
                GsHubShell.AskSavePath = ask;
            }

            Assert.Equal(["DOWNLOAD hub/wrapped/card?year=2026&format=square&goty=7", "DOWNLOAD hub/wrapped/card?year=2026&format=square&kind=identity"],
                hub.Requests.Where(r => r.request.StartsWith("DOWNLOAD", StringComparison.Ordinal)).Select(r => r.request));
        }

        [Fact]
        public void Story_ShowsEverySlide() => RunOnSta(async () => {
            var hub = Hub();
            hub.Answers["hub/wrapped"] = FullYear;
            var story = (await LoadAsync(hub, "wrapped")).Blocks.OfType<HubStory>().Single();
            var view = new HubStoryView { Data = story };
            for (var i = 0; i < story.Slides.Count; i++) {
                Assert.Equal(i, view.Position);
                if (view.AsksQuestion) {
                    view.Answer(0);
                    Assert.False(view.AsksQuestion);
                }

                await RenderAsync(view);
                view.Move(1);
            }

            Assert.Equal(story.Slides.Count - 1, view.Position);
        });

        [Fact]
        public void Dossier_IsABoardThatCanBeRead() => RunOnSta(async () => {
            var hub = Hub();
            hub.Answers["hub/dossier/latest"] = """
                {"dossier":"# Report","generatedAt":"2026-03-20T10:00:00Z","nextRefreshAt":"2098-01-01T00:00:00Z","boardData":{
                 "notes":[{"id":"a","type":"game-poster","gameTitle":"Hades","gameId":8,"rotation":90},{"id":"b","type":"text-note","title":"Clue","content":"Plays at night"},{"type":"text-note"}],
                 "connections":[{"from":"a","to":"b"},{"from":"a","to":"gone"}]}}
                """;
            var content = await LoadAsync(hub, "dossier");
            Assert.DoesNotContain(content.Blocks.OfType<HubButtons>().SelectMany(b => b.Actions), a => a.IsGeneration);
            var board = content.Blocks.OfType<HubBoard>().Single();
            Assert.Equal(["a", "b"], board.Notes.Select(n => n.Id));
            Assert.Equal("Hades", Assert.Single(content.Covers, c => c.IsGame).Title);

            var view = new HubBoardView { Data = board };
            await RenderAsync(view);
            Assert.False(view.IsEnlarged);
            view.Enlarge("b");
            Assert.True(view.IsEnlarged);
            view.Tidy();
            Assert.NotEmpty(view.ToPng());

            var report = await LoadAsync(hub, "dossier", Query("view", "report"));
            Assert.Equal("# Report", report.Blocks.OfType<HubPaper>().Single().Text);
        });

        [Fact]
        public async Task Recommendations_HideWhatTheUserTurnedDown() {
            var hub = Hub();
            hub.Answers["hub/ai-recommendations"] = """{"data":{"recommendations":[{"title":"Dead Cells","igdb_id":11},{"title":"Celeste","igdb_id":12},{"title":"Portal","igdb_id":13},{"title":"Doom","igdb_id":14}]}}""";
            hub.Answers["hub/workspace"] = """
                {"revision":1,"value":{"version":1,"entries":[{"igdbId":11,"title":"Dead Cells","action":"not_for_me","until":null},{"igdbId":13,"title":"Portal","action":"interested","until":null},{"igdbId":14,"title":"Doom","action":"skip","until":"2020-01-01T00:00:00Z"}]}}
                """;
            var query = new HubQuery();
            var picks = (await LoadAsync(hub, "recommendations", query)).Blocks.OfType<HubRows>().First().Rows;
            Assert.Equal(["Portal", "Celeste", "Doom"], picks.Select(p => p.Title));

            await picks[1].Actions!.Single(a => a.Label == LocId.hub_rate_down).Run(CancellationToken.None);
            var reasons = (await query.Current.Load!(hub, query.Current, CancellationToken.None)).Blocks.OfType<HubRows>().Single().Rows;
            Assert.Null(await reasons.Single(r => r.Title == LocId.hub_rate_snooze).Actions![0].Run(CancellationToken.None));
            Assert.False(query.IsDetail);
            Assert.Equal(query, query.Current);
            var saved = JsonDocument.Parse(Saved(hub).Single()).RootElement.GetProperty("value").GetProperty("entries");
            Assert.Equal(12, saved[3].GetProperty("igdbId").GetInt64());
            Assert.Equal("snooze", saved[3].GetProperty("action").GetString());
            Assert.EndsWith("Z", saved[3].GetProperty("until").GetString());
        }
    }
}
