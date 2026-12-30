using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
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

        [Theory]
        [InlineData("not an address")]
        [InlineData("https://127.0.0.1:1/refused.webp")]
        public void AFoundCoverThatCannotBeShown_LeavesTheImageOfTheRow(string found) => RunOnSta(async () => {
            const string own = "https://127.0.0.1:1/own.jpg";
            var row = GameRow("Hades", 8, own) with { IsImageGuess = true };
            Assert.NotNull(row.Image);
            var isBack = new TaskCompletionSource<bool>();
            string? Shown() => (row.Image as System.Windows.Media.Imaging.BitmapImage)?.UriSource?.OriginalString;
            row.PropertyChanged += (_, _) => {
                if (Shown() == own) {
                    isBack.TrySetResult(true);
                }
            };

            row.ShowFoundCover(found);

            await Task.WhenAny(isBack.Task, Task.Delay(TimeSpan.FromSeconds(20)));
            Assert.Equal(own, Shown());
        });

        [Fact]
        public void AFoundCover_ReplacesTheLetterThatIsAlreadyShown() => RunOnSta(() => {
            var row = GameRow("Hades", 8);
            Assert.Null(row.Image);
            var changes = new List<string?>();
            row.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

            row.ShowFoundCover("https://127.0.0.1:1/8.webp");

            Assert.Equal([nameof(HubRow.Image)], changes);
            Assert.NotNull(row.Image);
            return Task.CompletedTask;
        });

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

        private static bool IsLocal(System.Windows.Media.Imaging.BitmapImage? image) => image is { UriSource: null };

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
            await ShowsAsync(row, i => IsLocal(i) && i!.PixelHeight == i.PixelWidth);

            answer.SetResult(Ids((Remake, 8, 8)));
            await ShowsAsync(row, i => IsLocal(i) && i!.PixelHeight > i.PixelWidth);
            Assert.Same(row, Hades());
            Assert.Equal("remake.png", System.IO.Path.GetFileName(row.LocalCover));

            // The next page has them from the start, without another request.
            await view.ShowPageAsync();
            Assert.Equal("remake.png", System.IO.Path.GetFileName(Hades().LocalCover));
            Assert.Equal(1, asked);
        });

        [Fact]
        public void ALocalCoverThatArrivesLater_ReplacesTheOneFromTheServer_AndStays() => RunOnSta(async () => {
            using var temp = TempPluginDir.Create();
            var file = CoversIn(temp.Path).Find("Hades")!;
            var row = GameRow("Hades", 8);
            Assert.Null(row.Image);
            row.ShowFoundCover("https://127.0.0.1:1/8.webp");

            row.ShowLocalCover(file);
            await ShowsAsync(row, IsLocal);
            var local = row.Image;

            row.ShowFoundCover("https://127.0.0.1:1/late.webp");
            Assert.Same(local, row.Image);

            // Without the file, the row shows what it would have shown before.
            row.ShowLocalCover(null);
            Assert.False(IsLocal(row.Image as System.Windows.Media.Imaging.BitmapImage));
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
