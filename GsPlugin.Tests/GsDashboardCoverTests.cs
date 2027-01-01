using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.View;
using Playnite;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>The covers of games that are not in Playnite.</summary>
    public partial class GsDashboardTests {
        /// <summary>Answers with a cover for every game it is asked for. The address refuses at once, without a name lookup that can take long.</summary>
        private static FakeHub HubWithCovers() {
            var hub = Hub();
            hub.Override = path => {
                if (path != GsWebCovers.CoversPath) {
                    return null;
                }

                var asked = JsonDocument.Parse(hub.Requests.Last().body).RootElement.Items("games").Count();
                return Task.FromResult(new HubResponse(200, JsonSerializer.SerializeToElement(new {
                    results = Enumerable.Range(0, asked).Select(i => new { index = i, image = new { imageUrl = $"https://127.0.0.1:1/found{i}.webp" } })
                })));
            };
            return hub;
        }

        /// <summary>No test may download an image: a name lookup can take long.</summary>
        static GsDashboardTests() => GsWebImages.Open = NoWeb;

        private static Task<System.IO.Stream> NoWeb(string url, CancellationToken cancellationToken) => throw new System.Net.Http.HttpRequestException("No web in tests");

        private static System.IO.Stream Png(int width = 4, int? height = null, byte color = 0) {
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(System.Windows.Media.Imaging.BitmapSource.Create(
                width, height ?? width, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, Enumerable.Repeat(color, width * (height ?? width) * 4).ToArray(), width * 4)));
            var data = new System.IO.MemoryStream();
            encoder.Save(data);
            data.Position = 0;
            return data;
        }

        /// <summary>Runs with this in place of the web.</summary>
        private static void WithWeb(Func<string, System.IO.Stream> open, Func<Task> body) {
            GsWebImages.InUse.Clear();
            GsWebImages.Open = (url, _) => Task.FromResult(open(url));
            try {
                RunOnSta(body);
            }
            finally {
                GsWebImages.Open = NoWeb;
            }
        }

        private static async Task Until(Func<bool> isDone) {
            for (var i = 0; i < 1000 && !isDone(); i++) {
                await Task.Delay(10);
            }

            Assert.True(isDone());
        }

        private static List<string> CoverRequests(FakeHub hub) =>
            hub.Requests.Where(r => r.request == $"POST {GsWebCovers.CoversPath}").Select(r => r.body).ToList();

        private static HubRow GameRow(string title, long? id = null, string? image = null) => new(
            title, ImageUrl: image, Open: id == null ? null : new HubAction(title, _ => Task.FromResult<string?>(null)) { GameId = id }, IsGame: true);

        private static Task<HubResponse> Covers(string results) =>
            Task.FromResult(new HubResponse(200, JsonDocument.Parse($$"""{"results":{{results}}}""").RootElement));

        [Fact]
        public void EveryGame_OnEveryPage_HasACover() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = HubWithCovers();
            hub.Answers["hub/wrapped"] = FullYear;
            hub.Answers["hub/dossier/latest"] = """{"dossier":"# Report","generatedAt":"2026-03-20T10:00:00Z","boardData":{"notes":[{"id":"a","type":"game-poster","gameTitle":"Hades","gameId":8}],"connections":[]}}""";
            hub.Answers["hub/ai-recommendations"] = """{"data":{"recommendations":[{"title":"Dead Cells","igdb_id":11,"game_db_id":"55","steam_app_id":588650}]}}""";
            hub.Answers["hub/social/friend-games"] = """{"friends":[{"steamId":"1","displayName":"Ana"},{"steamId":"2","displayName":"Ben"}],"games":[{"title":"Hades","friendNames":["Ana"]}]}""";
            hub.Answers["hub/workspace"] = """{"revision":1,"value":{"version":1,"entries":[{"igdbId":12,"title":"Celeste","action":"interested","until":null}]}}""";
            hub.Answers["/api/games/by-id/8/detail"] = """{"slug":"hades","similarGames":[{"id":"5","title":"Bastion"}]}""";
            var view = NativeView(hub);
            await view.OnActivatedAsync();
            var empty = new List<string>();

            // Roast is left out: its slides get only the ids of games, so they have no game rows.
            foreach (var (page, key, value) in new[] {
                ("home", "", ""), ("universe", "", ""), ("timeline", "", ""), ("timeline", "layout", "covers"), ("wrapped", "", ""), ("wrapped", "view", "report"),
                ("dossier", "", ""), ("recommendations", "", ""), ("library", "", ""), ("lists", "open", "Backlog"), ("lists", "open", "Wishlist"), ("achievements", "view", "by_game"),
                ("stats", "view", "overview"), ("stats", "view", "sessions"), ("social", "view", "discovery"), ("social", "view", "coop"),
                ("library", "open", "Hades"), ("library", "open", LocId.hub_deals), ("home", "open", LocId.hub_tonight), ("recommendations", "open", LocId.hub_ratings)
            }) {
                view.Navigate(page);
                view.Query.Set(key, value);

                // Co-op lists games once there are two friends to play with.
                view.Query.Set("party", "1,2");
                await view.ShowPageAsync();
                if (key == "open") {
                    var blocks = Assert.IsType<HubContent>(view.DataContext).Blocks;
                    var links = blocks.OfType<HubRows>().SelectMany(b => b.Rows).Where(r => r.Open != null).Select(r => r.Open! with { Label = r.Title }).Concat(blocks.OfType<HubButtons>().SelectMany(b => b.Actions));
                    await links.First(l => l.Label == value).Run(CancellationToken.None);
                    Assert.True(view.Query.IsDetail);
                    await view.ShowPageAsync();
                }

                await RenderAsync(view);
                var rows = Assert.IsType<HubContent>(view.DataContext).Covers.Where(r => r.IsGame && r.Game.Length > 0).ToList();
                if (rows.Count == 0) {
                    empty.Add($"{page} {value}");
                }

                if (view.Query.IsDetail) {
                    view.Query.Close();
                }

                Assert.All(rows, r => Assert.True((r.HasImage && !r.IsImageGuess) || r.FoundCover != null, $"{page} {value}: {r.Title} has no cover"));
            }

            // A page without a game would pass without being checked.
            Assert.Empty(empty);
        });

        [Fact]
        public void WrappedStory_ShowsCovers_OfGamesThatAreNotInPlaynite() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = HubWithCovers();
            hub.Answers["hub/wrapped"] = FullYear;
            var view = NativeView(hub);
            view.Navigate("wrapped");
            await view.ShowPageAsync();
            await DrainAsync();

            var slide = Assert.IsType<HubContent>(view.DataContext).Blocks.OfType<HubStory>().Single().Slides.Single(s => s.Overline == LocId.hub_story_top_games);
            Assert.Equal(["Hades", "Portal", "Celeste"], slide.Pictures.Select(p => p.Title));
            Assert.All(slide.Pictures, p => Assert.NotNull(p.FoundCover));

            // The same games again do not need another request.
            var requests = CoverRequests(hub).Count;
            await view.ShowPageAsync();
            await DrainAsync();
            Assert.Equal(requests, CoverRequests(hub).Count);
        });

        [Fact]
        public async Task WebCovers_AskOnceForEachMissingGame() {
            var hub = HubWithCovers();
            var local = GameRow("Local", 1);
            local.LocalCover = "cover.png";
            var guess = GameRow("Guess", 4, "https://127.0.0.1:1/guess.jpg") with { IsImageGuess = true };
            var button = GameRow("Button") with { Actions = [new HubAction("Open", _ => Task.FromResult<string?>(null)) { GameId = 5 }] };
            var rows = new[] {
                local, GameRow("Known", 2, "https://127.0.0.1:1/known.jpg"), GameRow("Hades", 8), GameRow("Hades again", 8),
                GameRow("Untitled"), GameRow(" untitled "), guess, button, GameRow(string.Empty), new HubRow("Not a game")
            };

            await new GsWebCovers(hub).ShowAsync(rows, CancellationToken.None);

            Assert.Equal(
                """{"games":[{"name":"Hades","gameId":8},{"name":"Untitled"},{"name":"Guess","gameId":4},{"name":"Button","gameId":5}],"imageTypes":["vertical_poster"],"stream":true}""",
                Assert.Single(CoverRequests(hub)));
            Assert.Equal([null, null, "0", "0", "1", "1", "2", "3", null, null], rows.Select(r => r.FoundCover?.Substring("https://127.0.0.1:1/found".Length, 1)));
        }

        [Fact]
        public async Task WebCovers_IgnoreWhatCannotBeShown() {
            var hub = Hub();
            hub.Override = _ => Covers("""
                [{"index":0,"image":{"imageUrl":"https://127.0.0.1:1/adult.webp","isAdult":true}},{"index":1,"image":{"imageUrl":"http://127.0.0.1:1/plain.webp"}},
                 {"index":2,"image":null},{"index":9,"image":{"imageUrl":"https://127.0.0.1:1/9.webp"}},{"index":-1,"image":{"imageUrl":"https://127.0.0.1:1/m.webp"}},{"image":{"imageUrl":"https://127.0.0.1:1/n.webp"}}]
                """);
            var rows = new[] { GameRow("A"), GameRow("B"), GameRow("C") };

            await new GsWebCovers(hub).ShowAsync(rows, CancellationToken.None);

            Assert.All(rows, r => Assert.Null(r.FoundCover));
        }

        [Fact]
        public async Task AdultImages_KeepTheOtherPreferences_AndStayWithTheAccount() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers[GsAdultImages.PreferencesUrl] = """{"accent":"lime","hideAdultContent":true}""";
            var row = Rows(await LoadAsync(hub, "settings", Query("section", "layout"))).Single(r => r.Title == LocId.hub_adult_images);
            Assert.Null(await ActionOf(row, LocId.hub_turn_on).Run(CancellationToken.None));
            Assert.Equal((
                $"PUT {GsAdultImages.PreferencesUrl}",
                """{"accent":"lime","hideAdultContent":true,"showAdultImages":true}"""), hub.Requests[^1]);
            Assert.True(GsAdultImages.Shows);

            GsDataManager.MutateAndSave(d => d.LinkedUserId = "someone-else");
            Assert.False(GsAdultImages.Shows);
        }

        [Fact]
        public async Task AdultImages_AreNotSavedForAnotherAccount() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Override = _ => {
                GsDataManager.MutateAndSave(d => d.LinkedUserId = "someone-else");
                return Task.FromResult(new HubResponse(200, JsonDocument.Parse("{}").RootElement));
            };
            Assert.Equal(LocId.hub_error_change_failed, await GsAdultImages.Change(hub, true).Run(CancellationToken.None));
            Assert.Equal($"GET {GsAdultImages.PreferencesUrl}", Assert.Single(hub.Requests).request);
        }

        [Fact]
        public void AdultImages_DoNotLoadTheFirstPageTwice() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var preferences = new TaskCompletionSource<HubResponse>();
            hub.Override = path => path == GsAdultImages.PreferencesUrl ? preferences.Task : null;
            var opening = NativeView(hub).OnActivatedAsync();
            int Loads() => hub.Requests.Count(r => r.request.StartsWith("GET hub/stats"));
            Assert.Equal(0, Loads());

            preferences.SetResult(new HubResponse(200, JsonDocument.Parse("""{"showAdultImages":true}""").RootElement));
            await opening;
            Assert.Equal(1, Loads());
            Assert.True(GsAdultImages.Shows);
        });

        [Theory]
        [InlineData("""[{"index":0,"image":{"imageUrl":"https://127.0.0.1:1/adult.webp","isAdult":true}}]""", null)]
        [InlineData("""[{"index":0,"image":null}]""", "https://127.0.0.1:1/own.webp")]
        [InlineData("[]", "https://127.0.0.1:1/own.webp")]
        public async Task AnUnverifiedCover_IsShownUnlessTheLookupSaysAdult(string results, string? expected) {
            var hub = Hub();
            hub.Override = _ => Covers(results);
            var row = GameRow("Hades", 8) with { FallbackCover = "https://127.0.0.1:1/own.webp" };
            Assert.False(row.HasImage);
            await new GsWebCovers(hub).ShowAsync([row], CancellationToken.None);
            Assert.Equal(expected, row.FoundCover);
        }

        [Fact]
        public async Task PicksAndPlayNext_HoldBackCoversThatCouldBeAdult() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers["hub/ai-recommendations"] = """{"data":{"recommendations":[{"title":"Dead Cells","igdb_id":11,"game_db_id":"55","steam_app_id":588650}]}}""";
            hub.Answers["hub/play-next"] = """{"suggestions":[{"gameId":7,"gameTitle":"Portal","coverUrl":"https://127.0.0.1:1/7.jpg"}]}""";
            hub.Answers["hub/dossier/latest"] = """{"dossier":"# Report","generatedAt":"2026-03-20T10:00:00Z","boardData":{"notes":[{"id":"a","type":"game-poster","gameTitle":"Hades","gameId":8,"imageUrl":"https://127.0.0.1:1/8.jpg"}],"connections":[]}}""";
            var rows = (await LoadAsync(hub, "recommendations")).Covers.Concat((await LoadAsync(hub, "dossier")).Covers).ToList();
            foreach (var title in new[] { "Dead Cells", "Portal", "Hades" }) {
                var row = rows.First(r => r.Title == title);
                Assert.False(row.HasImage);
                Assert.NotNull(row.FallbackCover);
            }
        }

        [Fact]
        public async Task AdultCovers_AreHiddenAgain_OnceTurnedOff() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers[GsAdultImages.PreferencesUrl] = """{"showAdultImages":true}""";
            hub.Override = path => path == GsWebCovers.CoversPath
                ? Covers("""[{"index":0,"image":{"imageUrl":"https://127.0.0.1:1/adult.webp","isAdult":true}}]""")
                : null;
            var covers = new GsWebCovers(hub);
            Assert.True(await GsAdultImages.RefreshAsync(hub, CancellationToken.None));
            var shown = GameRow("Hades", 8);
            await covers.ShowAsync([shown], CancellationToken.None);
            Assert.NotNull(shown.FoundCover);

            Assert.Null(await GsAdultImages.Change(hub, false).Run(CancellationToken.None));
            Assert.Equal("{}", hub.Requests[^1].body);
            var hidden = GameRow("Hades", 8);
            await covers.ShowAsync([hidden], CancellationToken.None);
            Assert.Null(hidden.FoundCover);
        }

        [Fact]
        public async Task WebCovers_AFailedOrCancelledRequest_LeavesTheLetters() {
            var hub = Hub();
            var row = GameRow("Hades", 8);
            var covers = new GsWebCovers(hub);
            await covers.ShowAsync([row], CancellationToken.None);
            Assert.Null(row.FoundCover);

            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            hub.Override = _ => Task.FromCanceled<HubResponse>(cancelled.Token);
            await covers.ShowAsync([row], cancelled.Token);
            Assert.Null(row.FoundCover);
        }

        [Fact]
        public async Task WebCovers_AskForEveryGame_InParts() {
            var hub = HubWithCovers();
            var rows = Enumerable.Range(1, 1001).Select(i => GameRow($"Game {i}", i)).ToList();

            await new GsWebCovers(hub).ShowAsync(rows, CancellationToken.None);

            Assert.Equal([1000, 1], CoverRequests(hub).Select(r => JsonDocument.Parse(r).RootElement.Items("games").Count()));
            Assert.All(rows, r => Assert.NotNull(r.FoundCover));
        }

        [Fact]
        public void ExpandedGames_GetACover_AndAreAskedForOnce() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            var view = NativeView(hub);
            var row = new HubRow("2 games added") { Expand = _ => Task.FromResult<IReadOnlyList<HubRow>>([GameRow("Hades", 8), GameRow("Portal", 7)]) };

            // The server has no cover, so the games still need one each time.
            for (var i = 0; i < 4; i++) {
                await view.ExpandAsync(row);
                await DrainAsync();
            }

            Assert.All(row.Children, r => Assert.True(r.NeedsCover));
            Assert.Single(CoverRequests(hub));
        });

        [Fact]
        public void ALocalCoverThatIsGone_IsNotUsed() {
            var covers = new GsLocalCovers(() => [new Game { Name = "Hades", MediaFiles = [new GameMediaFile("Playnite.DesktopCover", "gone.png")] }], path => System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString(), path));
            Assert.Null(covers.Find("Hades"));
        }

        [Fact]
        public void ALocalCoverThatIsGone_LeavesTheOneOfTheSameGameFromAnotherStore() {
            using var temp = TempPluginDir.Create();
            var file = System.IO.Path.Combine(temp.Path, "here.png");
            System.IO.File.WriteAllText(file, string.Empty);
            var covers = new GsLocalCovers(() => [
                new Game { Name = "Hades", MediaFiles = [new GameMediaFile("Playnite.DesktopCover", "gone.png")] }, new Game { Name = "HADES", MediaFiles = [new GameMediaFile("Playnite.DesktopCover", "here.png")] }
            ], path => System.IO.Path.Combine(temp.Path, path));
            Assert.Equal(file, covers.Find("Hades"));
        }

        [Fact]
        public async Task WebCovers_DoNotMixUpAnIdAndATitle() {
            var hub = HubWithCovers();
            var rows = new[] { GameRow("Hades", 8), GameRow("#8"), GameRow("id:8") };

            await new GsWebCovers(hub).ShowAsync(rows, CancellationToken.None);

            Assert.Equal(3, rows.Select(r => r.FoundCover).Distinct().Count());
        }

        [Fact]
        public void WrappedReport_AsksForNoCover_OfAMonthWithoutAGame() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = HubWithCovers();
            hub.Answers["hub/wrapped"] = FullYear;
            var view = NativeView(hub);
            view.Navigate("wrapped");
            view.Query.Set("view", "report");
            await view.ShowPageAsync();
            await DrainAsync();

            var months = Assert.IsType<HubContent>(view.DataContext).Covers.Where(r => r.IsGame && r.Game.Length == 0).ToList();
            Assert.NotEmpty(months);
            Assert.All(months, r => Assert.False(r.NeedsCover));
            var asked = CoverRequests(hub).SelectMany(r => JsonDocument.Parse(r).RootElement.Items("games").Select(g => g.Str("name"))).ToList();
            Assert.All(months, r => Assert.DoesNotContain(r.Title, asked));
        });

        [Fact]
        public void AFoundCoverThatCannotBeShown_LeavesTheImageOfTheRow() {
            const string own = "https://img.example/own.jpg";
            const string found = "https://img.example/found.webp";
            using var release = new ManualResetEventSlim();
            var opened = new System.Collections.Concurrent.ConcurrentQueue<string>();
            WithWeb(url => {
                opened.Enqueue(url);
                release.Wait(TimeSpan.FromSeconds(20));
                return url == own ? Png() : throw new System.Net.Http.HttpRequestException("Not found");
            }, async () => {
                // The found cover arrives while the row's own image is still on its way.
                var row = GameRow("Hades", 8, own) with { IsImageGuess = true };
                Assert.Null(row.Image);
                row.ShowFoundCover(found);
                release.Set();

                await Until(() => row.Image != null);
                Assert.Contains(found, opened);

                // And when that one is already shown.
                var shown = row.Image;
                row.ShowFoundCover(found);
                Assert.Same(shown, row.Image);
                await Until(() => opened.Count(u => u == found) == 2);
                await Task.Delay(50);
                Assert.Same(shown, row.Image);
            });
        }

        [Fact]
        public void AFoundCover_ReplacesTheLetterThatIsAlreadyShown() => WithWeb(url => url == "https://img.example/8.webp" ? Png() : throw new System.Net.Http.HttpRequestException(url), async () => {
            var row = GameRow("Hades", 8);
            Assert.Null(row.Image);
            var changes = new List<string?>();
            row.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

            row.ShowFoundCover("https://img.example/8.webp");

            await Until(() => row.Image != null);
            Assert.Equal([nameof(HubRow.Image)], changes);
        });

        [Fact]
        public void AnEarlierImage_DoesNotReplaceTheCoverFoundSince() {
            const string own = "https://img.example/own.jpg";
            using var release = new ManualResetEventSlim();
            using var isRead = new ManualResetEventSlim();
            WithWeb(url => {
                if (url == own) {
                    release.Wait(TimeSpan.FromSeconds(20));
                    isRead.Set();
                }

                return Png();
            }, async () => {
                var row = GameRow("Hades", 8, own) with { IsImageGuess = true };
                Assert.Null(row.Image);
                row.ShowFoundCover("https://img.example/found.webp");
                await Until(() => row.Image != null);
                var found = row.Image;

                release.Set();
                await Until(() => isRead.IsSet);
                await Task.Delay(100);

                Assert.Same(found, row.Image);
            });
        }

        [Fact]
        public void AStuckDownload_DoesNotHoldUpThePage() {
            using var release = new ManualResetEventSlim();
            var threads = new System.Collections.Concurrent.ConcurrentBag<int>();
            WithWeb(_ => {
                threads.Add(Environment.CurrentManagedThreadId);
                release.Wait(TimeSpan.FromSeconds(20));
                return Png();
            }, async () => {
                var page = Environment.CurrentManagedThreadId;
                var rows = Enumerable.Range(1, GsWebImages.MaxDownloads * 2).Select(i => GameRow($"Game {i}", i, $"https://img.example/{i}.jpg")).ToList();

                // Every download is stuck, and yet each row answers at once, with its letter.
                Assert.All(rows, r => Assert.Null(r.Image));
                await Until(() => threads.Count == GsWebImages.MaxDownloads);
                await Task.Delay(100);
                Assert.Equal(GsWebImages.MaxDownloads, threads.Count);

                release.Set();
                await Until(() => rows.All(r => r.Image != null));
                Assert.DoesNotContain(page, threads);
                Assert.All(rows, r => Assert.True(r.Image!.IsFrozen));
            });
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void TheBoard_ShowsItsOwnersPhoto_OnceItIsThere(bool isThere) => WithWeb(url => isThere ? Png() : throw new System.Net.Http.HttpRequestException(url), async () => {
            var view = new HubBoardView { Data = new HubBoard([], [], "Ana", "https://img.example/ana.jpg", null) };
            view.Measure(new System.Windows.Size(1200, 800));
            view.Arrange(new System.Windows.Rect(0, 0, 1200, 800));
            System.Windows.Controls.Border Photo() => Descendants<System.Windows.Controls.Border>(view).Single(b => b.Width == 92 && b.Height == 92);
            Assert.Equal(System.Windows.Visibility.Collapsed, Photo().Visibility);

            await (isThere ? Until(() => Photo().Visibility == System.Windows.Visibility.Visible) : Task.Delay(200));

            Assert.Equal(isThere, Photo().Background is System.Windows.Media.ImageBrush { ImageSource: not null });
            Assert.Equal(isThere, Photo().Visibility == System.Windows.Visibility.Visible);
        });

        [Fact]
        public void TheRowsOwnImage_IsShown_WhileAFoundCoverIsStillLoading() {
            const string own = "https://img.example/own.jpg";
            using var release = new ManualResetEventSlim();
            using var releaseFound = new ManualResetEventSlim();
            WithWeb(url => {
                (url == own ? release : releaseFound).Wait(TimeSpan.FromSeconds(20));
                return Png();
            }, async () => {
                var row = GameRow("Hades", 8, own) with { IsImageGuess = true };
                Assert.Null(row.Image);
                row.ShowFoundCover("https://img.example/found.webp");
                release.Set();
                await Until(() => row.Image != null);

                var first = row.Image;
                releaseFound.Set();
                await Until(() => row.Image != first);
            });
        }

        [Fact]
        public void LeavingAPage_StopsItsDownloads() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var stopped = 0;
            GsWebImages.Open = (_, token) => {
                token.WaitHandle.WaitOne(TimeSpan.FromSeconds(20));
                Interlocked.Increment(ref stopped);
                throw new OperationCanceledException(token);
            };
            try {
                RunOnSta(async () => {
                    var view = NativeView(HubWithCovers());
                    view.Navigate("library");
                    await view.ShowPageAsync();
                    var rows = Assert.IsType<HubContent>(view.DataContext).Covers.ToList();
                    Assert.NotEmpty(rows);

                    // A refresh leaves the page on screen until the new content is there.
                    Assert.All(rows, r => Assert.False(r.Shown.IsCancellationRequested));
                    var one = GsWebImages.LoadAsync("https://img.example/a.jpg", 80, rows[0].Shown);
                    await Task.Delay(50);
                    Assert.False(one.IsCompleted);

                    view.Navigate("achievements");

                    Assert.All(rows, r => Assert.True(r.Shown.IsCancellationRequested));
                    Assert.Null(await one);
                    Assert.True(stopped > 0);

                    // A row that was still waiting for its turn is not downloaded at all.
                    var before = stopped;
                    Assert.Null(await GsWebImages.LoadAsync("https://img.example/b.jpg", 80, rows[0].Shown));
                    Assert.Equal(before, stopped);
                    view.Dispose();
                });
            }
            finally {
                GsWebImages.Open = NoWeb;
            }
        }

        /// <summary>A local web server that sends this once to each caller.</summary>
        private static async Task WithServerAsync(Func<System.Net.Sockets.NetworkStream, Task> answer, Func<string, Task> body) {
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            GsWebImages.Open = GsWebImages.OpenWeb;
            var server = Task.Run(async () => {
                using var client = await listener.AcceptTcpClientAsync();
                var stream = client.GetStream();
                Assert.True(await stream.ReadAsync(new byte[4096]) > 0);
                await answer(stream);
            });
            try {
                await body($"http://127.0.0.1:{((System.Net.IPEndPoint)listener.LocalEndpoint).Port}/a.png");
                await server.WaitAsync(TimeSpan.FromSeconds(20));
            }
            finally {
                GsWebImages.Open = NoWeb;
                listener.Stop();
            }
        }

        [Fact]
        public Task AnImageFromTheWeb_IsReadAndDecoded() => WithServerAsync(async stream => {
            using var png = (System.IO.MemoryStream)Png(1, 2);
            await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {png.Length}\r\nConnection: close\r\n\r\n"));
            await stream.WriteAsync(png.ToArray());
        }, async url => {
            var image = await GsWebImages.LoadAsync(url, 80, default);
            Assert.Equal((80, 160), (image!.PixelWidth, image.PixelHeight));
        });

        [Fact]
        public Task AnImageThatIsTooLarge_IsNotReadToItsEnd() {
            long sent = 0;
            return WithServerAsync(async stream => {
                await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nConnection: close\r\n\r\n"));
                var part = new byte[1024 * 1024];
                try {
                    for (; sent < GsWebImages.MaxBytes * 5L; sent += part.Length) {
                        await stream.WriteAsync(part);
                    }
                }
                catch (System.IO.IOException) {
                    // The reader has hung up, as it should.
                }
            }, async url => {
                await Assert.ThrowsAsync<System.Net.Http.HttpRequestException>(() => GsWebImages.OpenWeb(url, default));
            }).ContinueWith(t => {
                t.GetAwaiter().GetResult();
                Assert.InRange(sent, GsWebImages.MaxBytes / 2, GsWebImages.MaxBytes * 4L);
            }, TaskScheduler.Default);
        }

        [Fact]
        public void ARefresh_DoesNotDownloadTheSameImageAgain() {
            var opened = 0;
            WithWeb(_ => {
                Interlocked.Increment(ref opened);
                return Png();
            }, async () => {
                var first = GameRow("Hades", 8, "https://img.example/8.jpg");
                Assert.Null(first.Image);
                await Until(() => first.Image != null);

                Assert.Same(first.Image, GameRow("Hades", 8, "https://img.example/8.jpg").Image);
                Assert.Equal(1, opened);
                GC.KeepAlive(first);
            });
        }

        [Fact]
        public void ACorrectedLocalCover_DoesNotLeaveTheWrongOne() => RunOnSta(async () => {
            using var temp = TempPluginDir.Create();
            var row = GameRow("Hades", 8);
            row.LocalCover = CoversIn(temp.Path).Find("Hades");
            await ShowsAsync(row, i => i != null);

            var broken = System.IO.Path.Combine(temp.Path, "broken.png");
            System.IO.File.WriteAllText(broken, "not an image");
            row.ShowLocalCover(broken);

            Assert.Null(row.Image);
            await Task.Delay(200);
            Assert.Null(row.Image);
        });

        [Fact]
        public async Task AServerThatNeverAnswers_CanBeStopped() {
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            GsWebImages.Open = GsWebImages.OpenWeb;
            try {
                using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
                var load = GsWebImages.LoadAsync($"https://127.0.0.1:{((System.Net.IPEndPoint)listener.LocalEndpoint).Port}/a.jpg", 80, stop.Token);
                Assert.Same(load, await Task.WhenAny(load, Task.Delay(TimeSpan.FromSeconds(15))));
                Assert.Null(await load);
            }
            finally {
                GsWebImages.Open = NoWeb;
                listener.Stop();
            }
        }

        [Fact]
        public async Task AnAddressThatIsRefused_GivesNoImage() {
            GsWebImages.Open = GsWebImages.OpenWeb;
            try {
                Assert.Null(await GsWebImages.LoadAsync("https://127.0.0.1:1/refused.webp", 80, default));
                Assert.Null(await GsWebImages.LoadAsync("not an address", 80, default));
            }
            finally {
                GsWebImages.Open = NoWeb;
            }
        }

        private const string Original = "11111111-1111-1111-1111-111111111111";
        private const string Remake = "22222222-2222-2222-2222-222222222222";
        private const string OtherSpelling = "33333333-3333-3333-3333-333333333333";
        private const string NoFile = "44444444-4444-4444-4444-444444444444";

        private static GsLocalCovers CoversIn(string folder) {
            // The remake's is upright, to tell the images apart.
            foreach (var (name, height) in new[] { ("original.png", 1), ("remake.png", 2), ("other.png", 1) }) {
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(System.Windows.Media.Imaging.BitmapSource.Create(
                    1, height, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, new byte[4 * height], 4)));
                using var stream = System.IO.File.Create(System.IO.Path.Combine(folder, name));
                encoder.Save(stream);
            }

            return new GsLocalCovers(() => [
                new Game { Id = Original, Name = "Hades", MediaFiles = [new GameMediaFile("Playnite.DesktopCover", "original.png")] },
                new Game { Id = Remake, Name = "Hades (2020)", MediaFiles = [new GameMediaFile("Playnite.DesktopCover", "remake.png")] },
                new Game { Id = OtherSpelling, Name = "Hadès: Édition", MediaFiles = [new GameMediaFile("Playnite.DesktopCover", "other.png")] },
                new Game { Id = NoFile, Name = "Celeste", MediaFiles = [new GameMediaFile("Playnite.DesktopCover", "gone.png")] }
            ], path => System.IO.Path.Combine(folder, path));
        }

        /// <summary>Waits until the row shows an image like this. It can change more than once on the way.</summary>
        private static async Task ShowsAsync(HubRow row, Func<System.Windows.Media.Imaging.BitmapImage?, bool> isRight) {
            var shown = new TaskCompletionSource<bool>();
            void Check() {
                if (isRight(row.Image as System.Windows.Media.Imaging.BitmapImage)) {
                    shown.TrySetResult(true);
                }
            }

            row.PropertyChanged += (_, _) => Check();
            Check();
            Assert.Same(shown.Task, await Task.WhenAny(shown.Task, Task.Delay(TimeSpan.FromSeconds(20))));
        }

        [Theory]
        [InlineData("Hades", "original.png")]
        [InlineData("Hades", "remake.png", Remake)]
        [InlineData("Unknown", "other.png", OtherSpelling)]
        [InlineData("Unknown", "remake.png", Remake, Original)]
        [InlineData("Hades", "original.png", Remake, Original)]
        [InlineData("Hades", "remake.png", OtherSpelling, Remake)]
        [InlineData("Unknown", "remake.png", NoFile, Remake)]
        [InlineData("Hades", "original.png", NoFile)]
        [InlineData("Hades", "original.png", "not in the library")]
        [InlineData("Unknown", null, NoFile)]
        public void LocalCovers_GoByPlayniteId_ThenByTitle(string title, string? expected, params string[] ids) => RunOnSta(() => {
            using var temp = TempPluginDir.Create();
            var found = CoversIn(temp.Path).Find(title, ids);
            Assert.Equal(expected, found == null ? null : System.IO.Path.GetFileName(found));
            return Task.CompletedTask;
        });

        [Fact]
        public void LocalCovers_AreNotUsedInImagesForOthers() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var view = new GsNativeDashboardView(Hub(), _ => new FakeContent(), () => { }, () => { }, CoversIn(temp.Path).Find) { IsOnScreen = () => true };
            var own = GameRow("Hades", 8);
            var shared = GameRow("Hades", 8) with { IsForOthers = true };
            view.Query.Open("Image", (_, _, _) => Task.FromResult(new HubContent { Blocks = { new HubRows(null, [own, shared], string.Empty) } }));
            await view.ShowPageAsync();
            Assert.NotNull(own.LocalCover);
            Assert.Null(shared.LocalCover);
        });

        [Fact]
        public void AdultImages_ChangedElsewhere_AlsoReloadAnOpenPage_ButNotOverAnEdit() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers[GsAdultImages.PreferencesUrl] = """{"showAdultImages":true}""";
            var view = NativeView(hub);
            await view.OnActivatedAsync();
            var shown = new List<bool>();
            var field = new HubField("Name");
            view.Query.Open("Page", (_, _, _) => {
                shown.Add(GsAdultImages.Shows);
                return Task.FromResult(new HubContent { Blocks = { new HubForm(null, [field], new HubAction("Save", _ => Task.FromResult<string?>(null))) } });
            });
            await view.ShowPageAsync();
            field.Text = "Edited";

            // The page is loaded before the answer is there, so it follows the choice of before.
            var preferences = new TaskCompletionSource<HubResponse>();
            hub.Override = path => path == GsAdultImages.PreferencesUrl ? preferences.Task : null;
            var opening = view.OnActivatedAsync();
            preferences.SetResult(await Answer(200, "{}"));
            await opening;
            Assert.Equal([true, true], shown);

            await view.ShowAdultImagesChoiceAsync();
            Assert.Equal(2, shown.Count);
            field.Text = string.Empty;
            await view.ShowAdultImagesChoiceAsync();
            await view.ShowAdultImagesChoiceAsync();
            Assert.Equal([true, true, false], shown);
        });

        [Fact]
        public void AdultImages_ChangedElsewhere_LetASlowPageFinish() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers[GsAdultImages.PreferencesUrl] = """{"showAdultImages":true}""";
            var view = NativeView(hub);
            await view.OnActivatedAsync();
            var started = new List<bool>();
            var content = new TaskCompletionSource<HubContent>();
            view.Query.Open("Page", (_, _, _) => {
                started.Add(GsAdultImages.Shows);
                return content.Task;
            });

            // A load that began with the previous choice is replaced.
            var preferences = new TaskCompletionSource<HubResponse>();
            hub.Override = path => path == GsAdultImages.PreferencesUrl ? preferences.Task : null;
            var opening = view.OnActivatedAsync();
            preferences.SetResult(await Answer(200, "{}"));
            await DrainAsync();
            Assert.Equal([true, false], started);

            // The one that follows the new choice is not, or a page slower than the timer would never be shown.
            Assert.True(view.ShowAdultImagesChoiceAsync().IsCompleted);
            Assert.Equal(2, started.Count);
            var page = new HubContent();
            content.SetResult(page);
            await opening;
            await DrainAsync();
            Assert.Same(page, view.DataContext);
            await view.ShowAdultImagesChoiceAsync();
            Assert.Equal(2, started.Count);
        });

        [Fact]
        public void AdultImages_AfterAFailedReload_AreTriedAgain() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var hub = Hub();
            hub.Answers[GsAdultImages.PreferencesUrl] = """{"showAdultImages":true}""";
            var view = NativeView(hub);
            await view.OnActivatedAsync();
            var started = 0;
            view.Query.Open("Page", (_, _, _) => {
                started++;
                return GsAdultImages.Shows || started > 3 ? Task.FromResult(new HubContent()) : Task.FromException<HubContent>(new HubException("No answer"));
            });
            await view.ShowPageAsync();
            var preferences = new TaskCompletionSource<HubResponse>();
            hub.Override = path => path == GsAdultImages.PreferencesUrl ? preferences.Task : null;
            var opening = view.OnActivatedAsync();
            preferences.SetResult(await Answer(200, "{}"));
            await opening;
            Assert.Equal(3, started);

            // What is on screen still follows the previous choice.
            await view.ShowAdultImagesChoiceAsync();
            await view.ShowAdultImagesChoiceAsync();
            Assert.Equal(4, started);
        });

        [Fact]
        public void LocalCovers_AreCorrected_OnceTheIdsAreKnown() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var answer = new TaskCompletionSource<GameIdsRes?>();
            var asked = 0;
            var games = new GsLocalGames(new FakePlaynite(), () => {
                asked++;
                return answer.Task;
            });
            var view = new GsNativeDashboardView(HubWithCovers(), _ => new FakeContent(), () => { }, () => { }, CoversIn(temp.Path).Find, games) { IsOnScreen = () => true };
            view.Navigate("library");
            await view.OnActivatedAsync();
            HubRow Hades() => Rows(Assert.IsType<HubContent>(view.DataContext)).First(r => r.Title == "Hades");

            // The page does not wait for the IDs.
            var row = Hades();
            Assert.Equal("original.png", System.IO.Path.GetFileName(row.LocalCover));
            await ShowsAsync(row, i => i != null && i.PixelHeight == i.PixelWidth);

            answer.SetResult(Ids((Remake, 8, 8)));
            await ShowsAsync(row, i => i != null && i.PixelHeight > i.PixelWidth);
            Assert.Same(row, Hades());
            Assert.Equal("remake.png", System.IO.Path.GetFileName(row.LocalCover));

            // The next page has them from the start, without another request.
            await view.ShowPageAsync();
            Assert.Equal("remake.png", System.IO.Path.GetFileName(Hades().LocalCover));
            Assert.Equal(1, asked);
        });

        [Fact]
        public void ALocalCoverThatArrivesLater_ReplacesTheOneFromTheServer_AndStays() => WithWeb(_ => Png(1, 2), async () => {
            // The server's covers are upright and the local one is not.
            static bool IsUpright(System.Windows.Media.Imaging.BitmapImage? image) => image != null && image.PixelHeight > image.PixelWidth;
            static bool IsLocal(System.Windows.Media.Imaging.BitmapImage? image) => image != null && !IsUpright(image);
            using var temp = TempPluginDir.Create();
            var file = CoversIn(temp.Path).Find("Hades")!;
            var row = GameRow("Hades", 8);
            Assert.Null(row.Image);
            row.ShowFoundCover("https://img.example/8.webp");
            await ShowsAsync(row, IsUpright);

            row.ShowLocalCover(file);
            await ShowsAsync(row, IsLocal);
            var local = row.Image;

            row.ShowFoundCover("https://img.example/late.webp");
            await Task.Delay(100);
            Assert.Same(local, row.Image);

            // Without the file, the row shows what it would have shown before.
            row.ShowLocalCover(null);
            await ShowsAsync(row, IsUpright);
        });

        [Fact]
        public void LocalCovers_AreCorrected_WhenTheIdsAreThereAtOnce() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var games = new GsLocalGames(new FakePlaynite(), () => Task.FromResult<GameIdsRes?>(Ids((Remake, 8, 8))));
            var view = new GsNativeDashboardView(HubWithCovers(), _ => new FakeContent(), () => { }, () => { }, CoversIn(temp.Path).Find, games) { IsOnScreen = () => true };
            view.Navigate("library");
            await view.OnActivatedAsync();

            var row = Rows(Assert.IsType<HubContent>(view.DataContext)).First(r => r.Title == "Hades");
            Assert.Equal("remake.png", System.IO.Path.GetFileName(row.LocalCover));
        });
    }
}
