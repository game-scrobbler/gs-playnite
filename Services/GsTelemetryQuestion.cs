using System;
using System.Collections.Generic;
using System.Windows;
using GsPlugin.Infrastructure;
using GsPlugin.Models;
using Playnite.SDK;

namespace GsPlugin.Services {
    /// <summary>
    /// Asks once whether the plugin may send error reports and usage data. Nothing is sent
    /// before the answer, and closing the question counts as "no".
    /// </summary>
    internal static class GsTelemetryQuestion {
        /// <param name="dialogs">Playnite's dialogs.</param>
        /// <param name="isStopped">True once the plugin is shutting down.</param>
        /// <param name="save">Stores the answer: error reports allowed, usage data allowed.</param>
        /// <param name="isFirstRun">Reported with the start event, which waits for the answer.</param>
        /// <returns>True when the user was asked and the answer was stored.</returns>
        internal static bool Ask(
            IDialogsFactory dialogs,
            Func<bool> isStopped,
            Action<bool, bool> save,
            bool isFirstRun
        ) {
            // The settings page may have answered it while this was queued.
            if (isStopped() || GsDataManager.IsTrackingPaused || GsDataManager.Data.TelemetryChoiceMade) {
                return false;
            }

            var allowBoth = new MessageBoxOption(
                GsLocalization.Get("LOCGsPluginTelemetryAllowBoth", "Allow both"));
            var errorsOnly = new MessageBoxOption(
                GsLocalization.Get("LOCGsPluginTelemetryErrorsOnly", "Error reports only"));
            var refuse = new MessageBoxOption(
                GsLocalization.Get("LOCGsPluginTelemetryRefuse", "No, send nothing"), false, true);

            var answer = dialogs.ShowMessage(
                GsLocalization.Get("LOCGsPluginTelemetryQuestion",
                    "May this plugin send us error reports (through Sentry) and usage data (through PostHog)?\n\n"
                    + "Error reports tell us what went wrong. Usage data tells us which features are used, "
                    + "for example when a game session starts and ends. Both include the ID of this "
                    + "installation and, if you linked your account, your account ID.\n\n"
                    + "The plugin works the same if you say no. You can change this at any time in the "
                    + "plugin settings, under Privacy Controls."),
                "Game Scrobbler",
                MessageBoxImage.Question,
                new List<MessageBoxOption> { allowBoth, errorsOnly, refuse });

            // Playnite may have shut down, or the data been deleted, with the question open.
            if (isStopped() || GsDataManager.IsTrackingPaused) {
                return false;
            }

            save(answer == allowBoth || answer == errorsOnly, answer == allowBoth);
            GsPostHog.CapturePluginStarted(isFirstRun);
            return true;
        }
    }
}
