using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using Microsoft.Win32;
using Playnite;

namespace GsPlugin.View {
    /// <summary>Dashboard actions that reach outside the page: clipboard, browser and files.</summary>
    internal static class GsHubShell {
        private const string SiteHost = "gamescrobbler.com";
        internal const string Site = "https://" + SiteHost;
        internal const int MaxImportBytes = 1_000_000;

        // Replaced in tests, which have no desktop.
        internal static Action<string> SetClipboard = Clipboard.SetText;
        internal static Action<string> OpenUrl = url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        internal static Func<string, string?> AskSavePath = name => {
            var dialog = new SaveFileDialog { FileName = name, Filter = $"*{Path.GetExtension(name)}|*{Path.GetExtension(name)}" };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        };
        internal static Func<string?> AskOpenPath = () => {
            var dialog = new OpenFileDialog { Filter = "*.csv;*.json;*.txt|*.csv;*.json;*.txt|*.*|*.*" };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        };

        public static HubAction Copy(string text, string? label = null) =>
            new(label ?? Loc.hub_copy(), _ => {
                try {
                    SetClipboard(text);
                    return Task.FromResult<string?>(null);
                }
                catch (ExternalException ex) {
                    // Another program can hold the clipboard.
                    GsLogger.Warn($"Could not copy: {ex.Message}");
                    return Task.FromResult<string?>(Loc.hub_error_copy());
                }
            }, Done: Loc.hub_copied());

        /// <summary>Null unless it is an https address.</summary>
        public static HubAction? Browse(string label, string? url) =>
            !HubRow.IsWebImage(url) ? null : new(label, _ => {
                try {
                    OpenUrl(url!);
                    return Task.FromResult<string?>(null);
                }
                catch (Win32Exception ex) {
                    return Task.FromResult<string?>(Loc.open_url_failed_format(ex.Message));
                }
            }, Done: Loc.hub_opened_browser());

        /// <summary>
        /// The address in the form to open, when it is an https page of the website or of one of its
        /// subdomains. Null for everything else, for example a host that only ends in the same letters.
        /// </summary>
        internal static string? OwnPage(string? url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri)
                && uri.Scheme == Uri.UriSchemeHttps
                && uri.IsDefaultPort
                && uri.UserInfo.Length == 0
                && (uri.IdnHost.Equals(SiteHost, StringComparison.OrdinalIgnoreCase)
                    || uri.IdnHost.EndsWith("." + SiteHost, StringComparison.OrdinalIgnoreCase))
                ? uri.AbsoluteUri
                : null;

        /// <summary>Opens the page where the user signs in and links this PC. The dashboard reloads when that is done.</summary>
        public static HubAction Link() =>
            Browse(Loc.hub_link_open(), $"{Site}/link?install_id={Uri.EscapeDataString(GsDataManager.Data.InstallID ?? string.Empty)}")! with { Done = Loc.hub_link_waiting(), IsPrimary = true };

        /// <summary>
        /// For what can only be done in the website's account settings. The browser is never signed
        /// in to a PC that is not linked, so there the only useful step is to link it.
        /// </summary>
        public static HubAction? Settings(string label, string section = "") =>
            GsDataManager.IsAccountLinked ? Browse(label, $"{Site}/dashboard/hub/settings{(section.Length == 0 ? string.Empty : "/" + section)}") : Link() with { IsPrimary = false };

        public static HubAction Save(IGsHubClient hub, string label, Func<string> url, string fileName) =>
            Save(label, ct => hub.DownloadAsync(url(), ct), fileName);

        /// <summary>For an image that is already on screen.</summary>
        public static HubAction SaveBytes(string label, Func<byte[]> read, string fileName) =>
            Save(label, _ => Task.FromResult<byte[]?>(read()), fileName);

        private static HubAction Save(string label, Func<CancellationToken, Task<byte[]?>> read, string fileName) =>
            new(label, async ct => {
                if (AskSavePath(fileName) is not { } path) {
                    return Loc.hub_nothing_saved();
                }

                if (await read(ct) is not { } bytes) {
                    return Loc.hub_error_download();
                }

                try {
                    await File.WriteAllBytesAsync(path, bytes, ct);
                    return null;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                    GsLogger.Warn($"Could not save a dashboard file: {ex.Message}");
                    return Loc.hub_error_save();
                }
            }, Done: Loc.hub_saved());

        public static IReadOnlyList<HubAction> Actions(params HubAction?[] actions) =>
            actions.OfType<HubAction>().ToList();
    }
}
