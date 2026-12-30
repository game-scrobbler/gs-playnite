#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.View;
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

        private static System.IO.Stream NoWeb(string url, CancellationToken cancellationToken) => throw new System.Net.WebException("No web in tests");

        /// <summary>An image of this many pixels each way.</summary>
        private static System.IO.Stream Png(int size) {
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(System.Windows.Media.Imaging.BitmapSource.Create(
                size, size, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, new byte[size * size * 4], size * 4)));
            var data = new System.IO.MemoryStream();
            encoder.Save(data);
            data.Position = 0;
            return data;
        }

        /// <summary>Runs with this in place of the web.</summary>
        private static void WithWeb(Func<string, System.IO.Stream> open, Func<Task> body) {
            GsWebImages.Open = (url, _) => open(url);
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
                ("library", "open", "Hades"), ("library", "open", nameof(Loc.hub_deals)), ("home", "open", nameof(Loc.hub_tonight)), ("recommendations", "open", nameof(Loc.hub_ratings))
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

            var slide = Assert.IsType<HubContent>(view.DataContext).Blocks.OfType<HubStory>().Single().Slides.Single(s => s.Overline == nameof(Loc.hub_story_top_games));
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
        public async Task WebCovers_AskForEveryGame_InPartsTheServerTakes() {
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
            var covers = new GsLocalCovers(() => [new Playnite.SDK.Models.Game { Name = "Hades", CoverImage = "gone.png" }], path => System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString(), path));
            Assert.Null(covers.Find("Hades"));
        }

        [Fact]
        public void ALocalCoverThatIsGone_LeavesTheOneOfTheSameGameFromAnotherStore() {
            using var temp = TempPluginDir.Create();
            var file = System.IO.Path.Combine(temp.Path, "here.png");
            System.IO.File.WriteAllText(file, string.Empty);
            var covers = new GsLocalCovers(() => [
                new Playnite.SDK.Models.Game { Name = "Hades", CoverImage = "gone.png" }, new Playnite.SDK.Models.Game { Name = "HADES", CoverImage = "here.png" }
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
                return url == own ? Png(4) : throw new System.Net.WebException("Not found");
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
        public void AFoundCover_ReplacesTheLetterThatIsAlreadyShown() => WithWeb(url => url == "https://img.example/8.webp" ? Png(4) : NoWeb(url, default), async () => {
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

                return Png(4);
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
                return Png(4);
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
        public void TheBoard_ShowsItsOwnersPhoto_OnceItIsThere(bool isThere) => WithWeb(url => isThere ? Png(4) : NoWeb(url, default), async () => {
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
                return Png(4);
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

        [Fact]
        public void AnImageThatIsTooLarge_IsNotRead() {
            Assert.Equal(5, GsWebImages.ReadAll(new System.IO.MemoryStream(new byte[5])).Length);
            Assert.Throws<System.IO.InvalidDataException>(() => GsWebImages.ReadAll(new System.IO.MemoryStream(new byte[GsWebImages.MaxBytes + 1])));
        }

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
    }
}
