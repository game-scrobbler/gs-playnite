#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;

namespace GsPlugin.View {
    /// <summary>One entry in the local library. A game owned in two stores has two.</summary>
    internal sealed record LocalGame(string Id, string Name, string? Source, bool IsInstalled, bool IsBusy);

    /// <summary>What the dashboard can do in Playnite. Call on the UI thread.</summary>
    internal interface IGsPlaynite {
        /// <summary>Fullscreen mode has no library view to switch to.</summary>
        bool CanShowGames { get; }

        /// <summary>The entry with this Playnite ID, or null when it is gone.</summary>
        LocalGame? Find(string id);
        Task StartAsync(string id);
        Task InstallAsync(string id);

        /// <summary>Selects the games in the library. Returns false when a filter hides them all.</summary>
        Task<bool> ShowAsync(IReadOnlyList<string> ids);
    }

    /// <summary>
    /// Offers to play, install or show a game of the dashboard in Playnite. The server says which
    /// local entries are that game, because titles differ between stores.
    /// </summary>
    internal sealed class GsLocalGames(IGsPlaynite playnite, Func<Task<GameIdsRes?>> getIds) {
        private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

        private Dictionary<long, List<string>> _ids = [];
        private Task _loading = Task.CompletedTask;
        private DateTime? _askedAt;
        private DateTime? _syncedAt;
        private bool _hasFailed;

        internal Func<DateTime> Now { get; init; } = () => DateTime.UtcNow;

        /// <summary>Asks the server again when its last answer is old, failed or from before a library sync.</summary>
        public Task RefreshAsync() {
            if (!_loading.IsCompleted) {
                return _loading;
            }

            var syncedAt = GsDataManager.DataOrNull?.LastSyncAt;
            var maxAge = _hasFailed || syncedAt != _syncedAt ? RetryAfter : MaxAge;
            if (_askedAt is { } askedAt && Now() - askedAt < maxAge) {
                return Task.CompletedTask;
            }

            _askedAt = Now();
            _syncedAt = syncedAt;
            return _loading = LoadAsync();
        }

        private async Task LoadAsync() {
            _hasFailed = true;
            if (await getIds() is not { success: true, games: { } games }) {
                return;
            }

            var ids = new Dictionary<long, List<string>>();
            foreach (var game in games.Where(g => !string.IsNullOrEmpty(g.playnite_id))) {
                // The dashboard mostly uses the ID that a game's editions share, but not everywhere.
                foreach (var id in new[] { game.game_id, game.canonical_game_id }.Distinct()) {
                    if (!ids.TryGetValue(id, out var entries)) {
                        ids[id] = entries = [];
                    }

                    entries.Add(game.playnite_id);
                }
            }

            _ids = ids;
            _hasFailed = false;
        }

        /// <summary>The Playnite IDs of this game, as far as the server's last answer says.</summary>
        public IReadOnlyList<string> IdsOf(long gameId) => _ids.TryGetValue(gameId, out var ids) ? ids : [];

        /// <summary>What the user can do with this game, as far as it is in the local library.</summary>
        public IReadOnlyList<HubAction> ActionsFor(long gameId) {
            var entries = Find(gameId);
            if (entries.Count == 0) {
                return [];
            }

            var actions = new List<HubAction>();
            if (!entries.Any(e => e.IsBusy)) {
                var isInstalled = entries.Any(e => e.IsInstalled);
                var offered = entries.Where(e => e.IsInstalled == isInstalled).ToList();
                actions.AddRange(offered.Select((entry, i) => StartOrInstall(entry, offered, gameId) with { IsPrimary = isInstalled && i == 0 }));
            }

            if (playnite.CanShowGames) {
                actions.Add(new(Loc.hub_local_show(), async _ => {
                    var found = Find(gameId).Select(e => e.Id).ToList();
                    return found.Count == 0 ? Loc.hub_local_changed()
                        : await playnite.ShowAsync(found) ? null
                        : Loc.hub_local_hidden();
                }, Done: Loc.hub_local_shown()));
            }

            return actions;
        }

        private List<LocalGame> Find(long gameId) =>
            _ids.TryGetValue(gameId, out var ids) ? ids.Select(playnite.Find).OfType<LocalGame>().ToList() : [];

        private HubAction StartOrInstall(LocalGame entry, IReadOnlyList<LocalGame> offered, long gameId) {
            var play = entry.IsInstalled;
            var store = StoreOf(entry, offered);
            var label = store == null
                ? play ? Loc.hub_local_play() : Loc.hub_local_install()
                : play ? Loc.hub_local_play_from(store) : Loc.hub_local_install_from(store);
            return new(label, async _ => {
                // The page can be older than what the user did in Playnite since, and than the last sync.
                var now = Find(gameId);
                if (now.Any(e => e.IsBusy)) {
                    return Loc.hub_local_busy();
                }

                // Once one entry is installed, the others are not offered either.
                if (now.FirstOrDefault(e => e.Id == entry.Id)?.IsInstalled != play || now.Any(e => e.IsInstalled) != play) {
                    return Loc.hub_local_changed();
                }

                await (play ? playnite.StartAsync(entry.Id) : playnite.InstallAsync(entry.Id));
                return null;
            }, Done: play ? Loc.hub_local_starting(entry.Name) : Loc.hub_local_installing(entry.Name));
        }

        /// <summary>Tells entries apart by their store, and by name within a store. Null for a single one.</summary>
        internal static string? StoreOf(LocalGame entry, IReadOnlyList<LocalGame> offered) =>
            offered.Count == 1 ? null
            : string.IsNullOrEmpty(entry.Source) ? entry.Name
            : offered.Count(e => e.Source == entry.Source) > 1 ? $"{entry.Source}, {entry.Name}"
            : entry.Source;
    }
}
