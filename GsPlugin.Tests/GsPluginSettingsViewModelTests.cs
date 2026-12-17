using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GsPlugin.Api;
using GsPlugin.Models;
using Xunit;

namespace GsPlugin.Tests {
    [Collection("StaticManagerTests")]
    public class GsPluginSettingsViewModelTests : IDisposable {
        private readonly TempPluginDir _temp;

        public GsPluginSettingsViewModelTests() {
            _temp = TempPluginDir.CreateWithDataManager();
        }

        public void Dispose() {
            _temp.Dispose();
        }

        private void SetSyncData(DateTime? lastSyncAt, int? lastSyncGameCount) {
            GsDataManager.Data.LastSyncAt = lastSyncAt;
            GsDataManager.Data.LastSyncGameCount = lastSyncGameCount;
        }

        [Fact]
        public void LastSyncStatus_ReturnsNeverSynced_WhenBothNull() {
            SetSyncData(null, null);
            Assert.Equal("Never synced", GsPluginSettingsViewModel.LastSyncStatus);
        }

        [Fact]
        public void LastSyncStatus_ReturnsNeverSynced_WhenOnlyLastSyncAtIsNull() {
            SetSyncData(null, 10);
            Assert.Equal("Never synced", GsPluginSettingsViewModel.LastSyncStatus);
        }

        [Fact]
        public void LastSyncStatus_ReturnsNeverSynced_WhenOnlyGameCountIsNull() {
            SetSyncData(DateTime.UtcNow.AddMinutes(-5), null);
            Assert.Equal("Never synced", GsPluginSettingsViewModel.LastSyncStatus);
        }

        [Fact]
        public void LastSyncStatus_ReturnsJustNow_WhenElapsedLessThan1Minute() {
            SetSyncData(DateTime.UtcNow.AddSeconds(-30), 50);
            Assert.Equal("Last synced: 50 games · just now", GsPluginSettingsViewModel.LastSyncStatus);
        }

        [Fact]
        public void LastSyncStatus_ReturnsMinutesAgo_WhenElapsed1Minute() {
            SetSyncData(DateTime.UtcNow.AddMinutes(-1), 100);
            Assert.Equal("Last synced: 100 games · 1 minute ago", GsPluginSettingsViewModel.LastSyncStatus);
        }

        [Fact]
        public void LastSyncStatus_ReturnsMinutesAgo_WhenElapsed30Minutes() {
            SetSyncData(DateTime.UtcNow.AddMinutes(-30), 200);
            Assert.Equal("Last synced: 200 games · 30 minutes ago", GsPluginSettingsViewModel.LastSyncStatus);
        }

        [Fact]
        public void LastSyncStatus_ReturnsMinutesAgo_WhenElapsed59Minutes() {
            SetSyncData(DateTime.UtcNow.AddMinutes(-59), 5);
            Assert.Equal("Last synced: 5 games · 59 minutes ago", GsPluginSettingsViewModel.LastSyncStatus);
        }

        [Fact]
        public void LastSyncStatus_ReturnsHoursAgo_WhenElapsed1Hour() {
            SetSyncData(DateTime.UtcNow.AddHours(-1), 300);
            Assert.Equal("Last synced: 300 games · 1 hour ago", GsPluginSettingsViewModel.LastSyncStatus);
        }

        [Fact]
        public void LastSyncStatus_ReturnsHoursAgo_WhenElapsed5Hours() {
            SetSyncData(DateTime.UtcNow.AddHours(-5), 75);
            Assert.Equal("Last synced: 75 games · 5 hours ago", GsPluginSettingsViewModel.LastSyncStatus);
        }

        [Fact]
        public void LastSyncStatus_ReturnsHoursAgo_WhenElapsed23Hours() {
            SetSyncData(DateTime.UtcNow.AddHours(-23), 10);
            Assert.Equal("Last synced: 10 games · 23 hours ago", GsPluginSettingsViewModel.LastSyncStatus);
        }

        [Fact]
        public void LastSyncStatus_ReturnsDaysAgo_WhenElapsed1Day() {
            SetSyncData(DateTime.UtcNow.AddDays(-1), 500);
            Assert.Equal("Last synced: 500 games · 1 day ago", GsPluginSettingsViewModel.LastSyncStatus);
        }

        [Fact]
        public void LastSyncStatus_ReturnsDaysAgo_WhenElapsed7Days() {
            SetSyncData(DateTime.UtcNow.AddDays(-7), 999);
            Assert.Equal("Last synced: 999 games · 7 days ago", GsPluginSettingsViewModel.LastSyncStatus);
        }

        [Fact]
        public void LastSyncStatus_FormatsGameCountWithThousandsSeparator() {
            SetSyncData(DateTime.UtcNow.AddSeconds(-10), 1234);
            Assert.Equal("Last synced: 1,234 games · just now", GsPluginSettingsViewModel.LastSyncStatus);
        }

        [Fact]
        public void LastSyncStatus_FormatsZeroGames() {
            SetSyncData(DateTime.UtcNow.AddSeconds(-10), 0);
            Assert.Equal("Last synced: 0 games · just now", GsPluginSettingsViewModel.LastSyncStatus);
        }

