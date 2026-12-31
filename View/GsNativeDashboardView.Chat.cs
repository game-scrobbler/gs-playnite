#nullable enable annotations
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using GsPlugin.Api;
using GsPlugin.Infrastructure;

namespace GsPlugin.View {
    /// <summary>The conversation about the user's games.</summary>
    internal partial class GsNativeDashboardView {
        /// <summary>One message of the chat. The answer grows while it arrives.</summary>
        internal sealed class ChatMessage(bool isUser, string text) : INotifyPropertyChanged {
            private string _text = text;
            private string? _note;
            private bool _isIncomplete;

            public event PropertyChangedEventHandler? PropertyChanged;

            public bool IsUser { get; } = isUser;

            public string Text {
                get => _text;
                set => Change(ref _text, value, nameof(Text));
            }

            /// <summary>Shown small below an answer.</summary>
            public string? Note {
                get => _note;
                set => Change(ref _note, value, nameof(Note));
            }

            /// <summary>The answer stopped early, so the user can ask again.</summary>
            public bool IsIncomplete {
                get => _isIncomplete;
                set => Change(ref _isIncomplete, value, nameof(IsIncomplete));
            }

            private void Change<T>(ref T field, T value, string name) {
                field = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
        }

        private static readonly TimeSpan _answerInterval = TimeSpan.FromMilliseconds(120);

        private readonly ObservableCollection<ChatMessage> _chat = [];
        private CancellationTokenSource? _chatRequest;
        private string? _conversationId;
        private GsHubPages.ChatData _chatData = new();

        /// <summary>Goes up with every reading of the chat data and with the account, so that a late answer is dropped.</summary>
        private int _chatDataVersion;

        private void StartChat() {
            ChatList.ItemsSource = _chat;
            ChatPrompts.ItemsSource = GsHubPages.PickChatPrompts(_chatData);
            ChatScope.ItemsSource = new[] { GsHubPages.AllGames };
            ChatScope.SelectedIndex = 0;
        }

        /// <summary>The recent conversations and the platforms to ask about, for an empty chat.</summary>
        internal async Task LoadChatStartAsync() {
            if (_chat.Count > 0) {
                return;
            }

            // Not awaited, because the questions are already there.
            Observe(FitPromptsAsync());
            var recentTask = GsHubPages.RecentConversationsAsync(_hub, Query);
            var sourcesTask = ChatScope.Items.Count > 1 ? null : GsHubPages.ChatSourcesAsync(_hub);
            ChatRecent.ItemsSource = await recentTask;
            ChatRecentPanel.Visibility = Visible(ChatRecent.Items.Count > 0);
            if (sourcesTask != null) {
                ChatScope.ItemsSource = await sourcesTask;
                ChatScope.SelectedIndex = 0;
            }
        }

        /// <summary>Replaces the suggested questions that the user's data cannot answer.</summary>
        private async Task FitPromptsAsync() {
            var version = ++_chatDataVersion;
            var data = await GsHubPages.ChatDataAsync(_hub);
            if (version != _chatDataVersion) {
                return;
            }

            _chatData = data;
            var shown = ChatPrompts.Items.Cast<string>().ToList();
            var fitting = MorePromptsButton.Visibility == Visibility.Visible ? GsHubPages.FitChatPrompts(shown, _chatData) : AllPrompts();
            if (!fitting.SequenceEqual(shown)) {
                ChatPrompts.ItemsSource = fitting;
            }
        }

        private IReadOnlyList<string> AllPrompts() => GsHubPages.ChatPrompts(_chatData).SelectMany(p => p).ToList();

        /// <summary>Puts the question back, so the user can change it before asking again.</summary>
        private void Reuse_Click(object sender, RoutedEventArgs e) {
            if (sender is FrameworkElement { DataContext: ChatMessage answer }
                && _chat.Take(_chat.IndexOf(answer)).LastOrDefault(m => m.IsUser) is { } question) {
                ChatBox.Text = question.Text;
                ChatBox.CaretIndex = ChatBox.Text.Length;
                ChatBox.Focus();
            }
        }

        private void Send_Click(object sender, RoutedEventArgs e) => Observe(SendChatAsync());

        private void ChatBox_PreviewKeyDown(object sender, KeyEventArgs e) {
            // With Shift, the box starts a new line.
            if (e.Key == Key.Enter && Keyboard.Modifiers != ModifierKeys.Shift) {
                e.Handled = true;
                Observe(SendChatAsync());
            }
        }

        private void NewChat_Click(object sender, RoutedEventArgs e) {
            Query.Set(GsHubPages.ChatConversation, string.Empty);
            StartConversation(null);

            // Also ends the loading of a saved conversation, which would replace this one.
            Observe(ShowPageAsync());
        }

        private void ChatHistory_Click(object sender, RoutedEventArgs e) {
            Query.Set(GsHubPages.ChatView, ShowsChat ? GsHubPages.ChatHistory : string.Empty);
            Observe(ShowPageAsync());
        }

        private void StartConversation(string? id) {
            _chatRequest?.Cancel();
            _chatRequest = null;
            _conversationId = id;
            _chat.Clear();
            ChatPrompts.ItemsSource = GsHubPages.PickChatPrompts(_chatData);
            MorePromptsButton.Visibility = Visibility.Visible;
        }

        private void Prompt_Click(object sender, RoutedEventArgs e) =>
            Observe(SendChatAsync((string)((FrameworkElement)sender).DataContext));

