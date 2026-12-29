using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using System.Runtime.Serialization;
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

        private sealed class SpyDeviceLabelApiProxy : RealProxy {
            private readonly Func<string, Task<DeviceLabelRes>> _onUpdate;
            public List<string> SentLabels { get; } = new List<string>();

            public SpyDeviceLabelApiProxy(Func<string, Task<DeviceLabelRes>> onUpdate)
                : base(typeof(IGsApiClient)) {
                _onUpdate = onUpdate;
            }

            public override IMessage Invoke(IMessage message) {
                var call = (IMethodCallMessage)message;
                var method = (MethodInfo)call.MethodBase;
                if (method.Name == nameof(IGsApiClient.UpdateDeviceLabel)) {
                    var label = call.Args.Length > 0 ? call.Args[0] as string : null;
                    SentLabels.Add(label);
                    return new ReturnMessage(_onUpdate(label), null, 0, call.LogicalCallContext, call);
                }

                return new ReturnMessage(new InvalidOperationException("Unexpected IGsApiClient call: " + method.Name), call);
            }
        }

        [Fact]
        public async Task SyncDeviceLabelAsync_GatesMissingTokenRetriesFailuresAndSerializesUpdates() {
            bool failNext = true;
            var spy = new SpyDeviceLabelApiProxy(label => {
                if (failNext) {
                    return Task.FromResult<DeviceLabelRes>(null);
                }

                return Task.FromResult(new DeviceLabelRes { success = true, label = label });
            });
            var client = (IGsApiClient)spy.GetTransparentProxy();

            // Null client -> safe no-op
            await GsPluginSettingsViewModel.SyncDeviceLabelAsync(null);
            Assert.Empty(spy.SentLabels);

            // No install token -> UpdateDeviceLabel itself is NOT invoked
            GsDataManager.MutateAndSave(d => d.DeviceLabel = "Desk PC");
            await GsPluginSettingsViewModel.SyncDeviceLabelAsync(client);
            Assert.Empty(spy.SentLabels);

            // Failed send leaves LastSyncedDeviceLabel unset so the next call retries
            GsDataManager.SetInstallTokenIfActive("install-token");
            await GsPluginSettingsViewModel.SyncDeviceLabelAsync(client);
            Assert.Single(spy.SentLabels);
            Assert.Equal("Desk PC", spy.SentLabels[0]);
            Assert.Null(GsDataManager.Data.LastSyncedDeviceLabel);

            // Retry succeeds and records LastSyncedDeviceLabel; subsequent unchanged call skips
            failNext = false;
            await GsPluginSettingsViewModel.SyncDeviceLabelAsync(client);
            Assert.Equal(2, spy.SentLabels.Count);
            Assert.Equal("Desk PC", GsDataManager.Data.LastSyncedDeviceLabel);

            await GsPluginSettingsViewModel.SyncDeviceLabelAsync(client);
            Assert.Equal(2, spy.SentLabels.Count);

            // Clearing DeviceLabel sends null and clears LastSyncedDeviceLabel
            GsDataManager.MutateAndSave(d => d.DeviceLabel = null);
            await GsPluginSettingsViewModel.SyncDeviceLabelAsync(client);
            Assert.Equal(3, spy.SentLabels.Count);
            Assert.Null(spy.SentLabels[2]);
            Assert.Null(GsDataManager.Data.LastSyncedDeviceLabel);

            // Concurrent updates serialize so the newer label is sent after the first finishes
            var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var releaseFirst = new TaskCompletionSource<DeviceLabelRes>(TaskCreationOptions.RunContinuationsAsynchronously);
            var orderedSpy = new SpyDeviceLabelApiProxy(label => {
                if (label == "First PC") {
                    firstStarted.TrySetResult(true);
                    return releaseFirst.Task;
                }

                return Task.FromResult(new DeviceLabelRes { success = true, label = label });
            });
            var orderedClient = (IGsApiClient)orderedSpy.GetTransparentProxy();

            GsDataManager.MutateAndSave(d => d.DeviceLabel = "First PC");
            var firstTask = GsPluginSettingsViewModel.SyncDeviceLabelAsync(orderedClient);
            await firstStarted.Task;

            GsDataManager.MutateAndSave(d => d.DeviceLabel = "Second PC");
            var secondTask = GsPluginSettingsViewModel.SyncDeviceLabelAsync(orderedClient);
            Assert.Single(orderedSpy.SentLabels);

            releaseFirst.SetResult(new DeviceLabelRes { success = true, label = "First PC" });
            await Task.WhenAll(firstTask, secondTask);

            Assert.Equal(new[] { "First PC", "Second PC" }, orderedSpy.SentLabels);
            Assert.Equal("Second PC", GsDataManager.Data.LastSyncedDeviceLabel);
        }

        [Fact]
        public void ApplySettingsToData_NormalizesAndPersistsDeviceLabel() {
            GsPluginSettingsViewModel.ApplySettingsToData(new GsPluginSettings {
                Theme = "Light",
                DeviceLabel = "  Living Room HTPC  ",
                SyncAchievements = false
            });

            // Reload from disk to verify persistence, not just in-memory mutation
            GsDataManager.Initialize(_temp.Path, null);
            Assert.Equal("Light", GsDataManager.Data.Theme);
            Assert.Equal("Living Room HTPC", GsDataManager.Data.DeviceLabel);
            Assert.False(GsDataManager.Data.SyncAchievements);

            GsPluginSettingsViewModel.ApplySettingsToData(new GsPluginSettings {
                Theme = "Dark",
                DeviceLabel = "   "
            });

            GsDataManager.Initialize(_temp.Path, null);
            Assert.Null(GsDataManager.Data.DeviceLabel);
        }

        [Fact]
        public void ApplySettingsToData_KeepsTheDashboardChoice() {
            Assert.True(new GsPluginSettings().UseNativeDashboard);

            GsPluginSettingsViewModel.ApplySettingsToData(new GsPluginSettings { UseWebDashboard = true });
            GsDataManager.Initialize(_temp.Path, null);
            Assert.False(GsDataManager.Data.UseNativeDashboard);

            GsPluginSettingsViewModel.ApplySettingsToData(new GsPluginSettings { UseNativeDashboard = true });
            GsDataManager.Initialize(_temp.Path, null);
            Assert.True(GsDataManager.Data.UseNativeDashboard);
        }
    }
}
