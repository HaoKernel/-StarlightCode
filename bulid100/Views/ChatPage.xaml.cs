using System.Collections.ObjectModel;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI.Core;
using StarlightCode.Models;
using StarlightCode.Services;
using StarlightCode.Services.Tools;

namespace StarlightCode.Views;

public sealed partial class ChatPage : Page
{
    private readonly AppServices _services = App.Services;
    private readonly ObservableCollection<ConversationListItem> _conversationItems = new();
    private CancellationTokenSource? _sendCts;
    private bool _sending;
    private TextBlock? _streamingTextBlock;
    private ChatMessage? _streamingMessage;
    private bool _suppressEvents;

    public ChatPage()
    {
        InitializeComponent();
        Loaded += ChatPage_Loaded;
        _services.Orchestrator.ConfirmToolAsync = ConfirmToolAsync;
        _services.Orchestrator.OnStatus = status => MainWindow.Instance?.SetStatus(status);
        _services.Orchestrator.OnToolAudit = entry =>
        {
            _services.ToolAudits.Insert(0, entry);
            if (_services.ToolAudits.Count > 200) _services.ToolAudits.RemoveAt(200);
            _services.SaveToolAudits();
        };
    }

    private void ChatPage_Loaded(object sender, RoutedEventArgs e)
    {
        LoadPrompts();
        LoadConversations();
        _ = LoadModelsAsync(false);
    }

    private void LoadPrompts()
    {
        _suppressEvents = true;
        PromptCombo.ItemsSource = _services.Prompts.Templates;
        string? appliedId = CurrentConversation?.AppliedPromptId;
        PromptCombo.SelectedItem = _services.Prompts.Templates.FirstOrDefault(t => t.Id == appliedId)
            ?? _services.Prompts.Templates.FirstOrDefault();
        _suppressEvents = false;
        ApplySelectedPrompt();
    }

    private void LoadConversations(string? selectId = null)
    {
        _suppressEvents = true;
        _conversationItems.Clear();
        foreach (Conversation conv in _services.Conversations.OrderByDescending(c => c.UpdatedAt))
        {
            _conversationItems.Add(new ConversationListItem
            {
                ConversationId = conv.Id,
                Title = conv.Title,
                Subtitle = $"{conv.Model}  |  {conv.UpdatedAt:MM-dd HH:mm}"
            });
        }
        ConversationList.ItemsSource = _conversationItems;

        if (_conversationItems.Count == 0)
        {
            _suppressEvents = false;
            CreateNewConversation(true);
            return;
        }

        int index = string.IsNullOrEmpty(selectId) ? 0 : _conversationItems.ToList().FindIndex(i => i.ConversationId == selectId);
        ConversationList.SelectedIndex = index < 0 ? 0 : index;
        _suppressEvents = false;
        if (ConversationList.SelectedItem is ConversationListItem selected)
        {
            RenderConversation(_services.Conversations.First(c => c.Id == selected.ConversationId));
        }
    }

    private Conversation? CurrentConversation =>
        ConversationList.SelectedItem is ConversationListItem item
            ? _services.Conversations.FirstOrDefault(c => c.Id == item.ConversationId)
            : null;

    private void CreateNewConversation(bool select)
    {
        ApiProfile profile = _services.ActiveProfile;
        Conversation conv = new()
        {
            ProfileId = profile.Id,
            Model = profile.DefaultModel,
            SystemPrompt = _services.Prompts.Templates.FirstOrDefault()?.Content ?? string.Empty,
            AppliedPromptId = _services.Prompts.Templates.FirstOrDefault()?.Id ?? string.Empty
        };
        _services.Conversations.Insert(0, conv);
        _services.SaveConversations();
        _conversationItems.Insert(0, new ConversationListItem
        {
            ConversationId = conv.Id,
            Title = conv.Title,
            Subtitle = $"{conv.Model}  |  {conv.UpdatedAt:MM-dd HH:mm}"
        });
        if (select)
        {
            _suppressEvents = true;
            ConversationList.SelectedIndex = 0;
            _suppressEvents = false;
            RenderConversation(conv);
        }
    }

    private void RenderConversation(Conversation conversation)
    {
        MessagePanel.Children.Clear();
        _streamingTextBlock = null;
        _streamingMessage = null;

        if (conversation.Messages.Count == 0)
        {
            TextBlock empty = new()
            {
                Text = "开始一次对话或输入任务描述。配置 API 后模型列表将自动加载；提示词可一键应用。",
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                Foreground = _services.Palette.TextSecondaryBrush,
                MaxWidth = 640
            };
            MessagePanel.Children.Add(empty);
        }

        foreach (ChatMessage message in conversation.Messages)
        {
            AppendMessageBubble(message);
        }

        UpdateSystemPromptSummary(conversation);
        UpdateModelSelection(conversation);
        ScrollToBottom();
    }

