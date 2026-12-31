#nullable enable annotations
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GsPlugin.Infrastructure;
using Playnite;

namespace GsPlugin.View {
    /// <summary>
    /// Shows a part of the dashboard on the whole screen, in a window of its own, and puts it back
    /// afterwards. Escape and a button leave it, and so does everything that changes the page.
    /// </summary>
    /// <param name="owner">Its content is what fills the screen.</param>
    /// <param name="goBack">Closes what is open within the content. Returns false when there was nothing, so that Escape leaves.</param>
    internal sealed class GsHubFullscreen(UserControl owner, Func<bool> goBack) {
        // Replaced in tests, which have no desktop.
        internal static Action<Window> ShowWindow = window => window.Show();

        private Window? _window;
        private Grid? _host;
        private object? _content;
        private TextBlock? _message;
        private IInputElement? _focused;
        private bool _isTelling;

        public bool IsOpen => _window != null;
        internal Window? Shown => _window;

        /// <summary>Raised after the content moved, in either direction.</summary>
        public event Action? Changed;

        public void Open() {
            if (_window != null || owner.Content is not UIElement content) {
                return;
            }

            _focused = Keyboard.FocusedElement;
            _content = content;
            owner.Content = new Border { Height = owner.ActualHeight };
            var window = _window = Create(content);
            owner.Unloaded += Owner_Unloaded;
            owner.IsVisibleChanged += Owner_IsVisibleChanged;
            owner.AddHandler(HubRequestArgs.Event, (RoutedEventHandler)Owner_Request);
            Changed?.Invoke();
            try {
                ShowWindow(window);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) {
                GsLogger.Warn($"Could not show the dashboard in fullscreen: {ex.Message}");
                Close();
            }
        }

        public void Close() {
            var window = _window;
            Restore();
            window?.Close();
        }

        /// <summary>Requests something that does not leave the page. Its result is shown here, because the page's own message is covered.</summary>
        public void Request(HubAction? action) {
            if (action == null) {
                return;
            }

            _isTelling = true;
            try {
                HubRequestArgs.Raise(owner, _window == null ? action : action with {
                    Run = async ct => {
                        var error = await action.Run(ct);
                        if (_message != null) {
                            _message.Text = error ?? action.Done ?? string.Empty;
                        }

                        return error;
                    }
                });
            }
            finally {
                _isTelling = false;
            }
        }

        private Window Create(UIElement content) {
            var message = _message = HubBuild.Text(string.Empty, 13);
            message.VerticalAlignment = VerticalAlignment.Center;
            var exit = new Button { Content = Loc.hub_fullscreen_exit(), ToolTip = "Esc" };
            exit.SetResourceReference(FrameworkElement.StyleProperty, "ActionButton");
            exit.Click += (_, _) => Close();
            var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            DockPanel.SetDock(exit, Dock.Right);
            bar.Children.Add(exit);
            bar.Children.Add(message);

            _host = new Grid();
            _host.Children.Add(content);
            var page = new DockPanel { Margin = new Thickness(24, 16, 24, 16) };
            DockPanel.SetDock(bar, Dock.Top);
            page.Children.Add(bar);
            page.Children.Add(_host);
            var surface = new Border { Child = page };
            surface.SetResourceReference(Border.BackgroundProperty, "ControlBackgroundBrush");
            var window = new Window {
                Title = Loc.hub_fullscreen(),
                Content = surface,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Width = 800,
                Height = 600,

                // The theme's own background can be transparent.
                Background = HubImage.Backdrop(owner),
                Foreground = owner.Foreground,
                FontFamily = owner.FontFamily,
                FontSize = owner.FontSize,
                FlowDirection = owner.FlowDirection
            };
            if (Dashboard() is { } dashboard) {
                window.Resources.MergedDictionaries.Add(dashboard.Resources);
            }

            if (PresentationSource.FromVisual(owner)?.CompositionTarget is { } target) {
                // Maximized on the screen it is on.
                var corner = target.TransformFromDevice.Transform(owner.PointToScreen(default));
                (window.Left, window.Top) = (corner.X, corner.Y);
                window.Owner = Window.GetWindow(owner);
            }

            window.WindowState = WindowState.Maximized;
            window.Loaded += (_, _) => _ = exit.Focus();
            window.Closed += (_, _) => {
                window.Resources.MergedDictionaries.Clear();
                if (_window == window) {
                    Restore();
                }
            };
            window.KeyDown += (_, e) => {
                if (e.Key == Key.Escape) {
                    e.Handled = true;
                    if (!goBack()) {
                        Close();
                    }
                }
            };
            window.AddHandler(HubRequestArgs.Event, (RoutedEventHandler)((_, e) => {
                e.Handled = true;
                Close();
                HubRequestArgs.Raise(owner, ((HubRequestArgs)e).Action);
            }));
            return window;
        }

        /// <summary>The view around the content, whose styles it uses.</summary>
        private UserControl? Dashboard() {
            DependencyObject? parent = VisualTreeHelper.GetParent(owner);
            while (parent != null && parent is not UserControl) {
                parent = VisualTreeHelper.GetParent(parent);
            }

            return parent as UserControl;
        }

        private void Restore() {
            if (_window is not { } window) {
                return;
            }

            owner.Unloaded -= Owner_Unloaded;
            owner.IsVisibleChanged -= Owner_IsVisibleChanged;
            owner.RemoveHandler(HubRequestArgs.Event, (RoutedEventHandler)Owner_Request);
            _window = null;
            _message = null;
            _host!.Children.Clear();
            _host = null;
            owner.Content = _content;
            _content = null;
            var focused = _focused;
            _focused = null;
            Changed?.Invoke();
            if (owner.IsVisible) {
                _ = window.Owner?.Activate();
                _ = owner.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => focused?.Focus()));
            }
        }

        private void Owner_Unloaded(object sender, RoutedEventArgs e) => Close();

        private void Owner_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) {
            if (!owner.IsVisible) {
                Close();
            }
        }

        private void Owner_Request(object sender, RoutedEventArgs e) {
            if (!_isTelling) {
                Close();
            }
        }
    }
}
