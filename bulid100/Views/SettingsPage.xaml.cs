using System.Collections.ObjectModel;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using StarlightCode.Models;
using StarlightCode.Services;

namespace StarlightCode.Views;

public sealed partial class SettingsPage : Page
{
    private readonly AppServices _services = App.Services;
    private readonly ObservableCollection<ProfileListItem> _profileItems = new();
    private bool _showKey;
    private bool _suppressEvents;

    public SettingsPage()
    {
        InitializeComponent();
        Loaded += SettingsPage_Loaded;
        ProtocolCombo.ItemsSource = new List<ProtocolOption>
        {
            new() { Title = "OpenAI 兼容（OpenAI / DeepSeek / Qwen / Ollama 等）", Value = ApiProtocol.OpenAICompatible },
            new() { Title = "Anthropic Messages API", Value = ApiProtocol.Anthropic }
        };
        ProtocolCombo.DisplayMemberPath = "Title";
    }

    private void SettingsPage_Loaded(object sender, RoutedEventArgs e)
    {
        LoadProfiles();
        LoadSelectedProfileModels(false);
    }

    private ApiProfile? SelectedProfile =>
        ProfileList.SelectedItem is ProfileListItem item
            ? _services.Profiles.FirstOrDefault(p => p.Id == item.ProfileId)
            : null;

    private void LoadProfiles(string? selectId = null)
    {
        _suppressEvents = true;
        _profileItems.Clear();
        foreach (ApiProfile profile in _services.Profiles)
        {
            _profileItems.Add(ToItem(profile));
        }
        ProfileList.ItemsSource = _profileItems;

        string targetId = selectId ?? _services.Settings.ActiveProfileId;
        int index = _profileItems.ToList().FindIndex(i => i.ProfileId == targetId);
        ProfileList.SelectedIndex = index < 0 ? 0 : index;
        _suppressEvents = false;

        FillForm(SelectedProfile);
    }

    private static ProfileListItem ToItem(ApiProfile profile)
    {
        string protocol = profile.Protocol == ApiProtocol.Anthropic ? "Anthropic" : "OpenAI 兼容";
        return new ProfileListItem
        {
            ProfileId = profile.Id,
            Name = profile.Name,
            Summary = $"{protocol}  |  {(string.IsNullOrEmpty(profile.DefaultModel) ? "未选模型" : profile.DefaultModel)}"
        };
    }

    private void FillForm(ApiProfile? profile)
    {
        if (profile is null) return;
        _suppressEvents = true;
        NameBox.Text = profile.Name;
        BaseUrlBox.Text = profile.BaseUrl;
        ProtocolCombo.SelectedItem = ((List<ProtocolOption>)ProtocolCombo.ItemsSource)
            .First(o => o.Value == profile.Protocol);
        KeyPasswordBox.Password = profile.ApiKey;
        KeyTextBox.Text = profile.ApiKey;
        TemperatureBox.Text = profile.Temperature.ToString(System.Globalization.CultureInfo.InvariantCulture);
        MaxTokensBox.Text = profile.MaxTokens.ToString();
        TimeoutBox.Text = profile.TimeoutSeconds.ToString();
        ChatPathBox.Text = profile.ChatPath;
        ModelsPathBox.Text = profile.ModelsPath;
        HeadersBox.Text = profile.ExtraHeaders.Count == 0
            ? string.Empty
            : JsonSerializer.Serialize(profile.ExtraHeaders);
        EnableToolsSwitch.IsOn = profile.EnableTools;
        _suppressEvents = false;
        RefreshProfileItemSummary(profile);
    }

    private bool ReadForm(ApiProfile target, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(NameBox.Text))
        {
            error = "请填写配置名称。";
            return false;
        }
        if (string.IsNullOrWhiteSpace(BaseUrlBox.Text))
        {
            error = "请填写 API 地址。";
            return false;
        }
        if (!double.TryParse(TemperatureBox.Text, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double temperature))
        {
            error = "Temperature 需为数字。";
            return false;
        }
        if (!int.TryParse(MaxTokensBox.Text, out int maxTokens))
        {
            error = "Max Tokens 需为整数。";
            return false;
        }
        if (!int.TryParse(TimeoutBox.Text, out int timeout))
        {
            error = "超时需为整数秒。";
            return false;
        }

