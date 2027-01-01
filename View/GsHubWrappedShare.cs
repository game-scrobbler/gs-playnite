#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Infrastructure;
using Playnite;

namespace GsPlugin.View {
    /// <summary>Sharing the Play Report: single slides as images, and links for other sites.</summary>
    internal static partial class GsHubPages {
        private static readonly (string id, string name)[] ShareSites = [("x", "X"), ("reddit", "Reddit"), ("bsky", "Bluesky")];

        private static JsonElement QuickReport(JsonElement wrapped) =>
            wrapped.At("data.quick").ValueKind == JsonValueKind.Object ? wrapped.At("data.quick") : wrapped.At("quick");

        private static bool IsShared(JsonElement wrapped) => wrapped.Flag("isPublic") && wrapped.Str("shareToken") != null;

        private static string ShareLink(JsonElement wrapped) => wrapped.Str("shortCode") is { Length: > 0 } code
            ? $"{GsHubShell.Site}/w/{Uri.EscapeDataString(code)}"
            : $"{GsHubShell.Site}/play-report/{Uri.EscapeDataString(wrapped.Str("shareToken") ?? string.Empty)}";

        /// <summary>For a report that is public. The website sends the browser on to each site.</summary>
        private static IEnumerable<HubAction> ShareElsewhere(JsonElement wrapped, int year) {
            var token = Uri.EscapeDataString(wrapped.Str("shareToken")!);
            foreach (var (id, name) in ShareSites) {
                if (GsHubShell.Browse(Loc.hub_share_on(name), $"{GsHubShell.Site}/s/play-report/{token}?to={id}") is { } open) {
                    yield return open;
                }
            }

            var link = ShareLink(wrapped);
            var data = wrapped.At("data");
            var quick = QuickReport(wrapped);
            if (quick.ValueKind == JsonValueKind.Object) {
                if (QuickGames(quick).FirstOrDefault().Str("title") is { } most) {
                    yield return GsHubShell.Copy(Loc.hub_share_discord_quick(HubFormat.Hours(quick.Num("libraryHours")), most, link), Loc.hub_share_discord());
                }

                yield break;
            }

            var games = data.Items("topGames").ToList();
            if (games.FirstOrDefault().Str("title") is { } title) {
                yield return GsHubShell.Copy(
                    Loc.hub_share_discord_text(Text(year), HubFormat.Hours(data.Num("totalPlaytimeHours")), HubFormat.Games(data.Num("uniqueGamesPlayed")), title, link),
                    Loc.hub_share_discord());
            }

            // Only a single most played game can be guessed.
            if (games.Count > 1 && games[0].Num("playtimeHours") is >= 1 and var hours && hours > (games[1].Num("playtimeHours") ?? 0)) {
                yield return GsHubShell.Copy(Loc.hub_share_challenge_text(Text(year), $"{GsHubShell.Site}/play-report/{token}?c=1"), Loc.hub_share_challenge());
            }
        }

        /// <summary>The slides that say something on their own, in the user's words. Null when there are none.</summary>
        private static async Task<HubPicture?> SharePictureAsync(IGsHubClient hub, HubQuery query, JsonElement wrapped, int year, CancellationToken ct) {
            var quick = QuickReport(wrapped);
            var data = wrapped.At("data");
            var isQuick = quick.ValueKind == JsonValueKind.Object;
            var slides = (isQuick ? QuickShareSlides(query, quick) : YearShareSlides(query, data, Text(year))).ToList();
            if (slides.Count == 0) {
                return null;
            }

            var covers = await CoversForOthersAsync(hub, SharedGames(data, quick), ct);
            slides = slides.Select(s => s with { Slide = ForEveryone(s.Slide, covers) }).ToList();
            var isShared = IsShared(wrapped);
            var footer = Join(
                isShared && wrapped.Flag("showName") ? wrapped.Str("ownerName") : null,
                isShared ? ShareLink(wrapped).Substring("https://".Length) : "gamescrobbler.com");
            return new HubPicture(slides, $"my-{Text(year)}-gs-play-report", footer);
        }

        private static List<JsonElement> SharedGames(JsonElement data, JsonElement quick) => data.Items("topGames")
            .Concat(data.Items("monthlyTopGames"))
            .Concat(data.Items("monthlyGames").SelectMany(m => m.Items("games")))
            .Append(data.At("hiddenGem"))
            .Append(data.At("gameAge.oldest"))
            .Concat(quick.Items("topGames"))
            .Concat(quick.Items("libraryTopGames"))
            .Append(quick.At("libraryGameAge.oldest"))
            .Where(g => g.Str("title") != null)
            .ToList();

