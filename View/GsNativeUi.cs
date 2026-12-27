using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.Services;
using Playnite;

namespace GsPlugin.View {
    /// <summary>
    /// Builds the items Game Scrobbler adds to Playnite 11's own UI: the main menu, the game
    /// context menu, the quick-actions sidebar item and keyboard search.
    ///
    /// Playnite persists the item ids in the user's layout and asks for the items again every
    /// time it draws them, whether or not the plugin still lists their descriptors. Whether an
    /// action is available is therefore decided here, when the item is built, and not by
    /// leaving its descriptor out.
    /// </summary>
    internal sealed class GsNativeUi {
        public const string DashboardItemId = "gs-dashboard";
        public const string SyncItemId = "gs-sync";
        public const string SettingsItemId = "gs-settings";
        public const string GameStatsItemId = "gs-game-stats";
        public const string QuickActionsItemId = "gs-quick-actions";

        private const string ProductName = "Game Scrobbler";

        private readonly Func<Task> _openDashboard;
        private readonly Action _syncLibrary;
        private readonly Func<Task> _openSettings;
        private readonly Func<string, Task<GameDataRes?>> _getGameData;
        private readonly Func<string, Task> _showMessage;

        public GsNativeUi(
            Func<Task> openDashboard,
            Action syncLibrary,
            Func<Task> openSettings,
            Func<string, Task<GameDataRes?>> getGameData,
            Func<string, Task> showMessage) {
            _openDashboard = openDashboard;
            _syncLibrary = syncLibrary;
            _openSettings = openSettings;
            _getGameData = getGameData;
            _showMessage = showMessage;
        }

        public static ICollection<MenuItemDescriptor> GetAppMenuItemDescriptors() => [
            new MenuItemDescriptor(DashboardItemId, Loc.menu_open_dashboard(), ProductName),
            new MenuItemDescriptor(SyncItemId, Loc.menu_sync_library(), ProductName),
            new MenuItemDescriptor(SettingsItemId, Loc.menu_open_settings(), ProductName),
        ];

        public static ICollection<MenuItemDescriptor> GetGameMenuItemDescriptors() => [
            new MenuItemDescriptor(GameStatsItemId, Loc.menu_game_stats(), ProductName),
        ];

        public static ICollection<SidebarItemDescriptor> GetSidebarItemDescriptors() => [
            new SidebarItemDescriptor(QuickActionsItemId, Loc.sidebar_quick_actions()) {
                SuggestedPosition = SideBarPosition.Left,
                SupportedPositions = SideBarPosition.All
            },
        ];

        public ICollection<MenuItemImpl>? GetAppMenuItems(string itemId) {
            var actions = GetActions().Where(a => a.Id == itemId).Select(ToMenuItem).ToList();
            return actions.Count > 0 ? actions : null;
        }

        /// <summary>
        /// The per-game entry, offered only for one game that Game Scrobbler would sync: for any
        /// other game the server has nothing to show.
        /// </summary>
        public ICollection<MenuItemImpl>? GetGameMenuItems(string itemId, IReadOnlyList<Game> games) {
            if (itemId != GameStatsItemId || GsDataManager.IsTrackingPaused || games.Count != 1) {
                return null;
            }

            var game = games[0];
            if (string.IsNullOrEmpty(game.Id) || !GsAllowedPlugins.IsAllowed(game)) {
                return null;
            }

            return [new MenuItemImpl(Loc.menu_game_stats(), async (_) => await ShowGameStatsAsync(game))];
        }

        public ICollection<SidebarItem>? GetSidebarItems(string itemId, UIIcon icon) {
            if (itemId != QuickActionsItemId) {
                return null;
            }

            // Playnite caches popup items by default, which would keep offering "Sync" after the
            // user opts out.
            var popup = new SidebarItemPopup((_) => GetQuickActionItems()) { CacheMenuItems = false };
            return [new BasicSidebarItem(icon, popup, tooltip: Loc.sidebar_quick_actions())];
        }

        public List<MenuItemImpl> GetQuickActionItems() => GetActions().Select(ToMenuItem).ToList();

        /// <summary>
        /// Search matches on the item name alone and mixes every plugin's items, so each name
        /// carries the product name.
        /// </summary>
        public ICollection<SearchItem> GetSearchItems() => GetActions()
            .Select(a => new SearchItem($"{ProductName}: {a.Name}", new SearchItemAction(a.Name, a.Invoke)))
            .ToList();

        internal async Task ShowGameStatsAsync(Game game) {
            // The menu can stay open across an opt-out.
            if (GsDataManager.IsTrackingPaused) {
                return;
            }

            string message;
            try {
                message = FormatGameStats(game.Name, await _getGameData(game.Id));
            }
            catch (Exception ex) {
                GsLogger.Warn($"Could not show game stats: {ex.Message}");
                message = Loc.game_stats_unavailable();
            }

            await _showMessage(message);
        }

        internal static string FormatGameStats(string? gameName, GameDataRes? response) {
            // GetGameData returns null for every transport failure; a response without a game is
            // the server saying it has no record of it.
            if (response == null) {
                return Loc.game_stats_unavailable();
            }

            var data = response.game;
            if (data == null) {
                return Loc.game_stats_not_synced();
            }

            var hours = Math.Round(data.playtime_sec / 3600.0, 1).ToString("0.#", CultureInfo.CurrentCulture);
            var lines = new List<string> {
                gameName ?? string.Empty,
                string.Empty,
                Loc.game_stats_playtime(hours),
                Loc.game_stats_play_count(data.play_count.ToString(CultureInfo.CurrentCulture))
            };
            if (!string.IsNullOrEmpty(data.completion_status_name)) {
                lines.Add(Loc.game_stats_completion(data.completion_status_name));
            }

            if ((data.achievement_count_total ?? 0) > 0) {
                lines.Add(Loc.game_stats_achievements(
                    (data.achievement_count_unlocked ?? 0).ToString(CultureInfo.CurrentCulture),
                    data.achievement_count_total!.Value.ToString(CultureInfo.CurrentCulture)));
            }

            return string.Join(Environment.NewLine, lines);
        }

        private static MenuItemImpl ToMenuItem(NativeAction action) =>
            new MenuItemImpl(action.Name, async (_) => await action.Invoke());

        private IEnumerable<NativeAction> GetActions() {
            yield return new NativeAction(DashboardItemId, Loc.menu_open_dashboard(), _openDashboard);
            if (!GsDataManager.IsTrackingPaused) {
                yield return new NativeAction(SyncItemId, Loc.menu_sync_library(), () => {
                    _syncLibrary();
                    return Task.CompletedTask;
                });
            }

            yield return new NativeAction(SettingsItemId, Loc.menu_open_settings(), _openSettings);
        }

        private sealed record NativeAction(string Id, string Name, Func<Task> Invoke);
    }
}
