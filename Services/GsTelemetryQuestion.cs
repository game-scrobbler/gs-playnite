using System;
using System.Diagnostics;
using System.Windows;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using GsPlugin.View;
using Playnite.SDK;
using Playnite.SDK.Events;

namespace GsPlugin.Services {
    /// <summary>What a user allows, or what they can still be asked about.</summary>
    public readonly struct GsTelemetryAnswer {
        public GsTelemetryAnswer(bool errorReports, bool usageData) {
            ErrorReports = errorReports;
            UsageData = usageData;
        }

        public bool ErrorReports { get; }
        public bool UsageData { get; }
    }

    /// <summary>
    /// Asks once whether the plugin may send error reports and usage data. Nothing is sent
    /// before the answer, and closing the window counts as "no".
    /// </summary>
    internal static class GsTelemetryQuestion {
        /// <summary>
        /// The version of the question's text, stored with the answer. Raise it when the
        /// meaning of the text changes, so it stays known what a user agreed to.
        /// </summary>
        internal const int TextVersion = 1;

        private static readonly ILogger _logger = LogManager.GetLogger();

        internal const string WindowTitle = "Game Scrobbler";

        /// <summary>The question on screen, or null.</summary>
        private static GsTelemetryQuestionView _shown;

        /// <param name="showWindow">Shows the question and returns the answer.</param>
        /// <param name="isStopped">True when the plugin is shutting down or cannot ask now.</param>
        /// <param name="save">Stores the answer.</param>
        /// <param name="isFirstRun">Reported with the start event, which waits for the answer.</param>
        /// <returns>True when the user was asked and the answer was stored.</returns>
        internal static bool Ask(
            Func<GsTelemetryAnswer> showWindow,
            Func<bool> isStopped,
            Action<GsTelemetryAnswer> save,
            bool isFirstRun
        ) {
            // The settings page may have answered it while this was queued.
            if (isStopped() || GsDataManager.IsTrackingPaused || GsDataManager.Data.TelemetryChoiceMade) {
                return false;
            }

            var answer = showWindow();

            // Playnite may have shut down, or the data been deleted, with the question open.
            if (isStopped() || GsDataManager.IsTrackingPaused) {
                return false;
            }

            save(answer);
            GsPostHog.CapturePluginStarted(isFirstRun);
            return true;
        }

        /// <summary>Shows the question over Playnite and waits until it is closed.</summary>
        internal static GsTelemetryAnswer ShowWindow(
            IDialogsFactory dialogs, GsTelemetryAnswer offered, bool isFullscreen = false
        ) {
            var view = new GsTelemetryQuestionView(offered, isFullscreen, OpenUrl);
            var window = dialogs.CreateWindow(new WindowCreationOptions {
                ShowMinimizeButton = false,
                ShowMaximizeButton = false,
                ShowCloseButton = true
            });
            window.Title = WindowTitle;
            window.Content = view;
            window.Width = 560;
            window.SizeToContent = SizeToContent.Height;
            window.ResizeMode = ResizeMode.NoResize;
            window.Owner = dialogs.GetCurrentAppWindow();
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            view.Answered += (sender, args) => window.Close();

            _shown = view;
            try {
                window.ShowDialog();
            }
            finally {
                _shown = null;
            }

            return view.Answer;
        }

        private static void OpenUrl(string url) {
            try {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex) {
                _logger.Warn(ex, "Failed to open the privacy policy");
            }
        }

        /// <summary>
        /// Playnite's own controls handle the controller's confirm button, standard ones do not.
        /// Without this, a user without a keyboard or mouse could not leave the question.
        /// </summary>
        internal static void OnControllerButton(
            ControllerInput button, ControllerInputState state, bool isConfirmSwapped
        ) {
            var confirm = isConfirmSwapped ? ControllerInput.B : ControllerInput.A;
            if (state == ControllerInputState.Pressed && button == confirm) {
                _shown?.ConfirmFocused();
            }
        }
    }
}
