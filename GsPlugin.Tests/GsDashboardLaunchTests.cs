#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.View;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>Playing, installing and showing a game in Playnite.</summary>
    public partial class GsDashboardTests {
        private sealed class FakePlaynite : IGsPlaynite {
            public Dictionary<string, LocalGame> Games { get; } = [];
            public List<string> Calls { get; } = [];
            public bool CanShowGames { get; set; } = true;
            public bool IsFiltered { get; set; }

            public FakePlaynite Add(string id, bool isInstalled = true, string? source = null, bool isBusy = false, string name = "Hades") {
                Games[id] = new LocalGame(id, name, source, isInstalled, isBusy);
                return this;
            }

            public LocalGame? Find(string id) => Games.TryGetValue(id, out var game) ? game : null;

            public Task StartAsync(string id) {
                Calls.Add($"start {id}");
                return Task.CompletedTask;
            }

            public Task InstallAsync(string id) {
                Calls.Add($"install {id}");
                return Task.CompletedTask;
            }

            public Task<bool> ShowAsync(IReadOnlyList<string> ids) {
                Calls.Add($"show {string.Join(",", ids)}");
                return Task.FromResult(!IsFiltered);
            }
        }

        private static GameIdsRes Ids(params (string local, long id, long canonical)[] games) => new() {
            success = true,
            games = games.Select(g => new GameIdDto { playnite_id = g.local, game_id = g.id, canonical_game_id = g.canonical }).ToList()
        };

        private static async Task<IReadOnlyList<HubAction>> OfferedAsync(FakePlaynite playnite, params string[] ids) {
            var games = new GsLocalGames(playnite, () => Task.FromResult<GameIdsRes?>(Ids(ids.Select(i => (i, 8L, 8L)).ToArray())));
            await games.RefreshAsync();
            return games.ActionsFor(8);
        }

        private static Task<string?> Run(HubAction action) => action.Run(CancellationToken.None);

        [Fact]
        public async Task AnInstalledGame_CanBePlayedAndShown() {
            var playnite = new FakePlaynite().Add("a");
            var actions = await OfferedAsync(playnite, "a");

            Assert.Equal([Loc.hub_local_play(), Loc.hub_local_show()], actions.Select(a => a.Label));
            Assert.Equal([true, false], actions.Select(a => a.IsPrimary));
            Assert.Empty(playnite.Calls);
            foreach (var action in actions) {
                Assert.Null(await Run(action));
            }

            Assert.Equal(["start a", "show a"], playnite.Calls);
        }

        [Fact]
        public async Task AGameThatIsNotInstalled_CanBeInstalled() {
            var playnite = new FakePlaynite().Add("a", isInstalled: false);
            var actions = await OfferedAsync(playnite, "a");

            Assert.Equal([Loc.hub_local_install(), Loc.hub_local_show()], actions.Select(a => a.Label));
            Assert.Null(await Run(actions[0]));
            Assert.Equal(["install a"], playnite.Calls);
        }

        [Fact]
        public async Task SeveralInstalledEntries_AreOfferedOneByOne() {
            var playnite = new FakePlaynite().Add("a", source: "Steam").Add("b", source: "GOG").Add("c", isInstalled: false, source: "Epic");
            var actions = await OfferedAsync(playnite, "a", "b", "c", "gone");

            // The one that is not installed adds nothing to two that can be played.
            Assert.Equal(3, actions.Count);
            await Run(actions[1]);
            await Run(actions[2]);
            Assert.Equal(["start b", "show a,b,c"], playnite.Calls);
        }

        [Fact]
        public void Entries_AreToldApartByStore_ThenByName() {
            var steam = new LocalGame("a", "Hades", "Steam", true, false);
            var other = steam with { Id = "b", Name = "Hades (Beta)" };
            var none = steam with { Id = "c", Source = null };

            Assert.Null(GsLocalGames.StoreOf(steam, [steam]));
            Assert.Equal("Steam", GsLocalGames.StoreOf(steam, [steam, none]));
            Assert.Equal("Hades", GsLocalGames.StoreOf(none, [steam, none]));
            Assert.Equal("Steam, Hades (Beta)", GsLocalGames.StoreOf(other, [steam, other]));
        }

        [Fact]
        public async Task ARunningGame_IsNotStartedAgain() {
            var playnite = new FakePlaynite().Add("a").Add("b");
            var play = (await OfferedAsync(playnite, "a", "b"))[0];

            playnite.Add("b", isBusy: true);
            Assert.Equal(Loc.hub_local_busy(), await Run(play));
            Assert.Equal([Loc.hub_local_show()], (await OfferedAsync(playnite, "a", "b")).Select(a => a.Label));
            Assert.Empty(playnite.Calls);
        }

        [Fact]
        public async Task AnotherEntryThatWasInstalledSince_StopsASecondInstall() {
            var playnite = new FakePlaynite().Add("a", isInstalled: false, source: "Steam").Add("b", isInstalled: false, source: "GOG");
            var install = (await OfferedAsync(playnite, "a", "b"))[0];

            playnite.Add("b", source: "GOG");
            Assert.Equal(Loc.hub_local_changed(), await Run(install));
            Assert.Empty(playnite.Calls);
        }

        [Fact]
        public async Task AnActionOnAnOlderPage_KnowsTheEntriesOfTheLastSync() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var playnite = new FakePlaynite().Add("a").Add("b", isBusy: true);
            var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var answer = Ids(("a", 8, 8));
            var games = new GsLocalGames(playnite, () => Task.FromResult<GameIdsRes?>(answer)) { Now = () => now };
            await games.RefreshAsync();
            var play = games.ActionsFor(8)[0];

            answer = Ids(("a", 8, 8), ("b", 8, 8));
            now = now.AddHours(1);
            await games.RefreshAsync();

            Assert.Equal(Loc.hub_local_busy(), await Run(play));
            Assert.Empty(playnite.Calls);
        }

        [Fact]
        public async Task AGameThatChangedInPlaynite_IsNotTouched() {
            var playnite = new FakePlaynite().Add("a");
            var actions = await OfferedAsync(playnite, "a");

            playnite.Add("a", isInstalled: false);
            Assert.Equal(Loc.hub_local_changed(), await Run(actions[0]));
            playnite.Games.Clear();
            Assert.Equal(Loc.hub_local_changed(), await Run(actions[0]));
            Assert.Equal(Loc.hub_local_changed(), await Run(actions[1]));
            Assert.Empty(playnite.Calls);
        }

        [Fact]
        public async Task Showing_NeedsALibraryView_AndSaysWhenAFilterHidesTheGame() {
            var playnite = new FakePlaynite { IsFiltered = true }.Add("a");
            Assert.Equal(Loc.hub_local_hidden(), await Run((await OfferedAsync(playnite, "a"))[1]));

            playnite.CanShowGames = false;
            Assert.Equal([Loc.hub_local_play()], (await OfferedAsync(playnite, "a")).Select(a => a.Label));
        }

        [Fact]
        public async Task AGame_IsFoundByItsOwnIdAndTheSharedOne() {
            var games = new GsLocalGames(new FakePlaynite().Add("a"), () => Task.FromResult<GameIdsRes?>(Ids(("a", 11, 10), ("gone", 12, 12))));
            await games.RefreshAsync();

            Assert.NotEmpty(games.ActionsFor(11));
            Assert.NotEmpty(games.ActionsFor(10));
            Assert.Empty(games.ActionsFor(12));
            Assert.Empty(games.ActionsFor(13));
        }

        [Fact]
        public async Task TheIds_AreReadAgain_WhenOldFailedOrAfterASync() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var asked = 0;
            GameIdsRes? answer = Ids(("a", 8, 8));
            var games = new GsLocalGames(new FakePlaynite().Add("a"), () => {
                asked++;
                return Task.FromResult(answer);
            }) { Now = () => now };

            async Task<int> AskedAfterAsync(double minutes) {
                now = now.AddMinutes(minutes);
                await games.RefreshAsync();
                return asked;
            }

            Assert.Equal(1, await AskedAfterAsync(0));
            Assert.Equal(1, await AskedAfterAsync(9));
            answer = null;
            Assert.Equal(2, await AskedAfterAsync(1));
            Assert.Equal(2, await AskedAfterAsync(0.5));
            Assert.Equal(3, await AskedAfterAsync(0.5));

            // A failure keeps what is known.
            Assert.NotEmpty(games.ActionsFor(8));

            answer = Ids();
            Assert.Equal(4, await AskedAfterAsync(1));
            Assert.Empty(games.ActionsFor(8));
            Assert.Equal(4, await AskedAfterAsync(2));
            GsDataManager.MutateAndSave(d => d.LastSyncAt = now);
            Assert.Equal(5, await AskedAfterAsync(0));
        }

        private static IEnumerable<T> Shown<T>(DependencyObject root) where T : DependencyObject {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T match) {
                    yield return match;
                }

                foreach (var inner in Shown<T>(child)) {
                    yield return inner;
                }
            }
        }

        private static List<HubAction> ButtonsOf(GsNativeDashboardView view) =>
            Shown<Button>(view).Where(b => b.IsVisible || b.Visibility == Visibility.Visible).Select(b => b.DataContext).OfType<HubAction>().ToList();

        [Fact]
        public void TheActions_AppearOnAPageThatIsAlreadyShown() => RunOnSta(async () => {
            using var temp = TempPluginDir.CreateWithDataManager();
            var playnite = new FakePlaynite().Add("a").Add("b", isInstalled: false, name: "Portal");
            var answer = new TaskCompletionSource<GameIdsRes?>();
            var view = new GsNativeDashboardView(Hub(), _ => new FakeContent(), () => { }, () => { },
                localGames: new GsLocalGames(playnite, () => answer.Task)) { IsOnScreen = () => true };
            await view.OnActivatedAsync();
            await RenderAsync(view);
            Assert.DoesNotContain(ButtonsOf(view), a => a.Label == Loc.hub_local_install());

            answer.SetResult(Ids(("a", 8, 8), ("b", 7, 7)));
            await RenderAsync(view);
            await RenderAsync(view);

            // "Play next" shows its games as cards with buttons.
            Assert.Contains(ButtonsOf(view), a => a.Label == Loc.hub_local_install());

            // A cover has them in its menu, before its other actions.
            view.Navigate("library");
            await DrainAsync();
            var cover = Rows(Assert.IsType<HubContent>(view.DataContext)).First(r => r.Title == "Hades");
            Assert.Equal([Loc.hub_local_play(), Loc.hub_local_show()], view.CoverMenu(cover).Items.Cast<MenuItem>().Take(2).Select(i => (string)i.Header));
            Assert.True(cover.Actions!.Count > 0);

            // The game's own page has them as buttons, with one main button.
            await view.RunActionAsync(cover.Open!);
            await RenderAsync(view);
            var hero = Rows(Assert.IsType<HubContent>(view.DataContext)).First();
            Assert.Equal(Loc.hub_local_play(), hero.HeroActions.Single(a => a.IsPrimary).Label);
            var play = ButtonsOf(view).First(a => a.Label == Loc.hub_local_play());

            await view.RunActionAsync(play);
            Assert.Equal(["start a"], playnite.Calls);
            Assert.Equal(play.Done, view.MessageText.Text);
        });

        [Fact]
        public void ARowInAList_KeepsItsButtons_AndGetsAMenu() {
            var own = new HubAction("Remove", _ => Task.FromResult<string?>(null));
            var row = new HubRow("Hades", Actions: [own], IsGame: true) { GameId = 8 };
            Assert.False(row.HasMenu);

            row.ShowLocalActions([own with { Label = "Play" }]);

            Assert.True(row.HasMenu);
            Assert.Equal(["Remove"], row.SideActions!.Select(a => a.Label));
            Assert.Equal(["Play", "Remove"], row.AllActions.Select(a => a.Label));
        }
    }
}
