using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Models;
using GsPlugin.Services;
using GsPlugin.View;
using Playnite;
using Xunit;

namespace GsPlugin.Tests {
    /// <summary>
    /// Covers the items added to Playnite's own UI. Loc returns message ids in tests, so names
    /// and messages are compared with LocId.
    /// </summary>
    [Collection("StaticManagerTests")]
    public class GsNativeUiTests {
        private readonly List<string> _calls = new();
        private readonly List<string> _messages = new();
        private Func<string, Task<GameDataRes?>> _getGameData = (_) => Task.FromResult<GameDataRes?>(null);

        private GsNativeUi CreateUi() => new GsNativeUi(
            () => Record("dashboard"),
            () => _calls.Add("sync"),
            () => Record("settings"),
            (id) => {
                _calls.Add("data:" + id);
                return _getGameData(id);
            },
            (message) => {
                _messages.Add(message);
                return Task.CompletedTask;
            });

        private Task Record(string call) {
            _calls.Add(call);
            return Task.CompletedTask;
        }

        private static Game SteamGame() => new Game("Portal") { LibraryId = "Crow.Steam" };

        [Fact]
        public void Plugin_SetsXamlId_SoThemesGetThePresenter() {
            Assert.Equal("GameScrobbler", new GsPlugin().XamlId);
        }

        [Fact]
        public void Plugin_WithoutReadableData_OffersNoNativeItems() {
            var plugin = new GsPlugin();

            Assert.Null(plugin.GetAppMenuItemDescriptors(new Plugin.GetAppMenuItemDescriptorsArgs()));
            Assert.Empty(plugin.GetGameMenuItemDescriptors(new Plugin.GetGameMenuItemDescriptorsArgs()));
            Assert.Null(plugin.GetSidebarItemDescriptors(new Plugin.GetSidebarItemDescriptorsArgs()));
            Assert.Null(plugin.GetGlobalSearchItems(new Plugin.GetGlobalSearchItemsArgs()));
        }

        [Fact]
        public async Task AppMenu_EveryDescriptorHasAWorkingItem() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var ui = CreateUi();

            foreach (var descriptor in GsNativeUi.GetAppMenuItemDescriptors()) {
                var item = Assert.Single(ui.GetAppMenuItems(descriptor.Id)!);
                Assert.Equal(descriptor.Name, item.Name);
                await item.InvokeAsync(new MenuItemImpl.InvokeAsyncArgs(item));
            }

            Assert.Equal(["dashboard", "sync", "settings"], _calls);
            Assert.Null(ui.GetAppMenuItems("someone-elses-item"));
        }

        [Fact]
        public void PausedInstall_OffersNothingThatSendsData() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var ui = CreateUi();
            GsDataManager.PerformOptOut();

