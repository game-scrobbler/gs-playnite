using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using GsPlugin.Infrastructure;
using GsPlugin.Services;
using Playnite;

namespace GsPlugin.View {
    /// <summary>
    /// The privacy question: allow, refuse, or choose each kind of data with an empty checkbox.
    /// A choice the user had already turned off is not offered again.
    /// </summary>
    internal sealed class GsTelemetryQuestionView : UserControl {
        internal const string PrivacyPolicyUrl = "https://gamescrobbler.com/privacy";

        /// <summary>Raised once <see cref="Answer"/> holds the user's choice.</summary>
        internal event EventHandler? Answered;

        /// <summary>What the user allowed. Nothing until a button is pressed.</summary>
        internal GsTelemetryAnswer Answer { get; private set; }

        /// <param name="offered">The choices to ask about.</param>
        /// <param name="isFullscreen">Fullscreen windows have no title bar to name the plugin.</param>
        /// <param name="openUrl">Opens the privacy policy.</param>
        internal GsTelemetryQuestionView(
            GsTelemetryAnswer offered, bool isFullscreen = false, Action<string>? openUrl = null
        ) {
            var panel = new StackPanel { Margin = new Thickness(20) };
            Content = panel;

            if (isFullscreen) {
                AddText(panel, GsTelemetryQuestion.WindowTitle).FontSize = 24;
            }

            var title = AddText(panel, Loc.telemetry_title());
            title.FontWeight = FontWeights.Bold;

            AddText(panel, DescribeQuestion(offered) + " " + Loc.telemetry_purpose());
            if (offered.ErrorReports) {
                AddText(panel, Loc.telemetry_about_error_reports());
            }

            if (offered.UsageData) {
                AddText(panel, Loc.telemetry_about_usage_data());
            }

            AddText(panel, Loc.telemetry_ids());
            AddText(panel, Loc.telemetry_free_choice());

            PolicyLink = new Hyperlink(new Run(
                Loc.telemetry_privacy_policy())) {
                // Some themes show links without a line.
                TextDecorations = TextDecorations.Underline
            };
            PolicyLink.SetResourceReference(TextElement.ForegroundProperty, "TextBrush");
            PolicyLink.Click += (sender, args) => openUrl?.Invoke(PrivacyPolicyUrl);
            AddText(panel, null).Inlines.Add(PolicyLink);

            var isBoth = offered.ErrorReports && offered.UsageData;

            // Both answers have the same size and style: refusing must be as easy as allowing.
            AllowButton = CreateButton(isBoth
                ? Loc.telemetry_allow_both()
                : Loc.telemetry_allow());
            AllowButton.Click += (sender, args) => SetAnswer(offered);
            RefuseButton = CreateButton(Loc.telemetry_refuse());
            RefuseButton.Click += (sender, args) => SetAnswer(default(GsTelemetryAnswer));

            var buttons = new UniformGrid { Rows = 1, Margin = new Thickness(-4, 4, -4, 0) };
            buttons.Children.Add(AllowButton);
            buttons.Children.Add(RefuseButton);
            panel.Children.Add(buttons);

            if (isBoth) {
                ErrorReportsBox = CreateBox(
                    Loc.telemetry_error_reports());
                UsageDataBox = CreateBox(Loc.telemetry_usage_data());
                SaveButton = CreateButton(Loc.telemetry_save());
                SaveButton.Click += (sender, args) => SetAnswer(
                    new GsTelemetryAnswer(ErrorReportsBox.IsChecked == true, UsageDataBox.IsChecked == true));

                ChooseButton = CreateButton(Loc.telemetry_choose());
                ChooseButton.Click += (sender, args) => {
                    buttons.Children.Clear();
                    panel.Children.Insert(panel.Children.IndexOf(buttons), ErrorReportsBox);
                    panel.Children.Insert(panel.Children.IndexOf(buttons), UsageDataBox);
                    buttons.Children.Add(SaveButton);
                    UpdateLayout();
                    ErrorReportsBox.Focus();
                };
                buttons.Children.Add(ChooseButton);
            }

            // A controller and the arrow keys can only move from an element that has the focus.
            // Never the allow button: a stray key press must not give permission.
            Loaded += (sender, args) => (ChooseButton ?? RefuseButton).Focus();

            // A checkbox reacts to Space only, but in Fullscreen mode Enter confirms everywhere.
            KeyDown += (sender, args) => {
                if (args.Key == Key.Enter && args.OriginalSource is CheckBox) {
                    Confirm(args.OriginalSource);
                    args.Handled = true;
                }
            };
        }

        internal Button AllowButton { get; }
        internal Button RefuseButton { get; }

        /// <summary>Shows the checkboxes and <see cref="SaveButton"/>. These are null when only one choice is offered.</summary>
        internal Button? ChooseButton { get; }
        internal CheckBox? ErrorReportsBox { get; }
        internal CheckBox? UsageDataBox { get; }
        internal Button? SaveButton { get; }
        internal Hyperlink PolicyLink { get; }

        /// <summary>Presses what has the focus, for a controller's confirm button.</summary>
        internal void ConfirmFocused() {
            var window = Window.GetWindow(this);
            if (window != null) {
                Confirm(FocusManager.GetFocusedElement(window));
            }
        }

        private static void Confirm(object? element) {
            if (element is CheckBox box) {
                box.IsChecked = box.IsChecked != true;
            }
            else if (element is ButtonBase button) {
                button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            }
            else if (element is Hyperlink link) {
                link.DoClick();
            }
        }

        private void SetAnswer(GsTelemetryAnswer answer) {
            Answer = answer;
            Answered?.Invoke(this, EventArgs.Empty);
        }

        private static string DescribeQuestion(GsTelemetryAnswer offered) {
            if (!offered.UsageData) {
                return Loc.telemetry_question_error_reports();
            }

            return offered.ErrorReports
                ? Loc.telemetry_question()
                : Loc.telemetry_question_usage_data();
        }

        private static TextBlock AddText(Panel panel, string? text) {
            var block = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
            if (text != null) {
                block.Text = text;
            }

            block.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            panel.Children.Add(block);
            return block;
        }

        private static Button CreateButton(string label) => new Button {
            Content = new TextBlock {
                Text = label,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center
            },
            Margin = new Thickness(4, 0, 4, 0)
        };

        private static CheckBox CreateBox(string label) => new CheckBox {
            Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap },
            IsChecked = false,
            Margin = new Thickness(0, 0, 0, 8)
        };
    }
}
