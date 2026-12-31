#nullable enable annotations
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using Playnite;

namespace GsPlugin.View {
    /// <summary>A file with a list of games for the next question to the chat.</summary>
    /// <param name="Status">What was found in it, or why it cannot be sent.</param>
    /// <param name="UploadId">Names it in the question. Null when it cannot be sent, or not yet.</param>
    internal sealed record HubChatFile(string Path, string Status, string? UploadId = null) {
        /// <summary>An upload does not stay available for long, so an older one is read again.</summary>
        internal static TimeSpan MaxAge = TimeSpan.FromMinutes(14);

        private readonly DateTime _readAt = DateTime.UtcNow;

        public bool IsReading { get; init; }
        public bool IsOutdated => UploadId != null && DateTime.UtcNow - _readAt > MaxAge;
        public string Name => System.IO.Path.GetFileName(Path);
    }

    internal static partial class GsHubPages {
        private const int MaxChatFileBytes = 1024 * 1024;

        /// <summary>What <see cref="Loc.hub_chat_file_attached"/> says in every language. The website uses the same texts.</summary>
        private static readonly HashSet<string> _fileNotes = [
            "File attached", "Datei angehängt", "Archivo adjunto", "Fichier joint", "फ़ाइल जोड़ी गई", "File allegato",
            "Bestand toegevoegd", "Dołączono plik", "Arquivo anexado", "Файл прикреплён", "Dosya eklendi", "已附加文件"
        ];

        private static readonly Regex _backlogName = new(@"game[ _-]name", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
        private static readonly Regex _backlogId = new(@"igdb[ _-]id", RegexOptions.Compiled, TimeSpan.FromSeconds(1));
        private static readonly Regex _shelves = new(@"\bshelves\b", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

        /// <summary>Whether a request makes a new preview, which ends the last one.</summary>
        internal static bool IsImportPreview(string path) => path.EndsWith("/preview", StringComparison.Ordinal);

        /// <summary>Whether a request is about the user's lists or the services that fill them.</summary>
        internal static bool IsAboutLists(string path) =>
            path.StartsWith(ListsUrl, StringComparison.Ordinal) || path.StartsWith(ServicesUrl, StringComparison.Ordinal);

        /// <summary>Leaves out the last line that says a file was attached, in whichever language it was sent.</summary>
        internal static string WithoutFileNote(string message) {
            var start = message.LastIndexOf("\n\n[", StringComparison.Ordinal);
            return start >= 0 && message.EndsWith("]", StringComparison.Ordinal) && _fileNotes.Contains(message[(start + 3)..^1])
                ? message[..start]
                : message;
        }

        /// <summary>The service a file is from, by its first line.</summary>
        internal static string GuessFormat(string content) {
            var text = content.TrimStart('\uFEFF').TrimStart();
            var end = text.IndexOfAny(['\r', '\n']);
            var header = (end < 0 ? text : text[..end]).ToLowerInvariant();
            if (header.StartsWith("backloggery,library", StringComparison.Ordinal)) {
                return "backloggery";
            }

            if (text.StartsWith("[", StringComparison.Ordinal) || text.StartsWith("{", StringComparison.Ordinal) || _shelves.IsMatch(header)) {
                return "grouvee";
            }

            return _backlogName.IsMatch(header) && _backlogId.IsMatch(header) ? "infinite_backlog" : "generic";
        }

        /// <summary>Looks up the games in a file. Nothing is changed by that.</summary>
        internal static async Task<HubChatFile> ReadChatFileAsync(IGsHubClient hub, string path) {
            string content;
            try {
                if (Path.GetExtension(path).ToLowerInvariant() is not (".csv" or ".json") || new FileInfo(path).Length is 0 or > MaxChatFileBytes) {
                    return new HubChatFile(path, Loc.hub_chat_file_failed());
                }

                content = await Task.Run(() => File.ReadAllText(path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                GsLogger.Warn($"Could not read a chat file: {ex.Message}");
                return new HubChatFile(path, Loc.hub_chat_file_failed());
            }

            var response = await hub.SendAsync(HttpMethod.Post, $"{ListsUrl}/import/preview", new { provider = "file", format = GuessFormat(content), content }, CancellationToken.None);
            var preview = Data(response.Body);
            if (!response.IsSuccess || preview.Str("previewId") is not { } id) {
                return new HubChatFile(path, response.Status is 401 or 403 or 404 or 429 ? DescribeFailure(response) : Loc.hub_chat_file_failed());
            }

            var lists = preview.Items("lists").ToList();
            if (lists.Sum(l => l.Num("matched") ?? 0) <= 0) {
                return new HubChatFile(path, Loc.hub_chat_file_empty());
            }

            var found = lists.Select(l => {
                var left = HubFormat.Number((l.Num("unmapped") ?? 0) + (l.Num("ambiguous") ?? 0) + (l.Num("invalid") ?? 0));
                var text = HubFormat.Count(l.Num("matched"), () => Loc.hub_chat_file_ready_one(left), count => Loc.hub_chat_file_ready(count, left));
                return l.Str("name") is { Length: > 0 } name ? $"{name}: {text}" : text;
            });
            return new HubChatFile(path, string.Join("\n", found.Append(Loc.hub_chat_file_privacy())), id);
        }
    }
}
