#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.View;
using Xunit;

namespace GsPlugin.Tests {
    [Collection("StaticManagerTests")]
    public class TranslatedTextTests {
        [Theory]
        [InlineData("de_DE", "Dunkel")]
        [InlineData("en_US", "Dark")]
        [InlineData("ja_JP", "Dark")]
        public void AText_IsInPlaynitesLanguage_OrInEnglish(string languageId, string expected) {
            using (PlayniteLanguage.Use(languageId)) {
                Assert.Equal(expected, Loc.theme_dark());
            }
        }

        [Theory]
        [InlineData("en_US", 1, "1 game")]
        [InlineData("en_US", 0, "0 games")]
        [InlineData("en_US", 2, "2 games")]
        [InlineData("de_DE", 1, "1 Spiel")]
        [InlineData("ru_RU", 1, "1 игра")]
        public void OneGame_IsSingular(string languageId, int count, string expected) {
            using (PlayniteLanguage.Use(languageId)) {
                Assert.Equal(expected, HubFormat.Games(count));
            }
        }

        [Theory]
        [InlineData("Never played", false, "Nicht gespielt")]
        [InlineData("6h remaining", true, "Noch 6 h")]
        [InlineData("6h remaining", false, "")]
        [InlineData("Priority 3", false, "Priorität 3")]
        [InlineData("Priority high", false, "Priority high")]
        [InlineData("h remaining", true, "h remaining")]
        [InlineData("Something new", false, "Something new")]
        public void PlayNextReasons_AreTranslated(string reason, bool isPlayed, string expected) {
            using (PlayniteLanguage.Use("de_DE")) {
                Assert.Equal(expected, GsHubPages.Reason(reason, isPlayed) ?? string.Empty);
            }
        }

        [Theory]
        [InlineData("de_DE", "de")]
        [InlineData("pt_BR", "pt-BR")]
        [InlineData("zh_CN", "zh-CN")]
        [InlineData("ru_RU", "en")]
        [InlineData("hi_IN", "en")]
        [InlineData("ja_JP", "en")]
        public void WrittenTexts_AreAskedForInALanguageTheyExistIn(string languageId, string expected) {
            using (PlayniteLanguage.Use(languageId)) {
                Assert.Equal(expected, GsHubPages.Locale());
            }
        }

        [Fact]
        public void MonthNames_FollowTheTexts_NotWindows() {
            var before = CultureInfo.CurrentCulture;
            try {
                using (PlayniteLanguage.Use("de_DE")) {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-CA");
                    Assert.Equal("Mai", Loc.Culture.DateTimeFormat.GetMonthName(5));

                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-AT");
                    Assert.Equal("de-AT", Loc.Culture.Name);
                }
            }
            finally {
                CultureInfo.CurrentCulture = before;
            }
        }

        [Fact]
        public void EveryTextTheCodeUses_IsInTheDictionary_WithItsParameters() {
            var english = Loc.ReadFile(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Localization", "en_US.xaml"));
            var methods = typeof(Loc).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(m => m.ReturnType == typeof(string) && !m.IsSpecialName).ToList();
            Assert.NotEmpty(methods);
            foreach (var method in methods) {
                var key = string.Empty;
                using (PlayniteLanguage.Use(k => { key = k; return "x"; })) {
                    method.Invoke(null, method.GetParameters().Select(_ => (object)"x").ToArray());
                }

                Assert.True(english.ContainsKey(key), $"{key} is not in en_US.xaml");
                Assert.Equal(method.GetParameters().Length, Placeholders(english[key]).Count);
            }
        }

        [Fact]
        public void EveryLanguage_UsesThePlaceholdersOfTheEnglishText() {
            var folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Localization");
            var english = Loc.ReadFile(Path.Combine(folder, "en_US.xaml"));
            var files = Directory.GetFiles(folder, "*.xaml");
            Assert.Equal(12, files.Length);
            foreach (var file in files) {
                foreach (var text in Loc.ReadFile(file)) {
                    Assert.True(Placeholders(english[text.Key]).SetEquals(Placeholders(text.Value)), $"{Path.GetFileName(file)}: {text.Key}");
                }
            }
        }

        private static HashSet<string> Placeholders(string text) =>
            new(Regex.Matches(text, @"\{\d+\}").Cast<Match>().Select(m => m.Value));

        [Fact]
        public void TheWindowsTimeZone_IsTranslatedForTheServer() {
            Assert.Equal("Europe/Berlin", GsNetPolyfills.IanaTimeZone("W. Europe Standard Time"));
            Assert.Null(GsNetPolyfills.IanaTimeZone("No such zone"));
        }
    }
}