            Assert.Null(ui.GetAppMenuItems(GsNativeUi.SyncItemId));
            Assert.Null(ui.GetGameMenuItems(GsNativeUi.GameStatsItemId, [SteamGame()]));
            string[] expected = [LocId.menu_open_dashboard, LocId.menu_open_settings];
            Assert.Equal(expected, ui.GetQuickActionItems().Select(i => i.Name));
            Assert.Equal(expected.Select(n => "Game Scrobbler: " + n), ui.GetSearchItems().Select(i => i.Name));
        }

        [Fact]
        public async Task GameStats_OptOutWhileTheMenuIsOpen_SendsNothing() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var item = Assert.Single(CreateUi().GetGameMenuItems(GsNativeUi.GameStatsItemId, [SteamGame()])!);
            GsDataManager.PerformOptOut();

            await item.InvokeAsync(new MenuItemImpl.InvokeAsyncArgs(item));

            Assert.Empty(_calls);
            Assert.Empty(_messages);
        }

        [Fact]
        public void GameMenu_OnlyForOneSyncedGame() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var ui = CreateUi();

            Assert.Single(ui.GetGameMenuItems(GsNativeUi.GameStatsItemId, [SteamGame()])!);
            Assert.Null(ui.GetGameMenuItems(GsNativeUi.GameStatsItemId, []));
            Assert.Null(ui.GetGameMenuItems(GsNativeUi.GameStatsItemId, [SteamGame(), SteamGame()]));
            Assert.Null(ui.GetGameMenuItems(GsNativeUi.GameStatsItemId, [new Game("Manual game")]));
            Assert.Null(ui.GetGameMenuItems("someone-elses-item", [SteamGame()]));
        }

        [Fact]
        public async Task GameStats_RequestFails_ShowsUnavailable() {
            using var temp = TempPluginDir.CreateWithDataManager();
            _getGameData = (_) => throw new InvalidOperationException("boom");
            var game = SteamGame();

            await CreateUi().ShowGameStatsAsync(game);

            Assert.Equal(["data:" + game.Id], _calls);
            Assert.Equal([LocId.game_stats_unavailable], _messages);
        }

        [Fact]
        public void FormatGameStats_TellsNoAnswerFromNoRecord() {
            Assert.Equal(LocId.game_stats_unavailable, GsNativeUi.FormatGameStats("Portal", null));
            Assert.Equal(LocId.game_stats_not_synced, GsNativeUi.FormatGameStats("Portal", new GameDataRes()));
        }

        [Fact]
        public void FormatGameStats_LeavesOutWhatTheGameDoesNotHave() {
            var data = new GameDataDto { playtime_sec = 5400, play_count = 3 };
            var bare = GsNativeUi.FormatGameStats("Portal", new GameDataRes { game = data });
            Assert.StartsWith("Portal", bare);
            Assert.Contains(LocId.game_stats_playtime, bare);
            Assert.DoesNotContain(LocId.game_stats_completion, bare);
            Assert.DoesNotContain(LocId.game_stats_achievements, bare);

            data.completion_status_name = "Beaten";
            data.achievement_count_total = 15;
            var full = GsNativeUi.FormatGameStats("Portal", new GameDataRes { game = data });
            Assert.Contains(LocId.game_stats_completion, full);
            Assert.Contains(LocId.game_stats_achievements, full);
        }

        [Theory]
        [InlineData(SyncLibraryResult.Success, LocId.sync_completed, false)]
        [InlineData(SyncLibraryResult.Skipped, LocId.sync_up_to_date, false)]
        [InlineData(SyncLibraryResult.Cooldown, LocId.sync_cooldown_generic, true)]
        [InlineData(SyncLibraryResult.Error, LocId.sync_failed, true)]
        public async Task SyncOperation_ReportsTheResult(SyncLibraryResult result, string status, bool notifies) {
            using var temp = TempPluginDir.CreateWithDataManager();
            var operation = new GsLibrarySyncOperation(() => Task.FromResult(result), _messages.Add);

            await operation.StartAsync(new BackgroundOperation.StartArgs());
            await operation.StopAsync(new BackgroundOperation.StopArgs());

            Assert.Equal(status, operation.Status);
            Assert.Equal(notifies ? [status] : Array.Empty<string>(), _messages);
        }

        [Fact]
        public async Task SyncOperation_ThrowingSync_EndsAsAnError() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var operation = new GsLibrarySyncOperation(
                () => throw new InvalidOperationException("boom"), _messages.Add);

            await operation.StartAsync(new BackgroundOperation.StartArgs());
            await operation.StopAsync(new BackgroundOperation.StopArgs());

            Assert.Equal(LocId.sync_error, operation.Status);
            Assert.Equal([LocId.sync_error], _messages);
        }

        [Fact]
        public async Task SyncOperation_StartDoesNotWait_AndStopDoes() {
            using var temp = TempPluginDir.CreateWithDataManager();
            var sync = new TaskCompletionSource<SyncLibraryResult>();
            var operation = new GsLibrarySyncOperation(() => sync.Task, _messages.Add);

            await operation.StartAsync(new BackgroundOperation.StartArgs());
            var stop = operation.StopAsync(new BackgroundOperation.StopArgs());
            Assert.False(stop.IsCompleted);

            sync.SetResult(SyncLibraryResult.Success);
            await stop;
            Assert.Equal(LocId.sync_completed, operation.Status);
        }
    }
}
