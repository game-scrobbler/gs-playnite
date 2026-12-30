using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Playnite;

namespace GsPlugin.View {
    /// <summary>Playnite 11's library, for the dashboard.</summary>
    internal sealed class GsPlaynite(IPlayniteApi api) : IGsPlaynite {
        /// <summary>From Playnite's own code. The SDK does not name it.</summary>
        private const string LibraryView = "Playnite.library";

        public bool CanShowGames => api.AppInfo.Mode == AppMode.Desktop;

        public LocalGame? Find(string id) =>
            api.Library.Games.Get(id) is { } game
                ? new(id, game.Name ?? string.Empty, SourceOf(game), game.InstallState != InstallState.Uninstalled,
                    api.GetGameState(id) is { State: not ActiveGameState.None })
                : null;

        private string? SourceOf(Game game) => game.SourceId is { Length: > 0 } source ? api.Library.Sources.Get(source)?.Name : null;

        public Task StartAsync(string id) => api.StartGameAsync(api.Library.Games.Get(id)!);

        public Task InstallAsync(string id) => api.InstallGameAsync(api.Library.Games.Get(id)!);

        public async Task<bool> ShowAsync(IReadOnlyList<string> ids) {
            var visible = ids.Intersect(api.MainView.GetFilteredGames().Select(g => g.Id)).ToList();
            if (visible.Count > 0) {
                await api.MainView.SwitchToViewAsync(LibraryView);
                api.MainView.SelectGames(visible);
            }

            return visible.Count > 0;
        }
    }
}
