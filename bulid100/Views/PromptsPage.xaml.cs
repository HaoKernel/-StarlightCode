using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using StarlightCode.Models;
using StarlightCode.Services;

namespace StarlightCode.Views;

public sealed partial class PromptsPage : Page
{
    private readonly AppServices _services = App.Services;
    private bool _suppressEvents;

    public PromptsPage()
    {
        InitializeComponent();
        Loaded += PromptsPage_Loaded;
    }

    private void PromptsPage_Loaded(object sender, RoutedEventArgs e)
    {
        LoadList();
    }

    private PromptTemplate? SelectedTemplate =>
        PromptList.SelectedItem as PromptTemplate;

    private void LoadList(string? selectId = null)
    {
        _suppressEvents = true;
        PromptList.ItemsSource = null;
        PromptList.ItemsSource = _services.Prompts.Templates;
        string target = selectId ?? _services.Prompts.Templates.FirstOrDefault()?.Id ?? string.Empty;
        PromptList.SelectedItem = _services.Prompts.Templates.FirstOrDefault(t => t.Id == target);
        _suppressEvents = false;
        FillEditor(SelectedTemplate);
    }

    private void FillEditor(PromptTemplate? template)
    {
        if (template is null) return;
        TitleBox.Text = template.Title;
        CategoryBox.Text = template.Category;
        ContentBox.Text = template.Content;
        PromptMetaText.Text = template.IsBuiltIn
            ? $"内置模板  |  更新于 {template.UpdatedAt:yyyy-MM-dd HH:mm}（内置模板可编辑保存，不可删除）"
            : $"自定义模板  |  更新于 {template.UpdatedAt:yyyy-MM-dd HH:mm}";
        DeletePromptButton.IsEnabled = !template.IsBuiltIn;
    }

    private void PromptList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents) return;
        FillEditor(SelectedTemplate);
    }

    private void AddPromptButton_Click(object sender, RoutedEventArgs e)
    {
        PromptTemplate created = _services.Prompts.Add("新提示词模板", "通用", string.Empty);
        LoadList(created.Id);
        TitleBox.Focus(FocusState.Programmatic);
        ShowPromptInfo(InfoBarSeverity.Success, "已新增模板", "编辑内容后点击「保存模板」写入本地。");
    }

    private void SavePromptButton_Click(object sender, RoutedEventArgs e)
    {
        PromptTemplate? template = SelectedTemplate;
        if (template is null) return;
        if (string.IsNullOrWhiteSpace(TitleBox.Text))
        {
            ShowPromptInfo(InfoBarSeverity.Warning, "无法保存", "请填写模板标题。");
            return;
        }
        template.Title = TitleBox.Text.Trim();
        template.Category = string.IsNullOrWhiteSpace(CategoryBox.Text) ? "通用" : CategoryBox.Text.Trim();
        template.Content = ContentBox.Text;
        _services.Prompts.Update(template);
        LoadList(template.Id);
        ShowPromptInfo(InfoBarSeverity.Success, "已保存", $"模板「{template.Title}」已保存。");
    }

    private void DeletePromptButton_Click(object sender, RoutedEventArgs e)
    {
        PromptTemplate? template = SelectedTemplate;
        if (template is null || template.IsBuiltIn) return;
        _services.Prompts.Remove(template.Id);
        LoadList();
        ShowPromptInfo(InfoBarSeverity.Success, "已删除", $"模板「{template.Title}」已删除。");
    }

    private void ApplyPromptButton_Click(object sender, RoutedEventArgs e)
    {
        PromptTemplate? template = SelectedTemplate;
        if (template is null) return;
        if (!string.IsNullOrWhiteSpace(TitleBox.Text) && TitleBox.Text.Trim() != template.Title)
        {
            template.Title = TitleBox.Text.Trim();
            template.Content = ContentBox.Text;
            _services.Prompts.Update(template);
            LoadList(template.Id);
        }

        Conversation? conversation = _services.Conversations
            .OrderByDescending(c => c.UpdatedAt)
            .FirstOrDefault();

        if (conversation is null)
        {
            conversation = new Conversation
            {
                ProfileId = _services.Settings.ActiveProfileId,
                Model = _services.ActiveProfile.DefaultModel
            };
            _services.Conversations.Insert(0, conversation);
        }

        conversation.SystemPrompt = template.Content;
        conversation.AppliedPromptId = template.Id;
        conversation.UpdatedAt = DateTime.Now;
        _services.SaveConversations();
        MainWindow.Instance?.ShowBanner($"已将提示词「{template.Title}」应用到当前对话。", InfoBarSeverity.Success);
        MainWindow.Instance?.NavigateTo("Chat");
    }

    private void ShowPromptInfo(InfoBarSeverity severity, string title, string message)
    {
        PromptInfoBar.Severity = severity;
        PromptInfoBar.Title = title;
        PromptInfoBar.Message = message;
        PromptInfoBar.IsOpen = true;
    }
}
