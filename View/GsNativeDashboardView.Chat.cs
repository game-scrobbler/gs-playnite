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

            /// <summary>What the user typed, when the message says more than that.</summary>
            public string? Question { get; init; }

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
        private HubChatFile? _chatFile;

        /// <summary>Goes up when another conversation starts, so that a question which waits for its file is not sent there.</summary>
        private int _conversations;

        /// <summary>The server keeps only the last preview of an import. Null while one is made or after one failed.</summary>
        private string? _lastPreviewId;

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
                ChatBox.Text = question.Question ?? question.Text;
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
            DropSavedScope(Query);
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
            _conversations++;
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

        private static void DropSavedScope(HubQuery query) {
            if (query.Scope?.IsSaved == true) {
                query.Scope = null;
            }
        }

        /// <summary>The scope belongs to the tab, also while another page is open in it.</summary>
        private HubChatScope? CurrentScope => _queries.TryGetValue("chat", out var chat) ? chat.Scope : null;

        /// <summary>Shows what the next question is about. A scope takes the place of the selected platform.</summary>
        private void ShowScope() {
            var scope = CurrentScope;
            ChatScopeCard.Visibility = Visible(scope != null);
            ChatScope.Visibility = Visible(scope == null);
            ChatScopeTitle.Text = scope?.Title ?? Loc.hub_scope_title();
            ChatScopeDetail.Text = scope?.Describe() ?? string.Empty;
            ChatScopePrompt.Visibility = Visible(scope?.Prompt != null);
        }

        private void ScopePrompt_Click(object sender, RoutedEventArgs e) {
            if (CurrentScope?.Prompt is { } prompt) {
                ChatBox.Text = prompt;
                ChatBox.CaretIndex = ChatBox.Text.Length;
                ChatBox.Focus();
            }
        }

        private void ScopeClear_Click(object sender, RoutedEventArgs e) {
            if (_queries.TryGetValue("chat", out var chat)) {
                chat.Scope = null;
            }

            ShowScope();
            ChatBox.Focus();
        }

        private void AttachFile_Click(object sender, RoutedEventArgs e) {
            if (GsHubShell.AskChatFile() is { } path) {
                Observe(AttachChatFileAsync(path));
            }
        }

        private void RemoveFile_Click(object sender, RoutedEventArgs e) => RemoveChatFile();

        private void RemoveChatFile() => ShowChatFile(null);

        private void ShowChatFile(HubChatFile? file) {
            _chatFile = file;
            ChatFileCard.Visibility = Visible(file != null);
            ChatFileName.Text = file?.Name ?? string.Empty;
            ChatFileStatus.Text = file?.Status ?? string.Empty;
        }

        /// <summary>Reads a file for the next question. It takes the place of an earlier one.</summary>
        internal async Task AttachChatFileAsync(string path) {
            var reading = new HubChatFile(path, Loc.hub_chat_file_reading()) { IsReading = true };
            ShowChatFile(reading);
            var file = await GsHubPages.ReadChatFileAsync(_hub, path);

            // Removed or replaced meanwhile, or the account changed.
            if (ReferenceEquals(_chatFile, reading)) {
                ShowChatFile(file);
            }
        }

        /// <summary>Loads a saved conversation once it was chosen from the saved ones.</summary>
        private async Task ShowConversationAsync(HubQuery query, CancellationToken cancellationToken) {
            var id = query.Get(GsHubPages.ChatConversation);
            if (id == GsHubPages.ChatDeleted) {
                query.Set(GsHubPages.ChatConversation, string.Empty);
                DropSavedScope(query);
                StartConversation(null);
                id = string.Empty;
            }

            ShowScope();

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
            query.Scope = HubChatScope.Read(GsHubPages.Data(response.Body).At("scope"));
            ShowScope();
            foreach (var message in GsHubPages.Data(response.Body).Items("messages")) {
                var isUser = message.Str("role") == "user";
                var text = message.Str("content") ?? string.Empty;
                _chat.Add(new ChatMessage(isUser, text) {
                    Question = isUser ? GsHubPages.WithoutFileNote(text) : null,
                    IsIncomplete = !isUser && message.Str("status") == "incomplete"
                });
            }

            ShowMessage(null);
            ChatScroller.ScrollToEnd();
        }

        /// <summary>Not over something the user has typed since.</summary>
        private void PutBack(string question) {
            if (ChatBox.Text.Trim().Length == 0) {
                ChatBox.Text = question;
                ChatBox.CaretIndex = question.Length;
            }
        }

        /// <param name="prompt">A question to send instead of what the user has typed.</param>
        /// <param name="withFile">Sends the attached file with <paramref name="prompt"/> too.</param>
        internal async Task SendChatAsync(string? prompt = null, bool withFile = false) {
            var question = (prompt ?? ChatBox.Text).Trim();
            var file = prompt == null || withFile ? _chatFile : null;
            if (_chatRequest != null || file is { IsReading: true }) {
                return;
            }

            if (file?.UploadId != null && (file.IsOutdated || file.UploadId != _lastPreviewId)) {
                var conversation = _conversations;
                await AttachChatFileAsync(file.Path);
                if (_chatFile?.UploadId != null && conversation == _conversations) {
                    // The user can have typed something else since.
                    await SendChatAsync(question, withFile: true);
                }

                return;
            }

            // One that was refused says so itself, and stays until the user removes it.
            if (file?.UploadId == null) {
                file = null;
            }

            var text = file == null
                ? question
                : $"{(question.Length > 0 ? question : Loc.hub_chat_file_import())}\n\n[{Loc.hub_chat_file_attached()}]";
            if (text.Length == 0) {
                return;
            }

            if (file != null && text.Length > ChatBox.MaxLength) {
                ShowMessage(Loc.hub_chat_file_too_long());
                return;
            }

            using var request = new CancellationTokenSource();
            _chatRequest = request;
            var answer = new ChatMessage(false, "…");
            _chat.Add(new ChatMessage(true, text) { Question = question.Length > 0 || file == null ? question : Loc.hub_chat_file_import() });
            _chat.Add(answer);

            // A question that is sent again can be in the box too.
            if (ChatBox.Text.Trim() == question) {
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

                if (CurrentScope is { } scope) {
                    body["scope"] = scope.ToBody();
                }
                else if (ChatScope.SelectedValue is string { Length: > 0 } source) {
                    body["scope"] = new { source };
                }

                if (file?.UploadId is { } upload) {
                    body["attachedFile"] = upload;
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
                PutBack(question);
                if (ShowsChat) {
                    var send = new HubAction(Loc.hub_chat_send(), _ => {
                        Observe(SendChatAsync(question, file != null));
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

                // After a failure it stays for the next try.
                if (file != null && ReferenceEquals(_chatFile, file)) {
                    RemoveChatFile();
                }
            }

            ChatScroller.ScrollToEnd();

            if (error != null) {
                if (received.Length == 0) {
                    _chat.Remove(answer);
                    PutBack(question);
                }

                if (ShowsChat) {
                    ShowMessage(error);
                }
            }
        }
    }
}