    private TextBlock AppendMessageBubble(ChatMessage message)
    {
        bool isUser = message.Role == MessageRole.User;
        bool isTool = message.Role == MessageRole.Tool;
        Border bubble = new()
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 10, 14, 10),
            MaxWidth = 760,
            HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Background = isUser
                ? _services.Palette.UserBubbleBrush
                : isTool
                    ? _services.Palette.SurfaceAltBrush
                    : _services.Palette.AssistantBubbleBrush,
            BorderBrush = _services.Palette.BorderBrush,
            BorderThickness = isTool ? new Thickness(1) : new Thickness(0)
        };

        StackPanel content = new() { Spacing = 5 };
        string roleLabel = isUser ? "你" : isTool ? $"工具 · {message.ToolName}" : "StarlightCode";
        content.Children.Add(new TextBlock
        {
            Text = $"{roleLabel}   {message.Timestamp:HH:mm}",
            FontSize = 11,
            Foreground = _services.Palette.TextSecondaryBrush
        });

        TextBlock body = new()
        {
            Text = message.Content,
            FontSize = 13.5,
            LineHeight = 21,
            TextWrapping = TextWrapping.Wrap,
            Foreground = isTool ? _services.Palette.TextSecondaryBrush : _services.Palette.TextPrimaryBrush
        };
        content.Children.Add(body);
        bubble.Child = content;
        MessagePanel.Children.Add(bubble);
        ScrollToBottom();
        return body;
    }

    private void UpdateSystemPromptSummary(Conversation? conversation)
    {
        string prompt = conversation?.SystemPrompt ?? string.Empty;
        SystemPromptSummary.Text = string.IsNullOrWhiteSpace(prompt)
            ? "系统提示词：未应用"
            : "系统提示词：" + prompt.Replace("\r", " ").Replace("\n", " ")[..Math.Min(96, prompt.Length)];
    }

    private void UpdateModelSelection(Conversation? conversation)
    {
        _suppressEvents = true;
        if (conversation is not null && !string.IsNullOrEmpty(conversation.Model))
        {
            ModelCombo.SelectedValue = conversation.Model;
        }
        else
        {
            ModelCombo.SelectedValue = _services.ActiveProfile.DefaultModel;
        }
        _suppressEvents = false;
    }

    private async Task LoadModelsAsync(bool forceRefresh)
    {
        ApiProfile profile = _services.ActiveProfile;
        ChatStatusText.Text = "正在获取模型列表...";
        try
        {
            IReadOnlyList<ModelInfo> models = await _services.Models.FetchModelsAsync(profile, forceRefresh);
            _suppressEvents = true;
            ModelCombo.ItemsSource = models;
            string preferred = CurrentConversation?.Model ?? profile.DefaultModel;
            string selected = ModelCatalogService.ResolveDefaultModel(models, preferred);
            ModelCombo.SelectedValue = selected;
            _suppressEvents = false;

            if (profile.DefaultModel != selected)
            {
                profile.DefaultModel = selected;
                _services.SaveProfiles();
            }
            Conversation? conv = CurrentConversation;
            if (conv is not null && conv.Model != selected)
            {
                conv.Model = selected;
                _services.SaveConversations();
            }

            ChatInfoBar.IsOpen = false;
            ChatStatusText.Text = $"已加载 {models.Count} 个模型，默认选中：{selected}";
            MainWindow.Instance?.UpdateHeader();
        }
        catch (OperationCanceledException)
        {
            ChatStatusText.Text = "获取模型已取消";
        }
        catch (Exception ex)
        {
            string message = ConnectionException.Describe(ex, profile.ApiKey);
            ChatStatusText.Text = "模型列表获取失败";
            ChatInfoBar.Severity = InfoBarSeverity.Error;
            ChatInfoBar.Title = "连接失败，未能获取模型列表";
            ChatInfoBar.Message = message + " 请检查 API 地址、密钥与协议设置。";
            ChatInfoBar.IsOpen = true;
        }
    }

    private void ApplySelectedPrompt()
    {
        Conversation? conv = CurrentConversation;
        if (conv is null || _suppressEvents)
        {
            return;
        }
        if (PromptCombo.SelectedItem is PromptTemplate template)
        {
            conv.SystemPrompt = template.Content;
            conv.AppliedPromptId = template.Id;
            UpdateSystemPromptSummary(conv);
            _services.SaveConversations();
            ChatStatusText.Text = $"已应用提示词：{template.Title}";
        }
    }

    private async Task<bool> ConfirmToolAsync(ToolCallRequest call, ITool tool)
    {
        TaskCompletionSource<bool> completion = new();
        DispatcherQueue.TryEnqueue(async () =>
        {
            StackPanel panel = new() { Spacing = 8 };
            panel.Children.Add(new TextBlock
            {
                Text = $"工具名称：{tool.Definition.Name}",
                FontSize = 14,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = _services.Palette.TextPrimaryBrush
            });
            panel.Children.Add(new TextBlock
            {
                Text = tool.Definition.Description,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Foreground = _services.Palette.TextSecondaryBrush
            });
            string args = call.ArgumentsJson.Length > 600 ? call.ArgumentsJson[..600] + "..." : call.ArgumentsJson;
            panel.Children.Add(new TextBlock
            {
                Text = "调用参数：",
                FontSize = 12,
                Foreground = _services.Palette.TextSecondaryBrush
            });
            panel.Children.Add(new TextBox
            {
                Text = args,
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                AcceptsReturn = true,
                MaxHeight = 180,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                Background = _services.Palette.SurfaceAltBrush,
                Foreground = _services.Palette.TextPrimaryBrush
            });
            panel.Children.Add(new TextBlock
            {
                Text = tool.Definition.AlwaysConfirm
                    ? "该工具会修改本地文件，仅在工作目录内生效，请确认参数后执行。"
                    : "仅允许访问已配置的工作目录，禁止读取凭据与密钥文件。",
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Foreground = tool.Definition.AlwaysConfirm ? _services.Palette.DangerBrush : _services.Palette.TextSecondaryBrush
            });

            ContentDialog dialog = new()
            {
                Title = "本地工具执行确认",
                Content = panel,
                PrimaryButtonText = "允许执行",
                SecondaryButtonText = "拒绝",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = Content.XamlRoot
            };
            ContentDialogResult result = await dialog.ShowAsync();
            completion.TrySetResult(result == ContentDialogResult.Primary);
        });
        return await completion.Task;
    }

    private void ScrollToBottom()
    {
        DispatcherQueue.TryEnqueue(() => MessageScroll.ChangeView(null, MessageScroll.ScrollableHeight, null));
    }

    private async void SendButton_Click(object sender, RoutedEventArgs e)
    {
        await SendAsync();
    }

    private void InputBox_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter &&
            InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift) != CoreVirtualKeyStates.Down)
        {
            e.Handled = true;
            _ = SendAsync();
        }
    }

    private async Task SendAsync()
    {
        if (_sending)
        {
            return;
        }

        string input = InputBox.Text.Trim();
        if (string.IsNullOrEmpty(input))
        {
            ChatStatusText.Text = "请输入内容后再发送";
            return;
        }

        Conversation? conv = CurrentConversation;
        if (conv is null)
        {
            CreateNewConversation(true);
            conv = CurrentConversation;
        }
        if (conv is null)
        {
            return;
        }

        ApiProfile profile = _services.ActiveProfile;
        if (string.IsNullOrWhiteSpace(profile.ApiKey))
        {
            ShowChatError("尚未填写 API KEY，请前往「服务配置」保存密钥后再发起对话。");
            return;
        }
        if (ModelCombo.SelectedValue is not string model || string.IsNullOrWhiteSpace(model))
        {
            await LoadModelsAsync(false);
            if (ModelCombo.SelectedValue is not string refreshed || string.IsNullOrWhiteSpace(refreshed))
            {
                ShowChatError("当前没有可用模型，请先刷新模型列表或检查服务配置。");
                return;
            }
            model = refreshed;
        }

        conv.Model = model;
        _sending = true;
        _sendCts = new CancellationTokenSource();
        SendButton.IsEnabled = false;
        StopButton.IsEnabled = true;
        InputBox.Text = string.Empty;
        ChatInfoBar.IsOpen = false;
        ChatStatusText.Text = "正在请求模型...";

        AppendMessageBubble(new ChatMessage { Role = MessageRole.User, Content = input });
        _streamingMessage = new ChatMessage { Role = MessageRole.Assistant, Content = string.Empty, IsStreaming = true };
        _streamingTextBlock = AppendMessageBubble(_streamingMessage);

        try
        {
            await _services.Orchestrator.RunAsync(conv, profile, input, chunk =>
            {
                if (string.IsNullOrEmpty(chunk.TextDelta)) return;
                string delta = chunk.TextDelta;
                DispatcherQueue.TryEnqueue(() =>
                {
                    _streamingMessage!.Content += delta;
                    if (_streamingTextBlock is not null)
                    {
                        _streamingTextBlock.Text = _streamingMessage.Content;
                    }
                    ScrollToBottom();
                });
            }, _sendCts.Token);

            if (_streamingMessage.Content.Length == 0)
            {
                _streamingMessage.Content = "模型未返回文本内容（可能发起了工具调用，请查看工具执行记录）。";
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (_streamingTextBlock is not null) _streamingTextBlock.Text = _streamingMessage.Content;
                });
            }
            ChatStatusText.Text = "回复完成";
        }
        catch (OperationCanceledException)
        {
            ChatStatusText.Text = "已取消本次请求";
            if (_streamingMessage.Content.Length == 0)
            {
                _streamingMessage.Content = "[已取消]";
                if (_streamingTextBlock is not null) _streamingTextBlock.Text = "[已取消]";
            }
        }
        catch (Exception ex)
        {
            string message = ConnectionException.Describe(ex, profile.ApiKey);
            if (_streamingMessage.Content.Length == 0)
            {
                conv.Messages.Remove(_streamingMessage);
                MessagePanel.Children.RemoveAt(MessagePanel.Children.Count - 1);
            }
            ShowChatError(message);
        }
        finally
        {
            if (_streamingMessage is not null) _streamingMessage.IsStreaming = false;
            _streamingMessage = null;
            _streamingTextBlock = null;
            _sending = false;
            SendButton.IsEnabled = true;
            StopButton.IsEnabled = false;
            _sendCts?.Dispose();
            _sendCts = null;
            _services.SaveConversations();
            LoadConversations(conv.Id);
            MainWindow.Instance?.SetStatus("就绪");
        }
    }

    private void ShowChatError(string message)
    {
        ChatInfoBar.Severity = InfoBarSeverity.Error;
        ChatInfoBar.Title = "请求失败";
        ChatInfoBar.Message = message;
        ChatInfoBar.IsOpen = true;
        ChatStatusText.Text = "请求失败";
        MainWindow.Instance?.ShowBanner(message);
    }

    private void NewConversationButton_Click(object sender, RoutedEventArgs e)
    {
        CreateNewConversation(true);
        InputBox.Focus(FocusState.Programmatic);
    }

    private void DeleteConversationButton_Click(object sender, RoutedEventArgs e)
    {
        Conversation? conv = CurrentConversation;
        if (conv is null) return;
        _services.Conversations.Remove(conv);
        _services.SaveConversations();
        LoadConversations();
    }

    private void ConversationList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || _sending) return;
        Conversation? conv = CurrentConversation;
        if (conv is not null)
        {
            RenderConversation(conv);
            _suppressEvents = true;
            PromptCombo.SelectedItem = _services.Prompts.Templates.FirstOrDefault(t => t.Id == conv.AppliedPromptId)
                ?? _services.Prompts.Templates.FirstOrDefault();
            _suppressEvents = false;
        }
    }

    private void PromptCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents) return;
        ApplySelectedPrompt();
    }

    private void ModelCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || ModelCombo.SelectedValue is not string model) return;
        Conversation? conv = CurrentConversation;
        if (conv is not null)
        {
            conv.Model = model;
            _services.SaveConversations();
        }
        ApiProfile profile = _services.ActiveProfile;
        profile.DefaultModel = model;
        _services.SaveProfiles();
        MainWindow.Instance?.UpdateHeader();
    }

    private async void RefreshModelsButton_Click(object sender, RoutedEventArgs e)
    {
        await LoadModelsAsync(true);
    }

    private void ClearInputButton_Click(object sender, RoutedEventArgs e)
    {
        InputBox.Text = string.Empty;
        InputBox.Focus(FocusState.Programmatic);
    }

    private void StopButton_Click(object sender, RoutedEventArgs e)
    {
        _sendCts?.Cancel();
    }

    private void InfoBarActionButton_Click(object sender, RoutedEventArgs e)
    {
        MainWindow.Instance?.NavigateTo("Settings");
    }

    private sealed class ConversationListItem
    {
        public string ConversationId { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Subtitle { get; set; } = string.Empty;
    }
}
