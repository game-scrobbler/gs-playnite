#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.Services;
using GsPlugin.View;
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
            var question = story.Slides.First(s => s.Overline == nameof(Loc.hub_story_top_game)).Quiz!;
            Assert.Equal(["Celeste", "Hades", "Portal"], question.Options.OrderBy(i => i));
            Assert.Equal("Hades", question.Options[question.Answer]);
            Assert.All(story.Slides.Where(s => s.Quiz != null), s => Assert.Equal(3, s.Quiz!.Options.Distinct().Count()));
            Assert.Equal(["2026", "2024"], content.Filters.Single(f => f.Key == "year").Options.Select(o => o.Value));
        }

        [Fact]
        public async Task WrappedReport_LeavesOutAnUnreliableCount() {
            var hub = Hub();
            hub.Answers["hub/wrapped"] = FullYear;
            var content = await LoadAsync(hub, "wrapped", Query("view", "report"));

            Assert.DoesNotContain(content.Blocks.OfType<HubTiles>().Single().Tiles, t => t.Label == nameof(Loc.hub_wrapped_new_games));
            var months = content.Blocks.OfType<HubBanner>().Single(b => b.Slide.Scene == HubScene.Columns).Slide.Cards;

            // From the first to the last month played, also the one without play time in between.
            Assert.Equal(["January", "February", "March"], months.Select(m => m.About));
            Assert.Equal([40d / 60, 0, 1], months.Select(m => m.Progress!.Value));
            Assert.Equal(["", "", "Hades"], months.Select(m => m.Game));
            Assert.Contains(content.Blocks.OfType<HubBanner>(), b => b.Slide.Scene == HubScene.Persona);
            Assert.Contains(content.Blocks, b => b is HubMarkdown);
        }

        [Fact]
        public async Task WrappedMonths_AreInTheReportForASingleMonth() {
            var hub = Hub();
            hub.Answers["hub/wrapped"] = """{"year":2026,"data":{"totalPlaytimeHours":5,"totalSessions":2,"topGames":[{"title":"Hades","gameId":8}],"monthlyPlaytime":[{"month":3,"playtimeHours":5}]}}""";

            var report = await LoadAsync(hub, "wrapped", Query("view", "report"));
            var months = report.Blocks.OfType<HubBanner>().Single(b => b.Slide.Scene == HubScene.Columns).Slide.Cards;
            Assert.Equal("March", Assert.Single(months).About);

            // A chart of one month tells no story.
            var story = await LoadAsync(hub, "wrapped");
            Assert.DoesNotContain(story.Blocks.OfType<HubStory>().Single().Slides, s => s.Scene == HubScene.Columns);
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

            var goal = Assert.Single(content.Blocks.OfType<HubRows>().Single(r => r.Title == nameof(Loc.hub_goals)).Rows);
            Assert.Equal(1.2, goal.Progress);
            Assert.Equal(nameof(Loc.hub_goals_reached), goal.Detail);

            var form = content.Blocks.OfType<HubForm>().Single();
            Assert.Equal(nameof(Loc.hub_goals_invalid), await form.Submit.Run(CancellationToken.None));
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
            var save = (await LoadAsync(hub, "wrapped", query)).Blocks.OfType<HubButtons>().First().Actions.Single(a => a.Label == nameof(Loc.hub_share_save_card));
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

        [Theory]
        [InlineData(1200)]
        [InlineData(420)]
        public void Scenes_FitTheWidthOfThePage(double width) => RunOnSta(async () => {
            var hub = Hub();
            hub.Answers["hub/wrapped"] = FullYear;
            var slides = (await LoadAsync(hub, "wrapped")).Blocks.OfType<HubStory>().Single().Slides;
            Assert.Equal(slides.Count, slides.Select(s => s.Overline).Distinct().Count());
            foreach (var slide in slides) {
                var view = new HubSceneView { Data = slide, Inset = new Thickness(20) };
                view.Measure(new Size(width, double.PositiveInfinity));
                view.Arrange(new Rect(view.DesiredSize));
                view.UpdateLayout();
                Assert.True(view.DesiredSize.Width <= width, $"{slide.Overline} is wider than the page");
                Assert.InRange(view.ActualHeight, 100, 1400);
            }
        });

        [Fact]
        public async Task WrappedStory_GivesTheGuessOfAGame_ItsCovers() {
            var hub = Hub();
            hub.Answers["hub/wrapped"] = FullYear;
            var slides = (await LoadAsync(hub, "wrapped")).Blocks.OfType<HubStory>().Single().Slides;
            var quiz = slides.Single(s => s.Overline == nameof(Loc.hub_story_top_game)).Quiz!;

            Assert.Equal(quiz.Options, quiz.Pictures.Select(p => p.Title));
            Assert.Equal(["Celeste", "Hades", "Portal"], slides.Single(s => s.Overline == nameof(Loc.hub_story_intro)).Pictures.Select(p => p.Title));
            Assert.All(quiz.Pictures, p => Assert.Null(p.Open));
            Assert.Equal([1, 20d / 60, 10d / 60], slides.Single(s => s.Scene == HubScene.Ranking).Pictures.Select(p => p.Progress!.Value));
        }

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

            await picks[1].Actions!.Single(a => a.Label == nameof(Loc.hub_rate_down)).Run(CancellationToken.None);
            var reasons = (await query.Current.Load!(hub, query.Current, CancellationToken.None)).Blocks.OfType<HubRows>().Single().Rows;
            Assert.Null(await reasons.Single(r => r.Title == nameof(Loc.hub_rate_snooze)).Actions![0].Run(CancellationToken.None));
            Assert.False(query.IsDetail);
            Assert.Equal(query, query.Current);
            var saved = JsonDocument.Parse(Saved(hub).Single()).RootElement.GetProperty("value").GetProperty("entries");
            Assert.Equal(12, saved[3].GetProperty("igdbId").GetInt64());
            Assert.Equal("snooze", saved[3].GetProperty("action").GetString());
            Assert.EndsWith("Z", saved[3].GetProperty("until").GetString());
        }

        private const string NothingYet = """{"success":true,"data":null}""";

        /// <summary>An account that agreed to AI and has no result yet.</summary>
        private static FakeHub NewToAi(string generated = "{}") {
            var hub = Hub();
            hub.Answers["hub/dossier/latest"] = "null";
            hub.Answers["hub/dossier/generate"] = generated;
            hub.Answers["hub/ai-roast-v2"] = NothingYet;
            hub.Answers["hub/ai-recommendations"] = NothingYet;
            hub.Answers["/api/consent/ai"] = """{"hasConsent":true}""";
            return hub;
        }

        private static List<string> Generations(FakeHub hub) =>
            hub.Requests.Where(r => r.body.Contains("forceRefresh")).Select(r => r.body).ToList();

        private static async Task<GsNativeDashboardView> OpenAsync(FakeHub hub, string page, bool isOnScreen = true) {
            var view = NativeView(hub);
            view.IsOnScreen = () => isOnScreen;
            view.Navigate(page);
            await DrainAsync();
            return view;
        }

        private static List<HubAction> GenerateButtons(GsNativeDashboardView view) {
            var blocks = Assert.IsType<HubContent>(view.DataContext).Blocks;
            return blocks.OfType<HubStart>().SelectMany(b => b.Actions).Concat(blocks.OfType<HubButtons>().SelectMany(b => b.Actions)).Where(a => a.IsGeneration).ToList();
        }

        private static Task<HubResponse> Answer(int status, string json) =>
            Task.FromResult(new HubResponse(status, JsonDocument.Parse(json).RootElement));

        [Theory]
        [InlineData("dossier")]
        [InlineData("roast")]
        [InlineData("recommendations")]
        public void AnAiPageWithoutAResult_StartsOneOnce(string page) => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = NewToAi();
            var view = await OpenAsync(hub, page);
            Assert.Contains("\"forceRefresh\":false", Assert.Single(Generations(hub)));

            // It ended without a result. Neither a refresh, another filter nor coming back starts another one.
            await view.ShowPageAsync();
            view.Query.Set("mood", "short");
            await view.ShowPageAsync();
            view.Navigate("library");
            await DrainAsync();
            view.Navigate(page);
            await DrainAsync();
            await view.OnActivatedAsync();
            Assert.Single(Generations(hub));

            // A click always may, and another platform has its own result.
            await view.RunActionAsync(Assert.Single(GenerateButtons(view)));
            Assert.Equal(2, Generations(hub).Count);
            view.Query.Set("source", "steam");
            await view.ShowPageAsync();
            await DrainAsync();
            Assert.Equal(3, Generations(hub).Count);
            Assert.Contains("steam", Generations(hub)[2]);
        });

        [Theory]
        [InlineData("dossier")]
        [InlineData("roast")]
        [InlineData("recommendations")]
        public void WithoutPlaytime_AnAiPageExplainsWhatItNeeds(string page) => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = NewToAi();
            hub.Answers["hub/stats"] = """{"summary":{"totalGames":18,"totalPlaytime":0}}""";
            var view = await OpenAsync(hub, page);

            Assert.Empty(Generations(hub));
            Assert.Empty(GenerateButtons(view));
            Assert.Equal(Visibility.Collapsed, view.MessageText.Visibility);
            var blocks = Assert.IsType<HubContent>(view.DataContext).Blocks;
            Assert.Contains(Loc.hub_no_playtime_text(), blocks.OfType<HubStart>().Select(s => s.Text).Concat(blocks.OfType<HubText>().Select(t => t.Text)));
        });

        [Theory]
        [InlineData("dossier", """{"needsClick":true}""")]
        [InlineData("roast", """{"success":true,"data":null,"needsClick":true}""")]
        [InlineData("recommendations", """{"success":true,"data":null,"needsClick":true}""")]
        public void WhenTheServerWantsAClick_ThePageShowsItsButton(string page, string answer) => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = NewToAi();
            hub.Override = _ => hub.Requests[^1].body.Contains("forceRefresh") ? Answer(200, answer) : null;
            var view = await OpenAsync(hub, page);
            Assert.Contains("\"automatic\":true", Assert.Single(Generations(hub)));
            Assert.Single(GenerateButtons(view));
            Assert.Equal(Visibility.Collapsed, view.MessageText.Visibility);

            // It does not ask again on the next visit.
            view.Navigate("library");
            await DrainAsync();
            view.Navigate(page);
            await DrainAsync();
            Assert.Single(Generations(hub));

            // Only the button's own run is one the user asked for.
            await view.RunActionAsync(Assert.Single(GenerateButtons(view)));
            Assert.Equal(2, Generations(hub).Count);
            Assert.DoesNotContain("automatic", Generations(hub)[1]);
        });

        [Theory]
        [InlineData("dossier", "hub/dossier/latest", """{"dossier":"# Old","generatedAt":"2020-01-01T00:00:00Z"}""")]
        [InlineData("roast", "hub/ai-roast-v2", """{"success":true,"data":{"generatedAt":"2020-01-01T00:00:00Z","findings":[{"finding":"Old"}]}}""")]
        [InlineData("recommendations", "hub/ai-recommendations", """{"success":true,"data":{"generatedAt":"2020-01-01T00:00:00Z","recommendations":[{"title":"Old","igdb_id":11}]}}""")]
        public void AnAiPageWithAResult_StartsNothing(string page, string path, string stored) => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = NewToAi();
            hub.Answers[path] = stored;

            // Hiding every pick is not the same as having none.
            hub.Answers["hub/workspace"] = """{"revision":1,"value":{"version":1,"entries":[{"igdbId":11,"title":"Old","action":"not_for_me","until":null}]}}""";
            var view = await OpenAsync(hub, page);
            Assert.Empty(Generations(hub));

            await view.RunActionAsync(Assert.Single(GenerateButtons(view)));
            Assert.Contains("\"forceRefresh\":true", Assert.Single(Generations(hub)));
        });

        [Theory]
        [InlineData("dossier", 503, "{}")]
        [InlineData("roast", 503, "{}")]
        [InlineData("recommendations", 503, "{}")]
        [InlineData("dossier", 200, "{}")]
        [InlineData("roast", 200, """{"success":false,"data":null}""")]
        [InlineData("recommendations", 200, """{"success":false,"data":null}""")]
        public void AnAiPageThatCouldNotBeRead_StartsNothing(string page, int status, string answer) => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = NewToAi();
            hub.Override = path => path.StartsWith("hub/dossier") || path.StartsWith("hub/ai-") ? Answer(status, answer) : null;
            await OpenAsync(hub, page);
            Assert.Empty(Generations(hub));
        });

        [Theory]
        [InlineData("dossier")]
        [InlineData("roast")]
        [InlineData("recommendations")]
        public void WithoutConsent_AnAiPageStartsNothing(string page) => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = NewToAi();
            hub.Answers["/api/consent/ai"] = """{"hasConsent":false}""";
            hub.Override = path => path.StartsWith("hub/ai-") ? Answer(403, """{"error":"ai_consent_required"}""") : null;
            var view = await OpenAsync(hub, page);

            Assert.Empty(Generations(hub));
            Assert.False(view.Query.IsDetail);
            Assert.Single(GenerateButtons(view));
        });

        [Fact]
        public void ConsentWithdrawnElsewhere_DoesNotOpenTheTermsByItself() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = NewToAi();
            hub.Override = path => path == "hub/dossier/generate" ? Answer(403, """{"error":"ai_consent_required"}""") : null;
            var view = await OpenAsync(hub, "dossier");
            Assert.Single(Generations(hub));
            Assert.False(view.Query.IsDetail);

            await view.RunActionAsync(Assert.Single(GenerateButtons(view)));
            Assert.True(view.Query.IsDetail);
        });

        [Theory]
        [InlineData("dossier")]
        [InlineData("recommendations")]
        public void WhileTheFirstResultIsMade_ThereIsNoButton_UntilItFails(string page) => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = NewToAi();
            var slow = new TaskCompletionSource<HubResponse>();
            hub.Override = _ => hub.Requests[^1].body.Contains("forceRefresh") ? slow.Task : null;
            var view = await OpenAsync(hub, page);
            Assert.Equal(nameof(Loc.hub_generating), view.MessageText.Text);
            Assert.Empty(GenerateButtons(view));

            // The rest of the page can be used meanwhile.
            Assert.Equal(page == "recommendations", Assert.IsType<HubContent>(view.DataContext).Lists.Any(l => l.Title == nameof(Loc.hub_play_next_title)));

            slow.SetResult(new HubResponse(503, default));
            await DrainAsync();
            Assert.Equal(nameof(Loc.native_dashboard_failed), view.MessageText.Text);
            Assert.Single(GenerateButtons(view));
            await view.ShowPageAsync();
            Assert.Single(Generations(hub));
        });

        /// <summary>Opens Recommendations, whose first result is not ready until the task completes.</summary>
        private static async Task<(FakeHub hub, GsNativeDashboardView view, TaskCompletionSource<HubResponse> result)> OpenWhileGeneratingAsync() {
            var hub = NewToAi();
            var slow = new TaskCompletionSource<HubResponse>();
            hub.Override = _ => hub.Requests[^1].body.Contains("forceRefresh") ? slow.Task : null;
            return (hub, await OpenAsync(hub, "recommendations"), slow);
        }

        [Fact]
        public void WhileGenerating_OtherActionsWork() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var (hub, view, result) = await OpenWhileGeneratingAsync();
            var game = Assert.IsType<HubContent>(view.DataContext).Lists.Single(l => l.Title == nameof(Loc.hub_play_next_title)).Rows[0];
            await view.RunActionAsync(game.Open!);
            Assert.True(view.Query.IsDetail);
            Assert.Equal("Portal", view.PageTitle.Text);

            // Neither the end of the run nor its failure belongs on the game's page.
            var shown = view.DataContext;
            var message = view.MessageText.Text;
            result.SetResult(new HubResponse(503, default));
            await DrainAsync();
            Assert.Same(shown, view.DataContext);
            Assert.Equal(message, view.MessageText.Text);

            Click(view.BackButton);
            await DrainAsync();
            Assert.Equal(nameof(Loc.native_dashboard_failed), view.MessageText.Text);
            Assert.Single(GenerateButtons(view));
            Assert.Single(Generations(hub));
        });

        [Fact]
        public void LeavingAPage_KeepsItsGeneration() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var (hub, view, result) = await OpenWhileGeneratingAsync();
            view.Navigate("library");
            await DrainAsync();
            Assert.Empty(view.MessageText.Text);
            view.Navigate("recommendations");
            await DrainAsync();
            view.Query.Set("mood", "short");
            await view.ShowPageAsync();
            Assert.Equal(nameof(Loc.hub_generating), view.MessageText.Text);
            Assert.Empty(GenerateButtons(view));

            hub.Answers["hub/ai-recommendations"] = """{"success":true,"data":{"recommendations":[{"title":"Dead Cells","igdb_id":11}]}}""";
            result.SetResult(await Answer(200, "{}"));
            await DrainAsync();
            Assert.Contains(Rows(Assert.IsType<HubContent>(view.DataContext)), r => r.Title == "Dead Cells");
            Assert.Empty(view.MessageText.Text);
            Assert.Single(Generations(hub));
        });

        [Fact]
        public void TheEndOfAGeneration_WaitsForAChangeTheUserIsMaking() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var (_, view, result) = await OpenWhileGeneratingAsync();
            var change = new TaskCompletionSource<string?>();
            var token = CancellationToken.None;
            var saving = view.RunActionAsync(new HubAction("Save", ct => {
                token = ct;
                return change.Task;
            }));
            result.SetResult(await Answer(200, "{}"));
            await DrainAsync();
            Assert.False(token.IsCancellationRequested);

            change.SetResult(null);
            await saving;
            await DrainAsync();
            Assert.Single(GenerateButtons(view));
        });

        [Theory]
        [InlineData("dispose")]
        [InlineData("account")]
        [InlineData("install")]
        [InlineData("pause")]
        public void AGeneration_StopsWithItsAccountAndDashboard(string end) => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = NewToAi("""{"generating":true,"startedAt":"2026-03-20T10:00:00Z"}""");
            int Polls() => hub.Requests.Count(r => r.request.Contains("generationStartedAt"));
            var interval = GsHubPages.PollInterval;
            GsHubPages.PollInterval = TimeSpan.FromMilliseconds(10);
            try {
                var view = await OpenAsync(hub, "dossier");
                for (var i = 0; i < 200 && Polls() == 0; i++) {
                    await Task.Delay(10);
                }

                Assert.NotEqual(0, Polls());

                // Keeps the next account from starting its own.
                view.IsOnScreen = () => false;
                switch (end) {
                    case "dispose": view.Dispose(); break;
                    case "account": GsAccountLinkingService.OnLinkingStatusChanged(); break;
                    case "install": GsDataManager.RotateInstallId(); break;
                    default: GsDataManager.PerformOptOut(); break;
                }

                await DrainAsync();
                var polls = Polls();
                await Task.Delay(150);
                Assert.Equal(polls, Polls());
            }
            finally {
                GsHubPages.PollInterval = interval;
            }
        });

        [Fact]
        public void AnAiPageThatIsNotOnScreen_StartsNothing() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = NewToAi();
            var slow = new TaskCompletionSource<HubResponse>();
            hub.Override = path => path.StartsWith("hub/dossier/latest") ? slow.Task : null;
            var view = await OpenAsync(hub, "dossier");
            view.Navigate("library");
            slow.SetResult(await Answer(200, "null"));
            await DrainAsync();
            Assert.Empty(Generations(hub));

            // Playnite shows something else. It starts once the user is back.
            hub.Override = null;
            view = await OpenAsync(hub, "dossier", isOnScreen: false);
            Assert.Empty(Generations(hub));
            Assert.Single(GenerateButtons(view));
            view.IsOnScreen = () => true;
            await view.OnActivatedAsync();
            await DrainAsync();
            Assert.Single(Generations(hub));
        });

        [Fact]
        public void AnotherAccount_GetsItsOwnFirstResult() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = NewToAi();
            await OpenAsync(hub, "roast");
            Assert.Single(Generations(hub));

            // Linking the same account again changes nothing.
            GsAccountLinkingService.OnLinkingStatusChanged();
            await DrainAsync();
            await DrainAsync();
            Assert.Single(Generations(hub));

            GsDataManager.MutateAndSave(d => d.LinkedUserId = "another");
            GsAccountLinkingService.OnLinkingStatusChanged();
            await DrainAsync();
            await DrainAsync();
            Assert.Equal(2, Generations(hub).Count);
        });

        [Fact]
        public void Chat_NeverStartsByItself() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = NewToAi();
            await OpenAsync(hub, "chat");
            Assert.DoesNotContain(hub.Requests, r => r.request.StartsWith("STREAM", StringComparison.Ordinal) || r.body.Contains("forceRefresh"));
        });
    }
}
