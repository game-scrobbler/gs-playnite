#nullable enable annotations
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using Microsoft.Win32;

namespace GsPlugin.View {
    /// <summary>Dashboard actions that reach outside the page: clipboard, browser and files.</summary>
    internal static class GsHubShell {
        private const string SiteHost = "gamescrobbler.com";
        internal const string Site = "https://" + SiteHost;
        internal const int MaxImportBytes = 1_000_000;

        // Replaced in tests, which have no desktop.
        internal static Action<string> SetClipboard = Clipboard.SetText;
        internal static Action<BitmapSource, byte[]> SetClipboardImage = (picture, file) => {
            var data = new DataObject();
            data.SetImage(picture);

            // The programs that know this format keep the exact colors.
            data.SetData("PNG", new MemoryStream(file), false);
            Clipboard.SetDataObject(data, true);
        };
        internal static Action<string> OpenUrl = url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        internal static Func<string, string?> AskSavePath = name => {
            var dialog = new SaveFileDialog { FileName = name, Filter = $"*{Path.GetExtension(name)}|*{Path.GetExtension(name)}" };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        };
        internal static Func<string?> AskOpenPath = () => {
            var dialog = new OpenFileDialog { Filter = "*.csv;*.json;*.txt|*.csv;*.json;*.txt|*.*|*.*" };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        };

        internal static Func<string?> AskChatFile = () => {
            var dialog = new OpenFileDialog { Filter = "*.csv;*.json|*.csv;*.json" };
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
        /// subdomains, or a path on the website. Null for everything else, for example a host that
        /// only ends in the same letters.
        /// </summary>
        internal static string? OwnPage(string? url) {
            var address = url is ['/', not ('/' or '\\'), ..] ? Site + url : url;
            return Uri.TryCreate(address, UriKind.Absolute, out var uri)
                && uri.Scheme == Uri.UriSchemeHttps
                && uri.IsDefaultPort
                && uri.UserInfo.Length == 0
                && (uri.IdnHost.Equals(SiteHost, StringComparison.OrdinalIgnoreCase)
                    || uri.IdnHost.EndsWith("." + SiteHost, StringComparison.OrdinalIgnoreCase))
                ? uri.AbsoluteUri
                : null;
        }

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
        public static HubAction SaveImage(string label, Func<CancellationToken, Task<BitmapSource>> draw, string fileName) =>
            Save(label, ct => HubImage.ReadAsync(draw, ct), fileName, Loc.hub_error_image());

        /// <param name="failed">What to say when there is no image.</param>
        public static HubAction CopyImage(Func<CancellationToken, Task<byte[]?>> read, string failed) =>
            new(Loc.hub_copy_image(), async ct => {
                if (await read(ct) is not { } file) {
                    return failed;
                }

                BitmapSource picture;
                try {
                    picture = await Task.Run(() => HubImage.Decode(file), ct);
                }
                catch (Exception ex) when (HubImage.IsFailure(ex)) {
                    GsLogger.Warn($"Could not read a dashboard image: {ex.Message}");
                    return failed;
                }

                try {
                    SetClipboardImage(picture, file);
                    return null;
                }
                catch (Exception ex) when (HubImage.IsFailure(ex)) {
                    GsLogger.Warn($"Could not copy an image: {ex.Message}");
                    return Loc.hub_error_copy();
                }
            }, Done: Loc.hub_copied());

        private static HubAction Save(string label, Func<CancellationToken, Task<byte[]?>> read, string fileName, string? failed = null) =>
            new(label, async ct => {
                if (AskSavePath(fileName) is not { } path) {
                    return Loc.hub_nothing_saved();
                }

                if (await read(ct) is not { } bytes) {
                    return failed ?? Loc.hub_error_download();
                }

                try {
                    await Task.Run(() => File.WriteAllBytes(path, bytes), ct);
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
