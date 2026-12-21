using System;
using GsPlugin.Services;
using Xunit;

namespace GsPlugin.Tests {
    public class GsNotificationServiceTests {
        [Theory]
        [InlineData("/dashboard/hub/wrapped?year=2026", "https://gamescrobbler.com/dashboard/hub/wrapped?year=2026")]
        [InlineData("/dashboard/hub/settings", "https://gamescrobbler.com/dashboard/hub/settings")]
        [InlineData("https://gamescrobbler.com/link", "https://gamescrobbler.com/link")]
        [InlineData("gs://settings", "gs://settings")]
        public void ResolveActionUrl_ResolvesRelativeAndPreservesOtherUrls(string input, string expected) {
            Assert.Equal(expected, GsNotificationService.ResolveActionUrl(input));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("//evil.example/path")]
        [InlineData("/\\evil.example/path")]
        [InlineData("/dashboard/hub bad")]
        [InlineData("/dashboard\n/evil")]
        [InlineData("/dashboard\u00A0/evil")]
        [InlineData("/dashboard\u2003/evil")]
        [InlineData("/dashboard\u007F/evil")]
        [InlineData("/dashboard\u0085/evil")]
        public void ResolveActionUrl_RejectsEmptyAndMalformedRelativePaths(string input) {
            Assert.Null(GsNotificationService.ResolveActionUrl(input));
        }

        [Fact]
        public void SanitizeForLog_EscapesControlCharacters() {
            var sanitized = GsNotificationService.SanitizeForLog("/ok\r\nforged\u007F\u0007");
            Assert.Equal("/ok\\r\\nforged\\u007F\\u0007", sanitized);
        }

        [Fact]
        public void CreateClickAction_HandlesGsSettingsAndAddons() {
            var settingsOpened = false;
            var addonsOpened = false;
            var service = new GsNotificationService(null, null, Guid.Empty);

            var settingsAction = service.CreateClickAction("gs://settings", openSettings: () => settingsOpened = true);
            var addonsAction = service.CreateClickAction("gs://addons", openAddons: () => addonsOpened = true);

            Assert.NotNull(settingsAction);
            Assert.NotNull(addonsAction);
            settingsAction();
            addonsAction();
            Assert.True(settingsOpened);
            Assert.True(addonsOpened);
        }

        [Fact]
        public void CreateClickAction_ResolvesAndLaunchesRelativePath() {
            string launched = null;
            var service = new GsNotificationService(null, null, Guid.Empty);

            var action = service.CreateClickAction("/dashboard/hub/wrapped?year=2026", url => launched = url);

            Assert.NotNull(action);
            action();
            Assert.Equal("https://gamescrobbler.com/dashboard/hub/wrapped?year=2026", launched);
        }

        [Fact]
        public void CreateClickAction_LaunchesTrustedHttpsUrl() {
            string launched = null;
            var service = new GsNotificationService(null, null, Guid.Empty);

            var action = service.CreateClickAction("https://gamescrobbler.com/link", url => launched = url);

            Assert.NotNull(action);
            action();
            Assert.Equal("https://gamescrobbler.com/link", launched);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("//evil.example/path")]
        [InlineData("/\\evil.example/path")]
        [InlineData("http://gamescrobbler.com/link")]
        [InlineData("https://evil.example/link")]
        [InlineData("javascript:alert(1)")]
        public void CreateClickAction_ReturnsNullForUnsupportedOrUnsafeUrls(string url) {
            string launched = null;
            var service = new GsNotificationService(null, null, Guid.Empty);

            var action = service.CreateClickAction(url, u => launched = u);

            Assert.Null(action);
            Assert.Null(launched);
        }
    }
}
