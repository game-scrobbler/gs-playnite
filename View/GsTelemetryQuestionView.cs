using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using GsPlugin.Infrastructure;
using GsPlugin.Services;

namespace GsPlugin.View {
    /// <summary>
    /// The privacy question: one empty checkbox per choice and a Save button. A choice the
    /// user had already turned off is not offered again.
    /// </summary>
    internal sealed class GsTelemetryQuestionView : UserControl {
        private readonly CheckBox _errorReports;
        private readonly CheckBox _usageData;

        /// <summary>Raised once <see cref="Answer"/> holds the user's choice.</summary>
        internal event EventHandler Saved;

        /// <summary>What the user allowed. Nothing until Save is pressed.</summary>
        internal GsTelemetryAnswer Answer { get; private set; }

        /// <param name="offered">The choices to show.</param>
        /// <param name="isFullscreen">Fullscreen windows have no title bar to name the plugin.</param>
        internal GsTelemetryQuestionView(GsTelemetryAnswer offered, bool isFullscreen = false) {
            var panel = new StackPanel { Margin = new Thickness(20) };

            if (isFullscreen) {
                var name = new TextBlock {
                    Text = GsTelemetryQuestion.WindowTitle,
                    FontSize = 24,
                    Margin = new Thickness(0, 0, 0, 16)
                };
                name.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                panel.Children.Add(name);
            }

            var question = new TextBlock {
                Text = GsLocalization.Get("LOCGsPluginTelemetryQuestion",
                    "May this plugin send us error reports and usage data?\n\n"
                    + "Error reports tell us what went wrong. Usage data tells us which features and "
                    + "screens you use, how often and for how long, and when a game session starts and ends. Both "
                    + "include the ID of this installation and, if you linked your account, your account ID.\n\n"
                    + "The plugin works the same if you say no. You can change this at any time in the "
                    + "plugin settings, under Privacy Controls."),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 16)
            };
            question.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            panel.Children.Add(question);

            _errorReports = AddChoice(panel, offered.ErrorReports,
                GsLocalization.Get("LOCGsPluginTelemetryErrorReports", "Send error reports"));
            _usageData = AddChoice(panel, offered.UsageData,
                GsLocalization.Get("LOCGsPluginTelemetryUsageData", "Send usage data"));

            SaveButton = new Button {
                Content = GsLocalization.Get("LOCGsPluginTelemetrySave", "Save"),
                HorizontalAlignment = HorizontalAlignment.Right,
                MinWidth = 100,
                Margin = new Thickness(0, 12, 0, 0)
            };
            SaveButton.Click += (sender, args) => {
                Answer = new GsTelemetryAnswer(_errorReports?.IsChecked == true, _usageData?.IsChecked == true);
                Saved?.Invoke(this, EventArgs.Empty);
            };
            panel.Children.Add(SaveButton);
            Content = panel;

            // A controller and the arrow keys can only move from an element that has the focus.
            Loaded += (sender, args) => (_errorReports ?? _usageData)?.Focus();

            // A checkbox reacts to Space only, but in Fullscreen mode Enter confirms everywhere.
            KeyDown += (sender, args) => {
                if (args.Key == Key.Enter && args.OriginalSource is CheckBox) {
                    Confirm(args.OriginalSource);
                    args.Handled = true;
                }
            };
        }

        /// <summary>Ticks the focused checkbox or presses Save, for a controller's confirm button.</summary>
        internal void ConfirmFocused() {
            var window = Window.GetWindow(this);
            if (window != null) {
                Confirm(FocusManager.GetFocusedElement(window));
            }
        }

        private void Confirm(object element) {
            if (element is CheckBox box) {
                box.IsChecked = box.IsChecked != true;
            }
            else if (element == SaveButton) {
                SaveButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            }
        }

        internal Button SaveButton { get; }
        internal CheckBox ErrorReportsBox => _errorReports;
        internal CheckBox UsageDataBox => _usageData;

        private static CheckBox AddChoice(Panel panel, bool isOffered, string label) {
            if (!isOffered) {
                return null;
            }

            var box = new CheckBox {
                Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap },
                IsChecked = false,
                Margin = new Thickness(0, 0, 0, 8)
            };
            panel.Children.Add(box);
            return box;
        }
    }
}