        private static long SharedId(JsonElement game) =>
            long.TryParse(game.Str("gameId"), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : 0;

        /// <summary>By title, because not every row knows its game's id. Every game of that title must be fit for others.</summary>
        private static async Task<Dictionary<string, string>> CoversForOthersAsync(IGsHubClient hub, List<JsonElement> games, CancellationToken ct) {
            var covers = await GsWebCovers.ForOthersAsync(hub, games.Select(g => (SharedId(g), g.Str("title")!)), ct);
            return games.GroupBy(g => g.Str("title")!)
                .Where(t => t.All(g => !g.Flag("isAdult") && covers.ContainsKey(SharedId(g))))
                .ToDictionary(t => t.Key, t => covers[SharedId(t.First())]);
        }

        /// <summary>Without links, and without covers that may not be fit for others.</summary>
        private static HubSlide ForEveryone(HubSlide slide, Dictionary<string, string> covers) {
            List<HubRow> Rows(IEnumerable<HubRow> rows) => rows.Select(r => r.IsGame && covers.TryGetValue(r.Game, out var cover)
                ? r with { Open = null, ImageUrl = cover, IsForOthers = true, GameId = r.GameId ?? r.Open?.GameId }
                : r with { Open = null, ImageUrl = null, IsGame = false }).ToList();
            return slide with { Pictures = Rows(slide.Pictures), Cards = Rows(slide.Cards) };
        }

        private static IEnumerable<HubPictureSlide> YearShareSlides(HubQuery query, JsonElement data, string year) {
            var hours = data.Num("totalPlaytimeHours") ?? 0;
            var games = data.Items("topGames").ToList();
            if (hours < 1 || games.Count == 0) {
                yield break;
            }

            yield return new(Loc.hub_picture_year(), "outro", new HubSlide(Loc.hub_picture_year(), year) {
                Scene = HubScene.Outro,
                Cards = [
                    new(Loc.native_dashboard_total_playtime(), Value: HubFormat.Hours(hours)) { Mark = new("\uE916", 0) },
                    new(Loc.native_dashboard_games_played(), Value: HubFormat.Number(data.Num("uniqueGamesPlayed"))) { Mark = new("\uE7FC", 2) },
                    new(Loc.native_dashboard_sessions(), Value: HubFormat.Number(data.Num("totalSessions"))) { Mark = new("\uE768", 1) },
                    new(Loc.hub_picture_personality(), Value: WrappedPersona(data, year).name) { Mark = new(PersonaGlyph(data), 4) }
                ],
                Pictures = games.Take(5).Select(g => WrappedGame(query, g)).ToList()
            });
            if (games.Count > 2) {
                yield return new(Loc.hub_picture_top_games(), "top-games", new HubSlide(Join(Loc.hub_picture_top_games(), year), string.Empty) { Scene = HubScene.Ranking, Pictures = Ranked(query, games, "playtimeHours") });
            }

            if (MonthsSlide(data, 3) is { } months) {
                var peak = months.Cards.OrderByDescending(m => m.Progress ?? 0).First();
                yield return new(Loc.hub_picture_months(), "months", months with { Overline = Join(Loc.hub_picture_months(), year), Title = Join(peak.About, peak.Value) });
            }

            if (data.Num("gameAge.age") is { } age) {
                yield return new(Loc.hub_picture_age(), "game-age", AgeSlide(query, data.At("gameAge"), age) with { Overline = Loc.hub_picture_age(), Title = string.Empty });
            }

            // The comparison within one game speaks to the user, so it stays on the page.
            if (Standing(data, year).Take(data.Items("brags").Count()).ToList() is { Count: > 0 } standing) {
                yield return new(Loc.hub_picture_standing(), "standing", new HubSlide(Loc.hub_picture_standing(), string.Empty) { Scene = HubScene.Cards, Cards = standing, Hue = 5 });
            }

            var gem = data.At("hiddenGem");
            if (GemText(gem, year) is { } text) {
                yield return new(Loc.hub_gem_title(), "hidden-gem", new HubSlide(Loc.hub_gem_title(), gem.Str("title") ?? string.Empty) { Scene = HubScene.Game, Text = text, Pictures = [WrappedGame(query, gem)], Hue = 6 });
            }
        }

        private static IEnumerable<HubPictureSlide> QuickShareSlides(HubQuery query, JsonElement quick) {
            var games = QuickGames(quick);
            if (quick.Flag("isPrivateProfile") || games.Count == 0 || (games[0].Num("allTimeHours") ?? 0) < 1) {
                yield break;
            }

            yield return new(Loc.hub_picture_so_far(), "outro", new HubSlide(Loc.hub_picture_so_far(), string.Empty) {
                Scene = HubScene.Outro,
                Cards = [new(Loc.native_dashboard_total_playtime(), Value: HubFormat.Hours(quick.Num("libraryHours"))) { Mark = new("\uE916", 0) }],
                Pictures = games.Take(5).Select(g => WrappedGame(query, g, "allTimeHours")).ToList()
            });
            if (games.Count > 2) {
                yield return new(Loc.hub_picture_top_games(), "top-games", new HubSlide(Loc.hub_picture_top_games(), string.Empty) { Scene = HubScene.Ranking, Pictures = Ranked(query, games, "allTimeHours") });
            }

            if (quick.Num("libraryGameAge.age") is { } age) {
                yield return new(Loc.hub_picture_age(), "game-age", AgeSlide(query, quick.At("libraryGameAge"), age) with { Overline = Loc.hub_picture_age(), Title = string.Empty });
            }
        }
    }
}