        [Fact]
        public void DeviceLabel_DefaultOnSettings_IsEmptyString() {
            var settings = new GsPluginSettings();
            Assert.Equal("", settings.DeviceLabel);
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData("", null)]
        [InlineData("   \t  ", null)]
        [InlineData("Gaming PC", "Gaming PC")]
        [InlineData("  Living Room  ", "Living Room")]
        public void NormalizeDeviceLabel_TrimsOrReturnsNull(string raw, string expected) {
            Assert.Equal(expected, GsPluginSettingsViewModel.NormalizeDeviceLabel(raw));
        }

        [Theory]
        [InlineData(null, "Gaming PC", false, "token-1", true)]
        [InlineData("Gaming PC", "Steam Deck", false, "token-1", true)]
        [InlineData("Gaming PC", null, false, "token-1", true)]
        [InlineData("Gaming PC", "   ", false, "token-1", true)]
        [InlineData("Gaming PC", "Gaming PC", false, "token-1", false)]
        [InlineData("Gaming PC", "  Gaming PC  ", false, "token-1", false)]
        [InlineData(null, null, false, "token-1", false)]
        [InlineData(null, "   ", false, "token-1", false)]
        [InlineData(null, "Gaming PC", true, "token-1", false)]
        [InlineData(null, "Gaming PC", false, null, false)]
        [InlineData(null, "Gaming PC", false, "", false)]
        public void ShouldSyncDeviceLabel_ReturnsExpected(
            string previousLabel,
            string newLabel,
            bool isTrackingPaused,
            string installToken,
            bool expected) {
            Assert.Equal(
                expected,
                GsPluginSettingsViewModel.ShouldSyncDeviceLabel(
                    previousLabel, newLabel, isTrackingPaused, installToken));
        }

        private static GsPluginSettingsViewModel CreateViewModelForValidation(string deviceLabel, string theme = "Dark") {
            var vm = (GsPluginSettingsViewModel)FormatterServices.GetUninitializedObject(typeof(GsPluginSettingsViewModel));
            vm.AvailableThemes = new List<string> { "Dark", "Light", "System" };
            vm.Settings = new GsPluginSettings {
                Theme = theme,
                DeviceLabel = deviceLabel
            };
            return vm;
        }

        [Fact]
        public void VerifySettings_AcceptsEmptyAndMaxLengthDeviceLabel() {
            var vmEmpty = CreateViewModelForValidation("");
            Assert.True(vmEmpty.VerifySettings(out var emptyErrors));
            Assert.Empty(emptyErrors);

            var vmMax = CreateViewModelForValidation(new string('a', 50));
            Assert.True(vmMax.VerifySettings(out var maxErrors));
            Assert.Empty(maxErrors);

            var vmPaddedMax = CreateViewModelForValidation("  " + new string('b', 50) + "  ");
            Assert.True(vmPaddedMax.VerifySettings(out var paddedErrors));
            Assert.Empty(paddedErrors);
        }

        [Fact]
        public void VerifySettings_RejectsDeviceLabelLongerThan50Chars() {
            var vm = CreateViewModelForValidation(new string('x', 51));
            Assert.False(vm.VerifySettings(out var errors));
            Assert.Single(errors);
            Assert.Contains("50", errors[0]);
        }

        private sealed class CapturingDeviceLabelHandler : HttpMessageHandler {
            public int Calls;
            public TaskCompletionSource<bool> Called { get; } =
                new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
                Interlocked.Increment(ref Calls);
                Called.TrySetResult(true);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                    Content = new StringContent("{\"success\":true,\"label\":\"Desk PC\"}", Encoding.UTF8, "application/json")
                });
            }
        }

        [Fact]
        public async Task SyncDeviceLabelIfNeeded_CallsApiOnlyWhenChangedAndEligible() {
            var handler = new CapturingDeviceLabelHandler();
            var client = new GsApiClient(new HttpClient(handler));

            // No install token -> does not call API
            GsPluginSettingsViewModel.SyncDeviceLabelIfNeeded(client, null, "Desk PC");
            Assert.Equal(0, handler.Calls);

            // With install token and unchanged label -> does not call API
            GsDataManager.SetInstallTokenIfActive("install-token");
            GsPluginSettingsViewModel.SyncDeviceLabelIfNeeded(client, "Desk PC", "Desk PC");
            Assert.Equal(0, handler.Calls);

            // Null client -> safe no-op
            GsPluginSettingsViewModel.SyncDeviceLabelIfNeeded(null, null, "Desk PC");
            Assert.Equal(0, handler.Calls);

            // Changed label with active token -> calls API
            GsPluginSettingsViewModel.SyncDeviceLabelIfNeeded(client, null, "Desk PC");
            var completed = await Task.WhenAny(handler.Called.Task, Task.Delay(TimeSpan.FromSeconds(5)));
            Assert.Same(handler.Called.Task, completed);
            Assert.Equal(1, handler.Calls);
        }

        [Fact]
        public void ApplySettingsToData_NormalizesAndPersistsDeviceLabel() {
            GsPluginSettingsViewModel.ApplySettingsToData(new GsPluginSettings {
                Theme = "Light",
                DeviceLabel = "  Living Room HTPC  ",
                SyncAchievements = false
            });

            Assert.Equal("Light", GsDataManager.Data.Theme);
            Assert.Equal("Living Room HTPC", GsDataManager.Data.DeviceLabel);
            Assert.False(GsDataManager.Data.SyncAchievements);

            GsPluginSettingsViewModel.ApplySettingsToData(new GsPluginSettings {
                Theme = "Dark",
                DeviceLabel = "   "
            });

            Assert.Null(GsDataManager.Data.DeviceLabel);
        }
    }
}
