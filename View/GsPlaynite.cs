#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Playnite.SDK;

namespace GsPlugin.View {
    /// <summary>Playnite 10's library, for the dashboard.</summary>
    internal sealed class GsPlaynite(IPlayniteAPI api) : IGsPlaynite {
        public bool CanShowGames => api.ApplicationInfo.Mode == ApplicationMode.Desktop;

        public LocalGame? Find(string id) =>
            Guid.TryParse(id, out var guid) && api.Database.Games.Get(guid) is { } game
                ? new(id, game.Name, game.Source?.Name, game.IsInstalled, game.IsRunning || game.IsLaunching || game.IsInstalling || game.IsUninstalling)
                : null;

        public Task StartAsync(string id) {
            api.StartGame(Guid.Parse(id));
            return Task.CompletedTask;
        }

        public Task InstallAsync(string id) {
            api.InstallGame(Guid.Parse(id));
            return Task.CompletedTask;
        }

        public Task<bool> ShowAsync(IReadOnlyList<string> ids) {
            var visible = ids.Select(Guid.Parse).Intersect(api.MainView.FilteredGames.Select(g => g.Id)).ToList();
            if (visible.Count > 0) {
                api.MainView.SwitchToLibraryView();
                api.MainView.SelectGames(visible);
            }

            return Task.FromResult(visible.Count > 0);
        }
    }
}
