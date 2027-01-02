#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
             "personaId":"devotee","personaEvidence":[{"kind":"topGameShare","value":60,"label":"Hades"},{"kind":"nightShare","value":40}],"mostActiveMonthNumber":3,
             "topGames":[{"title":"Hades","gameId":8,"playtimeHours":60},{"title":"Portal","gameId":7,"playtimeHours":20},{"title":"Celeste","playtimeHours":10}],
             "monthlyPlaytime":[{"month":1,"playtimeHours":40},{"month":3,"playtimeHours":60},{"month":13,"playtimeHours":9}],"monthlyGames":[{"month":3,"games":[{"title":"Hades"}]}],
             "gameAge":{"age":7,"oldest":{"title":"Portal","releaseYear":2007}},"hiddenGem":{"title":"Celeste","players":3},
             "brags":[{"kind":"hours","topPct":4,"beatPct":96,"showTopPct":true,"value":100}],"longestSessionHours":9,"longestSessionGame":"Hades"}}
            """;

        private static List<string> Saved(FakeHub hub) =>
            hub.Requests.Where(r => r.request.StartsWith("PUT", StringComparison.Ordinal)).Select(r => r.body).ToList();

        [Fact]
        public async Task Wrapped_TellsAStoryThatAsksBeforeItShows() {
            var hub = Hub();
            hub.Answers["recap"] = FullYear;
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
            hub.Answers["recap"] = FullYear;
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
            hub.Answers["recap"] = """{"year":2026,"data":{"totalPlaytimeHours":5,"totalSessions":2,"topGames":[{"title":"Hades","gameId":8}],"monthlyPlaytime":[{"month":3,"playtimeHours":5}]}}""";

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
            hub.Answers["recap"] = $$"""{"year":2026,"data":{{data}}}""";
            foreach (var view in new[] { "story", "report" }) {
                Assert.Contains((await LoadAsync(hub, "wrapped", Query("view", view))).Blocks, b => b is HubText or HubStory or HubStart);
            }
        }

        [Fact]
        public async Task WrappedMonth_ShowsAndAddsGoals() {
            var hub = Hub();
            hub.Answers["planning/operations"] = "{}";
            hub.Answers["recap"] = """
                {"earliestMonth":"2026-01","current":{"hours":12,"sessions":3},"previous":{"hours":10},
                 "goals":[{"id":"a","title":"Play more","metric":"hours","value":12,"target":10,"progress":1.2,"isReached":true}]}
                """;
            var query = Query("view", "month");
            query.Set("month", "2026-02");
            var content = await LoadAsync(hub, "wrapped", query);

            var goal = Assert.Single(content.Blocks.OfType<HubRows>().Single(r => r.Title == nameof(Loc.hub_goals)).Rows);
            Assert.Equal(1.2, goal.Progress);
            Assert.Equal(nameof(Loc.hub_goals_reached), goal.Detail);

            var form = content.Blocks.OfType<HubForm>().Single();
            form.Fields[2].Text = "ten";
            Assert.Equal(nameof(Loc.hub_goals_invalid), await form.Submit.Run(CancellationToken.None));
            Assert.Empty(Edits(hub));
            form.Fields[0].Text = "Ten sessions";
            form.Fields[1].Text = "sessions";
            form.Fields[2].Text = "10";
            Assert.Null(await form.Submit.Run(CancellationToken.None));
            Assert.Null(await goal.Actions!.Single().Run(CancellationToken.None));
            Assert.Equal([
                """{"type":"goal.set","goal":{"title":"Ten sessions","metric":"sessions","target":10,"month":"2026-02","source":null}}""",
                """{"type":"goal.remove","id":"a"}"""
            ], Edits(hub));

            hub.Override = path => path == "planning/operations" ? Answer(400, "{}") : null;
            Assert.Equal(nameof(Loc.hub_goals_invalid), await form.Submit.Run(CancellationToken.None));
            hub.Override = path => path == "planning/operations" ? Answer(422, """{"limit":20}""") : null;
            Assert.Equal(nameof(Loc.hub_goals_full), await form.Submit.Run(CancellationToken.None));

            // Without an answer about the goals, none are claimed to be missing.
            hub.Override = null;
            hub.Answers["recap"] = """{"earliestMonth":"2026-01","current":{"hours":12},"goals":null}""";
            Assert.DoesNotContain((await LoadAsync(hub, "wrapped", query)).Blocks.OfType<HubRows>(), r => r.Title == nameof(Loc.hub_goals));
        }

        [Fact]
        public async Task WrappedCard_SendsTheChosenOptions() {
            var hub = Hub();
            hub.Answers["recap"] = FullYear;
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

            Assert.Equal(["DOWNLOAD recap/card?year=2026&format=square&goty=7", "DOWNLOAD recap/card?year=2026&format=square&kind=identity"],
                hub.Requests.Where(r => r.request.StartsWith("DOWNLOAD", StringComparison.Ordinal)).Select(r => r.request));
        }

        [Fact]
        public void Story_ShowsEverySlide() => RunOnSta(async () => {
            var hub = Hub();
            hub.Answers["recap"] = FullYear;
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
            hub.Answers["recap"] = FullYear;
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
            hub.Answers["recap"] = FullYear;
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
            hub.Answers["ai/dossier"] = """
                {"dossier":"# Report","generatedAt":"2026-03-20T10:00:00Z","nextRefreshAt":"2098-01-01T00:00:00Z","boardData":{
                 "notes":[{"id":"a","type":"game-poster","gameTitle":"Hades","gameId":8,"rotation":90},{"id":"b","type":"text-note","title":"Clue","content":"Plays at night"},{"type":"text-note"}],
                 "connections":[{"from":"a","to":"b"},{"from":"a","to":"gone"}]}}
                """;
            var content = await LoadAsync(hub, "dossier");
            Assert.DoesNotContain(content.Blocks.OfType<HubButtons>().SelectMany(b => b.Actions), a => a.IsGeneration);
            var board = content.Blocks.OfType<HubBoard>().Single();
            Assert.Equal((nameof(Loc.hub_universe_you), (string?)null), (board.Owner, board.OwnerImage));
            Assert.Equal(["a", "b"], board.Notes.Select(n => n.Id));
            Assert.Equal("Hades", Assert.Single(content.Covers, c => c.IsGame).Title);

            var view = new HubBoardView { Data = board };
            await RenderAsync(view);
            Assert.False(view.IsEnlarged);
            view.Enlarge("b");
            Assert.True(view.IsEnlarged);
            view.Tidy();
            Assert.Equal(1770, view.Draw(new Dictionary<string, ImageSource>()).PixelWidth);

            // Asked for only when the board is shared.
            Assert.Empty(CoverRequests(hub));
            Assert.Empty(await board.FindShareable!(CancellationToken.None));
            hub.Answers[GsWebCovers.CoversPath] = Batch("");
            Assert.Equal(new KeyValuePair<string, string>("a", "https://127.0.0.1:1/shared.png"), Assert.Single(await board.FindShareable!(CancellationToken.None)));
            hub.Answers[GsWebCovers.CoversPath] = Batch(",\"isAdult\":true");
            Assert.Empty(await board.FindShareable!(CancellationToken.None));

            var report = await LoadAsync(hub, "dossier", Query("view", "report"));
            Assert.Equal("# Report", report.Blocks.OfType<HubPaper>().Single().Text);
        });

        /// <summary>An answer with a cover for the first game that was asked for.</summary>
        private static string Batch(string more) =>
            "{\"results\":[{\"index\":0,\"image\":{\"imageUrl\":\"https://127.0.0.1:1/shared.png\"" + more + "}}]}";

        private static Color MiddleOf(BitmapSource picture, Point at) {
            var pixel = new byte[4];
            picture.CopyPixels(new Int32Rect((int)at.X, (int)at.Y, 1, 1), pixel, 4, 0);
            return Color.FromRgb(pixel[2], pixel[1], pixel[0]);
        }

        [Fact]
        public void SharedBoard_ShowsOnlyCoversThatWereChecked() => WithWeb(url => Png(8, color: url.EndsWith("shared.png", StringComparison.Ordinal) ? (byte)255 : (byte)0), async () => {
            var row = GameRow("Hades", 8, "https://127.0.0.1:1/8.png");
            var shareable = new Dictionary<string, string>();
            var note = new HubBoardNote("a", "Hades", "Text", "yellow", 0, row);
            var view = new HubBoardView { Data = new HubBoard([note], [], "Ana", null, null) { FindShareable = _ => Task.FromResult(shareable) } };
            await RenderAsync(view);
            await Until(() => row.Image != null);
            await RenderAsync(view);

            // The picture is black, and what stands in for it is not. The text is in the middle, so look beside it.
            var (element, center) = view.Notes["a"];
            var at = new Point((center.X - 50) * 1.5, (center.Y - (element.ActualHeight / 2) + 20) * 1.5);
            Assert.Equal(Colors.Black, MiddleOf(HubImage.Draw(view.Board, 1.5), at));
            Assert.NotEqual(Colors.Black, MiddleOf(await view.DrawAsync(CancellationToken.None), at));

            // The one on screen can be from Playnite, so it is not that one either.
            shareable.Add("a", "https://127.0.0.1:1/shared.png");
            Assert.Equal(Colors.White, MiddleOf(await view.DrawAsync(CancellationToken.None), at));
            Assert.Equal(Colors.Black, MiddleOf(HubImage.Draw(view.Board, 1.5), at));
        });

        [Fact]
        public void SharedImage_WaitsForItsCovers_ButNotForever() {
            using var release = new ManualResetEventSlim();
            WithWeb(_ => {
                release.Wait(TimeSpan.FromSeconds(20));
                return Png(8);
            }, async () => {
                var timeout = HubImage.CoverTimeout;
                try {
                    HubImage.CoverTimeout = TimeSpan.FromMilliseconds(50);
                    var row = GameRow("Hades", 8, "https://127.0.0.1:1/8.png");
                    var view = new HubProfileCardView { Data = new HubProfileCard("Name", "Text", [], [row]) };
                    await RenderAsync(view);
                    Assert.Equal(1040, (await view.DrawAsync(CancellationToken.None)).PixelWidth);
                    Assert.Null(row.Image);

                    HubImage.CoverTimeout = TimeSpan.FromSeconds(20);
                    var drawing = view.DrawAsync(CancellationToken.None);
                    Assert.False(drawing.IsCompleted);
                    release.Set();
                    await drawing;
                    Assert.NotNull(row.Image);
                }
                finally {
                    release.Set();
                    HubImage.CoverTimeout = timeout;
                }
            });
        }

        private static string PublicYear(string more = "") =>
            FullYear.TrimStart().Replace("{\"year\":2026,", "{\"year\":2026,\"isPublic\":true,\"shareToken\":\"to/ken\",\"shortCode\":\"abc\"," + more);

        private static async Task<HubContent> OpenAsync(FakeHub hub, string page, string label) {
            var query = new HubQuery();
            var action = (await LoadAsync(hub, page, query)).Blocks.OfType<HubButtons>().SelectMany(b => b.Actions).Single(a => a.Label == label);
            Assert.Null(await action.Run(CancellationToken.None));
            return await query.Current.Load!(hub, query.Current, CancellationToken.None);
        }

        [Fact]
        public async Task Wrapped_IsSharedElsewhere_OnlyWhilePublic() {
            var hub = Hub();
            hub.Answers["recap"] = FullYear;
            async Task<IReadOnlyList<HubAction>> ActionsAsync() => (await LoadAsync(hub, "wrapped")).Blocks.OfType<HubButtons>().Single().Actions;
            var texts = new[] { nameof(Loc.hub_share_on), nameof(Loc.hub_share_discord), nameof(Loc.hub_share_challenge) };
            Assert.DoesNotContain(await ActionsAsync(), a => texts.Contains(a.Label));

            var opened = new List<string>();
            var copied = new List<string>();
            var (open, copy) = (GsHubShell.OpenUrl, GsHubShell.SetClipboard);
            (GsHubShell.OpenUrl, GsHubShell.SetClipboard) = (opened.Add, copied.Add);
            try {
                hub.Answers["recap"] = PublicYear();
                foreach (var action in (await ActionsAsync()).Where(a => texts.Contains(a.Label))) {
                    Assert.Null(await action.Run(CancellationToken.None));
                }
            }
            finally {
                (GsHubShell.OpenUrl, GsHubShell.SetClipboard) = (open, copy);
            }

            Assert.Equal(new[] { "x", "reddit", "bsky" }.Select(s => $"https://gamescrobbler.com/s/play-report/to%2Fken?to={s}"), opened);
            Assert.Equal(2, copied.Count);

            // Two games in the first place leave nothing to guess.
            hub.Answers["recap"] = PublicYear().Replace("\"playtimeHours\":20", "\"playtimeHours\":60");
            Assert.DoesNotContain(await ActionsAsync(), a => a.Label == nameof(Loc.hub_share_challenge));
        }

        [Fact]
        public async Task WrappedSlides_ShowOthersNoAdultCoversAndNoHiddenName() {
            var hub = Hub();
            hub.Answers["recap"] = PublicYear("\"ownerName\":\"Ana\",").Replace("{\"title\":\"Portal\",\"gameId\":7,", "{\"title\":\"Portal\",\"gameId\":7,\"isAdult\":true,")
                .Replace("\"games\":[{\"title\":\"Hades\"}]", "\"games\":[{\"title\":\"Hades\",\"gameId\":8}]");
            hub.Answers[GsWebCovers.CoversPath] = Batch("");
            var picture = (await OpenAsync(hub, "wrapped", nameof(Loc.hub_share_save_card))).Blocks.OfType<HubPicture>().Single();

            // Two months are not enough for a slide of their own.
            Assert.Equal(["outro", "top-games", "game-age", "standing", "hidden-gem"], picture.Slides.Select(s => s.File));
            Assert.Equal("gamescrobbler.com/w/abc", picture.Footer);
            Assert.All(picture.Covers, c => Assert.Null(c.Open));
            Assert.All(picture.Covers.Where(c => c.Game == "Hades"), c => {
                Assert.Equal(8, c.LocalGameId);
                Assert.Equal("https://127.0.0.1:1/shared.png", c.ImageUrl);
                Assert.True(c.IsForOthers);
            });

            // Neither a cover from Playnite nor one that is looked up.
            Assert.All(picture.Covers.Where(c => c.Game != "Hades"), c => Assert.False(c.IsGame || c.HasImage));
            hub.Answers.Remove(GsWebCovers.CoversPath);
            Assert.All((await OpenAsync(hub, "wrapped", nameof(Loc.hub_share_save_card))).Blocks.OfType<HubPicture>().Single().Covers, c => Assert.False(c.IsGame || c.HasImage));

            hub.Answers["recap"] = PublicYear("\"showName\":true,\"ownerName\":\"Ana\",");
            Assert.StartsWith("Ana", (await OpenAsync(hub, "wrapped", nameof(Loc.hub_share_save_card))).Blocks.OfType<HubPicture>().Single().Footer);
        }

        [Fact]
        public void WrappedSlides_HaveTheSizeOfWhereTheyArePosted() => RunOnSta(async () => {
            var hub = Hub();
            hub.Answers["recap"] = FullYear;
            var view = new HubPictureView { Data = (await OpenAsync(hub, "wrapped", nameof(Loc.hub_share_save_card))).Blocks.OfType<HubPicture>().Single() };
            await RenderAsync(view);
            foreach (var (index, name, width, height) in new[] { (0, "wide", 1920, 1080), (1, "story", 1080, 1920), (2, "post", 1080, 1350) }) {
                view.Sizes.SelectedIndex = index;
                await RenderAsync(view);
                var image = view.Draw();
                Assert.Equal(width, image.PixelWidth);
                Assert.InRange(image.PixelHeight, height - 2, height + 2);
                Assert.Equal($"my-2026-gs-play-report-outro-{name}.png", view.FileName);
            }

            Assert.Equal(3, view.Games.Items.Count);
            view.Games.SelectedIndex = 2;
            view.Slides.SelectedIndex = 1;
            Assert.Empty(view.Games.Items);
            await RenderAsync(view);
            Assert.NotEmpty(HubImage.Encode(view.Draw()));
        });

        [Fact]
        public async Task CopyingAnImage_SaysWhatWentWrong() {
            var pixel = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");
            Task<string?> CopyAsync(byte[]? file) => GsHubShell.CopyImage(_ => Task.FromResult(file), "failed").Run(CancellationToken.None);
            var previous = GsHubShell.SetClipboardImage;
            var copies = 0;
            GsHubShell.SetClipboardImage = (_, _) => copies++;
            try {
                Assert.Equal("failed", await CopyAsync(null));
                Assert.Equal("failed", await CopyAsync([1, 2, 3]));
                Assert.Equal(0, copies);
                Assert.Null(await CopyAsync(pixel));
                Assert.Equal(1, copies);
                GsHubShell.SetClipboardImage = (_, _) => throw new System.Runtime.InteropServices.COMException();
                Assert.Equal(nameof(Loc.hub_error_copy), await CopyAsync(pixel));
            }
            finally {
                GsHubShell.SetClipboardImage = previous;
            }
        }

        [Fact]
        public async Task SharedProfile_HasALinkOnlyWhileItIsPublic() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            async Task<HubContent> ShareAsync() => await OpenAsync(hub, "home", nameof(Loc.hub_profile_share));
            var card = (await ShareAsync()).Blocks.OfType<HubProfileCard>().Single();
            Assert.Equal(["Hades", "Portal"], card.Games.Select(g => g.Title));

            // Nothing is known about the second one.
            Assert.Equal([true, false], card.Games.Select(g => g.IsGame));
            Assert.True(card.Games[0].IsForOthers);

            // Without an answer nothing is said about the link.
            Assert.Single((await ShareAsync()).Blocks);
            hub.Answers["profile/public-access"] = """{"is_public_profile":false,"public_profile_token":"t"}""";
            Assert.DoesNotContain((await ShareAsync()).Blocks.OfType<HubButtons>().Single().Actions, a => a.Label == nameof(Loc.hub_share_copy));
            hub.Answers["profile/public-access"] = """{"is_public_profile":true,"public_profile_token":"t"}""";
            Assert.Contains((await ShareAsync()).Blocks.OfType<HubButtons>().Single().Actions, a => a.Label == nameof(Loc.hub_share_copy));

            hub.Answers["home/stats"] = StatsJson.Replace("\"source\":\"x\"", "\"isAdult\":true");
            Assert.All((await ShareAsync()).Blocks.OfType<HubProfileCard>().Single().Games, g => Assert.False(g.IsGame || g.HasImage));
        }

        [Fact]
        public void Fullscreen_TakesTheContentAndGivesItBack() => RunOnSta(async () => {
            var show = GsHubFullscreen.ShowWindow;
            GsHubFullscreen.ShowWindow = _ => { };
            try {
                var note = new HubBoardNote("a", "Clue", "Text", "yellow", 0, null);
                var board = new HubBoardView { Data = new HubBoard([note], [], "Ana", null, null) };
                await RenderAsync(board);
                var content = board.Content;
                var requested = 0;
                board.AddHandler(HubRequestArgs.Event, new RoutedEventHandler((_, _) => requested++));

                board.Fullscreen.Open();
                board.Fullscreen.Open();
                Assert.NotSame(content, board.Content);

                // Its result is shown there, so the board stays.
                board.Fullscreen.Request(HubAction.OnScreen("copy", () => { }));
                Assert.True(board.Fullscreen.IsOpen);
                HubRequestArgs.Raise(board, HubAction.OnScreen("open", () => { }));
                Assert.Equal(2, requested);
                Assert.False(board.Fullscreen.IsOpen);
                Assert.Same(content, board.Content);

                var paper = new HubPaperView { Data = new HubPaper("Report", "# Text") };
                await RenderAsync(paper);
                content = paper.Content;
                paper.Fullscreen.Open();
                paper.Fullscreen.Shown!.Close();
                Assert.False(paper.Fullscreen.IsOpen);
                Assert.Same(content, paper.Content);
                await RenderAsync(paper);
            }
            finally {
                GsHubFullscreen.ShowWindow = show;
            }
        });

        [Fact]
        public async Task Recommendations_StartWithWhatTheUserLikes_AndCanBeRated() {
            var hub = Hub();
            hub.Answers["planning/operations"] = "{}";
            hub.Answers["ai/recommendations"] = """{"data":{"recommendations":[{"title":"Celeste","igdb_id":12},{"title":"Portal","igdb_id":13},{"title":"Doom","igdb_id":14}]}}""";
            hub.Answers["planning"] = """
                {"revision":1,"allowedActions":["interested","not_for_me"],"value":{"version":1,"entries":[{"igdbId":11,"title":"Dead Cells","action":"not_for_me","until":null},{"igdbId":13,"title":"Portal","action":"interested","until":null}]}}
                """;
            var query = new HubQuery();
            var content = await LoadAsync(hub, "recommendations", query);
            var picks = content.Blocks.OfType<HubRows>().First().Rows;
            Assert.Equal(["Portal", "Celeste", "Doom"], picks.Select(p => p.Title));
            Assert.DoesNotContain(picks[0].Actions!, a => a.Label == nameof(Loc.hub_rate_interested));
            Assert.Null(await ActionOf(picks[1], nameof(Loc.hub_rate_interested)).Run(CancellationToken.None));

            await ActionOf(picks[1], nameof(Loc.hub_rate_down)).Run(CancellationToken.None);
            var reasons = (await query.Current.Load!(hub, query.Current, CancellationToken.None)).Blocks.OfType<HubRows>().Single().Rows;
            Assert.Null(await reasons.Single(r => r.Title == nameof(Loc.hub_rate_long)).Actions![0].Run(CancellationToken.None));
            Assert.False(query.Current.IsDetail);

            var ratings = await RunAsync(hub, query, ButtonOf(content, nameof(Loc.hub_ratings)));
            Assert.Equal(["Portal", "Dead Cells"], Rows(ratings).Select(r => r.Title));
            Assert.Null(await ActionOf(Rows(ratings)[1], nameof(Loc.hub_rate_undo)).Run(CancellationToken.None));
            Assert.Equal([
                """{"type":"feedback.set","game":{"igdbId":12,"title":"Celeste"},"action":"interested"}""",
                """{"type":"feedback.set","game":{"igdbId":12,"title":"Celeste"},"action":"not_for_me","reason":"too_long"}""",
                """{"type":"feedback.remove","igdbId":11}"""
            ], Edits(hub));
        }

        [Fact]
        public async Task Recommendations_OfferOnlyTheRatingsThatAreAllowed() {
            var hub = Hub();
            hub.Answers["ai/recommendations"] = """{"data":{"recommendations":[{"title":"Celeste","igdb_id":12}]}}""";
            hub.Answers["planning"] = """{"revision":1,"allowedActions":["interested"],"value":{"version":1,"entries":[]}}""";
            var pick = (await LoadAsync(hub, "recommendations")).Blocks.OfType<HubRows>().First().Rows.Single();
            Assert.Contains(pick.Actions!, a => a.Label == nameof(Loc.hub_rate_interested));
            Assert.DoesNotContain(pick.Actions!, a => a.Label == nameof(Loc.hub_rate_down));
        }

        private const string NothingYet = """{"success":true,"data":null}""";

        /// <summary>An account that agreed to AI and has no result yet.</summary>
        private static FakeHub NewToAi(string generated = "{}") {
            var hub = Hub();
            hub.Answers["ai/dossier"] = "null";
            hub.Answers["ai/dossier/generate"] = generated;
            hub.Answers["ai/roast"] = NothingYet;
            hub.Answers["ai/recommendations"] = NothingYet;
            hub.Answers["ai/consent"] = """{"hasConsent":true}""";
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
            hub.Answers["home/stats"] = """{"summary":{"totalGames":18,"totalPlaytime":0}}""";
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
        public void WhenAClickIsNeeded_ThePageShowsItsButton(string page, string answer) => RunOnSta(async () => {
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
        [InlineData("dossier", "ai/dossier", """{"dossier":"# Old","generatedAt":"2020-01-01T00:00:00Z"}""")]
        [InlineData("roast", "ai/roast", """{"success":true,"data":{"generatedAt":"2020-01-01T00:00:00Z","findings":[{"finding":"Old"}]}}""")]
        [InlineData("recommendations", "ai/recommendations", """{"success":true,"data":{"generatedAt":"2020-01-01T00:00:00Z","recommendations":[]}}""")]
        public void AnAiPageWithAResult_StartsNothing(string page, string path, string stored) => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = NewToAi();
            hub.Answers[path] = stored;

            // Hiding every pick is not the same as having none.
            hub.Answers["planning"] = """{"revision":1,"value":{"version":1,"entries":[{"igdbId":11,"title":"Old","action":"not_for_me","until":null}]}}""";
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
            hub.Override = path => path.StartsWith("ai/dossier") || path.StartsWith("ai/roast") || path.StartsWith("ai/recommendations") ? Answer(status, answer) : null;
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
            hub.Answers["ai/consent"] = """{"hasConsent":false}""";
            hub.Override = path => path.StartsWith("ai/roast") || path.StartsWith("ai/recommendations") ? Answer(403, """{"error":"ai_consent_required"}""") : null;
            var view = await OpenAsync(hub, page);

            Assert.Empty(Generations(hub));
            Assert.False(view.Query.IsDetail);
            Assert.Single(GenerateButtons(view));
        });

        [Fact]
        public void ConsentWithdrawnElsewhere_DoesNotOpenTheTermsByItself() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = NewToAi();
            hub.Override = path => path == "ai/dossier/generate" ? Answer(403, """{"error":"ai_consent_required"}""") : null;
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

            hub.Answers["ai/recommendations"] = """{"success":true,"data":{"recommendations":[{"title":"Dead Cells","igdb_id":11}]}}""";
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
            hub.Override = path => path.StartsWith("ai/dossier") ? slow.Task : null;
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
