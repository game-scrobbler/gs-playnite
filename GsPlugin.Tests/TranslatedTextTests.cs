using System;
using System.Globalization;
using GsPlugin.Models;
using GsPlugin.View;
using Playnite;
using Xunit;

namespace GsPlugin.Tests {
    [Collection("StaticManagerTests")]
    public class TranslatedTextTests {
        [Theory]
        [InlineData("de_DE", "Nie synchronisiert")]
        [InlineData("en_US", "Never synced")]
        [InlineData("ja_JP", "Never synced")]
        public void AText_IsInPlaynitesLanguage_OrInEnglish(string languageId, string expected) {
            using (PlayniteLanguage.Use(languageId)) {
                Assert.Equal(expected, Loc.never_synced());
                Assert.Equal(expected, new LocalizedString("never_synced").ProvideValue(null));
            }
        }

        [Fact]
        public void AMissingFile_StillFillsTheParameters() {
            using (PlayniteLanguage.Use("ja_JP")) {
                Assert.Equal("Last synced: 5 games · 1 minute ago", Loc.last_synced_format(5, GsTime.FormatElapsed(TimeSpan.FromMinutes(1))));
            }
        }

        [Fact]
        public void Times_AreTranslated() {
            using (PlayniteLanguage.Use("de_DE")) {
                Assert.Equal(Loc.elapsed_hours_format(5), GsTime.FormatElapsed(TimeSpan.FromHours(5)));
                Assert.Contains("5", GsTime.FormatElapsed(TimeSpan.FromHours(5)));
                Assert.DoesNotContain("ago", GsTime.FormatElapsed(TimeSpan.FromHours(5)));
                Assert.Equal(Loc.remaining_hours_minutes_format(1, 30), GsTime.FormatRemaining(TimeSpan.FromMinutes(90)));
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
    }
}