        private void MorePrompts_Click(object sender, RoutedEventArgs e) {
            ChatPrompts.ItemsSource = AllPrompts();
            MorePromptsButton.Visibility = Visibility.Collapsed;
        }

        /// <summary>Loads a saved conversation once it was chosen from the saved ones.</summary>
        private async Task ShowConversationAsync(HubQuery query, CancellationToken cancellationToken) {
            var id = query.Get(GsHubPages.ChatConversation);
            if (id == GsHubPages.ChatDeleted) {
                query.Set(GsHubPages.ChatConversation, string.Empty);
                StartConversation(null);
                return;
            }

            if (id.Length == 0 || id == _conversationId) {
                Observe(LoadChatStartAsync());
                return;
            }

            ShowMessage(Loc.native_dashboard_loading());
            var response = await _hub.SendAsync(HttpMethod.Get, GsHubPages.ConversationUrl(id), null, cancellationToken);
            if (cancellationToken.IsCancellationRequested) {
                return;
            }

            query.Set(GsHubPages.ChatConversation, string.Empty);
            if (!response.IsSuccess) {
                ShowMessage(GsHubPages.DescribeFailure(response));
                return;
            }

            StartConversation(id);
            foreach (var message in GsHubPages.Data(response.Body).Items("messages")) {
                var isUser = message.Str("role") == "user";
                var text = message.Str("content") ?? string.Empty;
                _chat.Add(new ChatMessage(isUser, text) { IsIncomplete = !isUser && message.Str("status") == "incomplete" });
            }

            ShowMessage(null);
            ChatScroller.ScrollToEnd();
        }

        /// <param name="prompt">A suggested question to send instead of what the user has typed.</param>
        internal async Task SendChatAsync(string? prompt = null) {
            var text = (prompt ?? ChatBox.Text).Trim();
            if (text.Length == 0 || _chatRequest != null) {
                return;
            }

            using var request = new CancellationTokenSource();
            _chatRequest = request;
            var answer = new ChatMessage(false, "…");
            _chat.Add(new ChatMessage(true, text));
            _chat.Add(answer);
            if (prompt == null) {
                ChatBox.Clear();
            }

            ShowMessage(null);

            var received = string.Empty;
            var clock = Stopwatch.StartNew();
            var shown = TimeSpan.Zero;
            string? error = null;
            try {
                // An empty value would be refused, so what is not set is left out.
                var body = new Dictionary<string, object> { ["message"] = text, ["locale"] = GsHubPages.Locale() };
                if (_conversationId != null) {
                    body["conversationId"] = _conversationId;
                }

                if (ChatScope.SelectedValue is string { Length: > 0 } source) {
                    body["scope"] = new { source };
                }

                await foreach (var item in _hub.StreamAsync("hub/ai-chat/stream", body, request.Token)) {
                    // Another conversation is on screen.
                    if (_chatRequest != request) {
                        return;
                    }

                    switch (item.Str("type")) {
                        case "start":
                            _conversationId = item.Str("conversationId") ?? _conversationId;
                            break;
                        case "token":
                            received += item.Str("token");

                            // Each change lays out the whole answer again.
                            if (clock.Elapsed - shown > _answerInterval) {
                                shown = clock.Elapsed;
                                answer.Text = received;
                                ChatScroller.ScrollToEnd();
                            }

                            break;
                        case "error":
                            error = Loc.hub_chat_failed();
                            break;
                    }
                }

                if (_chatRequest != request) {
                    return;
                }
            }
            catch (Exception) when (_chatRequest != request || request.IsCancellationRequested) {
                return;
            }
            catch (HttpRequestException ex) when (ex is HubRefusedException { StatusCode: HttpStatusCode.Forbidden }) {
                // Most likely the AI terms, which the user can read and accept on that page.
                _chat.Remove(answer);
                _chat.RemoveAt(_chat.Count - 1);
                ChatBox.Text = text;
                if (ShowsChat) {
                    var send = new HubAction(Loc.hub_chat_send(), _ => {
                        Observe(SendChatAsync());
                        return Task.FromResult<string?>(null);
                    });
                    Query.Open(Loc.hub_consent_title(), (hub, consent, ct) => GsHubPages.LoadConsentAsync(hub, consent, send, ct));
                    await ShowPageAsync();
                }

                return;
            }
            catch (HttpRequestException ex) {
                error = ex is HubRefusedException { StatusCode: (HttpStatusCode)429 } ? Loc.hub_error_rate_limited() : Loc.hub_chat_failed();
            }
            catch (Exception ex) {
                error = Loc.hub_chat_failed();
                GsLogger.Warn($"Native dashboard chat failed: {ex.Message}");
            }
            finally {
                if (_chatRequest == request) {
                    _chatRequest = null;
                }
            }

            if (error == null && received.Length == 0) {
                error = Loc.hub_chat_failed();
            }

            answer.Text = received;
            answer.IsIncomplete = error != null;
            if (error == null) {
                answer.Note = Loc.hub_chat_responded(HubFormat.Number(Math.Max(1, Math.Round(clock.Elapsed.TotalSeconds))));
            }

            ChatScroller.ScrollToEnd();

            if (error != null) {
                if (received.Length == 0) {
                    _chat.Remove(answer);
                }

                if (ShowsChat) {
                    ShowMessage(error);
                }
            }
        }
    }
}