        Dictionary<string, string> headers = new();
        string headersText = HeadersBox.Text.Trim();
        if (!string.IsNullOrEmpty(headersText))
        {
            try
            {
                using JsonDocument doc = JsonDocument.Parse(headersText);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    error = "自定义请求头需为 JSON 对象。";
                    return false;
                }
                foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
                {
                    headers[prop.Name] = prop.Value.ValueKind == JsonValueKind.String
                        ? prop.Value.GetString() ?? string.Empty
                        : prop.Value.GetRawText();
                }
            }
            catch (JsonException)
            {
                error = "自定义请求头不是合法 JSON。";
                return false;
            }
        }

        target.Name = NameBox.Text.Trim();
        target.BaseUrl = BaseUrlBox.Text.Trim();
        target.ApiKey = (_showKey ? KeyTextBox.Text : KeyPasswordBox.Password).Trim();
        if (ProtocolCombo.SelectedItem is ProtocolOption option)
        {
            target.Protocol = option.Value;
        }
        target.Temperature = Math.Clamp(temperature, 0, 2);
        target.MaxTokens = Math.Max(0, maxTokens);
        target.TimeoutSeconds = Math.Clamp(timeout, 10, 600);
        target.ChatPath = ChatPathBox.Text.Trim();
        target.ModelsPath = ModelsPathBox.Text.Trim();
        target.ExtraHeaders = headers;
        target.EnableTools = EnableToolsSwitch.IsOn;
        return true;
    }

    private async Task FetchModelsForAsync(ApiProfile profile, bool forceRefresh)
    {
        ModelInfoBar.IsOpen = false;
        ModelHintText.Text = "正在获取可用模型...";
        try
        {
            IReadOnlyList<ModelInfo> models = await _services.Models.FetchModelsAsync(profile, forceRefresh);
            _suppressEvents = true;
            ModelsCombo.ItemsSource = models;
            string selected = ModelCatalogService.ResolveDefaultModel(models, profile.DefaultModel);
            ModelsCombo.SelectedValue = selected;
            _suppressEvents = false;

            if (profile.DefaultModel != selected)
            {
                profile.DefaultModel = selected;
                int idx = _profileItems.ToList().FindIndex(i => i.ProfileId == profile.Id);
                if (idx >= 0) _profileItems[idx] = ToItem(profile);
                _services.SaveProfiles();
            }
            ModelHintText.Text = $"已获取 {models.Count} 个模型，默认选中：{selected}";
            ModelInfoBar.Severity = InfoBarSeverity.Success;
            ModelInfoBar.Title = "连接成功";
            ModelInfoBar.Message = $"已自动加载 {models.Count} 个可用模型。";
            ModelInfoBar.IsOpen = true;
            MainWindow.Instance?.UpdateHeader();
        }
        catch (Exception ex)
        {
            string message = ConnectionException.Describe(ex, profile.ApiKey);
            ModelHintText.Text = "未能获取模型列表";
            ModelInfoBar.Severity = InfoBarSeverity.Error;
            ModelInfoBar.Title = "连接失败";
            ModelInfoBar.Message = message + " 请核对 API 地址、密钥、协议与自定义路径，然后点击「刷新模型」重试。";
            ModelInfoBar.IsOpen = true;
            MainWindow.Instance?.ShowBanner(ModelInfoBar.Message);
        }
    }

    private void LoadSelectedProfileModels(bool forceRefresh)
    {
        ApiProfile? profile = SelectedProfile;
        if (profile is null) return;
        ModelsCombo.ItemsSource = Array.Empty<ModelInfo>();
        ModelsCombo.SelectedValue = profile.DefaultModel;
        _ = FetchModelsForAsync(profile, forceRefresh);
    }

    private void RefreshProfileItemSummary(ApiProfile profile)
    {
        int idx = _profileItems.ToList().FindIndex(i => i.ProfileId == profile.Id);
        if (idx >= 0) _profileItems[idx] = ToItem(profile);
    }

    private async void SaveAndFetchButton_Click(object sender, RoutedEventArgs e)
    {
        ApiProfile? target = SelectedProfile;
        if (target is null) return;
        if (!ReadForm(target, out string error))
        {
            ShowSettingsError(error);
            return;
        }

        _services.Settings.ActiveProfileId = target.Id;
        _services.SaveProfiles();
        _services.SaveSettings();
        RefreshProfileItemSummary(target);
        MainWindow.Instance?.UpdateHeader();
        _services.Models.Invalidate(target);
        await FetchModelsForAsync(target, true);
    }

    private void SaveOnlyButton_Click(object sender, RoutedEventArgs e)
    {
        ApiProfile? target = SelectedProfile;
        if (target is null) return;
        if (!ReadForm(target, out string error))
        {
            ShowSettingsError(error);
            return;
        }

        _services.Settings.ActiveProfileId = target.Id;
        _services.SaveProfiles();
        _services.SaveSettings();
        _services.Models.Invalidate(target);
        RefreshProfileItemSummary(target);
        MainWindow.Instance?.UpdateHeader();
        SettingsInfoBar.Severity = InfoBarSeverity.Success;
        SettingsInfoBar.Title = "已保存";
        SettingsInfoBar.Message = "配置已加密保存。点击「保存并自动获取模型」可立即拉取模型列表并默认选中。";
        SettingsInfoBar.IsOpen = true;
    }

    private void ActivateButton_Click(object sender, RoutedEventArgs e)
    {
        ApiProfile? target = SelectedProfile;
        if (target is null) return;
        _services.Settings.ActiveProfileId = target.Id;
        _services.SaveSettings();
        MainWindow.Instance?.UpdateHeader();
        SettingsInfoBar.Severity = InfoBarSeverity.Success;
        SettingsInfoBar.Title = "已切换当前配置";
        SettingsInfoBar.Message = $"当前使用：{target.Name}";
        SettingsInfoBar.IsOpen = true;
    }

    private void NewProfileButton_Click(object sender, RoutedEventArgs e)
    {
        ApiProfile profile = new()
        {
            Name = "新 AI 服务",
            BaseUrl = "https://api.openai.com/v1",
            Protocol = ApiProtocol.OpenAICompatible
        };
        _services.Profiles.Add(profile);
        _services.Settings.ActiveProfileId = profile.Id;
        _services.SaveProfiles();
        _services.SaveSettings();
        LoadProfiles(profile.Id);
        LoadSelectedProfileModels(false);
    }

    private void CopyProfileButton_Click(object sender, RoutedEventArgs e)
    {
        ApiProfile? profile = SelectedProfile;
        if (profile is null) return;
        ApiProfile copy = profile.Clone();
        _services.Profiles.Add(copy);
        _services.SaveProfiles();
        LoadProfiles(copy.Id);
    }

    private void DeleteProfileButton_Click(object sender, RoutedEventArgs e)
    {
        ApiProfile? profile = SelectedProfile;
        if (profile is null) return;
        if (_services.Profiles.Count <= 1)
        {
            ShowSettingsError("至少需要保留一条服务配置。");
            return;
        }
        _services.Profiles.Remove(profile);
        if (_services.Settings.ActiveProfileId == profile.Id)
        {
            _services.Settings.ActiveProfileId = _services.Profiles[0].Id;
        }
        _services.SaveProfiles();
        _services.SaveSettings();
        MainWindow.Instance?.UpdateHeader();
        LoadProfiles(_services.Settings.ActiveProfileId);
    }

    private void ToggleKeyButton_Click(object sender, RoutedEventArgs e)
    {
        _showKey = !_showKey;
        if (_showKey)
        {
            KeyTextBox.Text = KeyPasswordBox.Password;
            KeyTextBox.Visibility = Visibility.Visible;
            KeyPasswordBox.Visibility = Visibility.Collapsed;
            ToggleKeyButton.Content = "隐藏";
        }
        else
        {
            KeyPasswordBox.Password = KeyTextBox.Text;
            KeyPasswordBox.Visibility = Visibility.Visible;
            KeyTextBox.Visibility = Visibility.Collapsed;
            ToggleKeyButton.Content = "显示";
        }
    }

    private void ProtocolCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents) return;
        if (ProtocolCombo.SelectedItem is not ProtocolOption option) return;

        string current = BaseUrlBox.Text.Trim().TrimEnd('/');
        bool isDefaultUrl = current == "https://api.openai.com/v1" ||
                            current == "https://api.anthropic.com" ||
                            current == "https://api.anthropic.com/v1" ||
                            string.IsNullOrEmpty(current);

        if (isDefaultUrl)
        {
            BaseUrlBox.Text = option.Value == ApiProtocol.Anthropic
                ? "https://api.anthropic.com"
                : "https://api.openai.com/v1";
        }
        ChatPathBox.Text = string.Empty;
        ModelsPathBox.Text = string.Empty;
        ModelsCombo.ItemsSource = Array.Empty<ModelInfo>();
        ModelInfoBar.IsOpen = false;
        ModelHintText.Text = "协议已切换，请保存并自动获取模型列表。";
    }

    private void ProfileList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents) return;
        FillForm(SelectedProfile);
        LoadSelectedProfileModels(false);
    }

    private async void RefreshModelsButton_Click(object sender, RoutedEventArgs e)
    {
        ApiProfile? profile = SelectedProfile;
        if (profile is null) return;
        if (!ReadForm(profile, out string error))
        {
            ShowSettingsError(error);
            return;
        }
        _services.SaveProfiles();
        _services.Models.Invalidate(profile);
        await FetchModelsForAsync(profile, true);
    }

    private async void TestConnectionButton_Click(object sender, RoutedEventArgs e)
    {
        ApiProfile? profile = SelectedProfile;
        if (profile is null) return;
        if (!ReadForm(profile, out string error))
        {
            ShowSettingsError(error);
            return;
        }
        await FetchModelsForAsync(profile, true);
    }

    private void ShowSettingsError(string message)
    {
        SettingsInfoBar.Severity = InfoBarSeverity.Error;
        SettingsInfoBar.Title = "配置校验失败";
        SettingsInfoBar.Message = message;
        SettingsInfoBar.IsOpen = true;
    }

    private sealed class ProfileListItem
    {
        public string ProfileId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
    }

    private sealed class ProtocolOption
    {
        public string Title { get; set; } = string.Empty;
        public ApiProtocol Value { get; set; }
    }
}
