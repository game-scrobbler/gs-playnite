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
        public void ResolveActionUrl_RejectsEmptyAndMalformedRelativePaths(string input) {
            Assert.Null(GsNotificationService.ResolveActionUrl(input));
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
