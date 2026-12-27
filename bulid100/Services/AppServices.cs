using StarlightCode.Models;
using StarlightCode.Services.Tools;

namespace StarlightCode.Services;

public sealed class AppServices
{
    public LocalStore Store { get; }
    public ThemePalette Palette { get; }
    public ProtocolRegistry Protocols { get; }
    public ModelCatalogService Models { get; }
    public ToolRegistry Tools { get; }
    public PromptService Prompts { get; }
    public ThemeService Themes { get; }
    public ChatOrchestrator Orchestrator { get; }
    public AppSettings Settings { get; }
    public List<ApiProfile> Profiles { get; private set; }
    public List<Conversation> Conversations { get; private set; }
    public List<ToolAuditEntry> ToolAudits { get; private set; }

    public AppServices(ThemePalette? palette = null)
    {
        Store = new LocalStore();
        Palette = palette ?? new ThemePalette();
        Protocols = new ProtocolRegistry();
        Models = new ModelCatalogService(Store, Protocols);
        Tools = new ToolRegistry();
        Settings = Store.Load<AppSettings>("settings.json", new AppSettings());
        Prompts = new PromptService(Store);
        Themes = new ThemeService(Store, Palette, Settings);
        Orchestrator = new ChatOrchestrator(Protocols, Tools, Store, Settings);

        Profiles = Store.Load<List<ApiProfile>>("profiles.json", new List<ApiProfile>());
        if (Profiles.Count == 0)
        {
            Profiles.Add(new ApiProfile
            {
                Name = "OpenAI 兼容服务",
                BaseUrl = "https://api.openai.com/v1",
                Protocol = ApiProtocol.OpenAICompatible
            });
        }
        foreach (ApiProfile profile in Profiles)
        {
            profile.ApiKey = SecretProtector.Unprotect(profile.EncryptedApiKey);
        }

        Conversations = Store.Load<List<Conversation>>("conversations.json", new List<Conversation>());
        ToolAudits = Store.Load<List<ToolAuditEntry>>("tool-audit.json", new List<ToolAuditEntry>());

        if (string.IsNullOrWhiteSpace(Settings.ActiveProfileId))
        {
            Settings.ActiveProfileId = Profiles[0].Id;
        }
        if (string.IsNullOrWhiteSpace(Settings.ActiveThemeId))
        {
            Settings.ActiveThemeId = Themes.Themes[0].Id;
        }
        if (Settings.AllowedToolNames.Count == 0)
        {
            Settings.AllowedToolNames = Tools.AllTools.Select(t => t.Definition.Name).ToList();
        }
        if (string.IsNullOrWhiteSpace(Settings.WorkingDirectory))
        {
            Settings.WorkingDirectory = Store.ResolveWorkingDirectory();
        }

        Themes.ApplyCurrent();
        SaveSettings();
        SaveProfiles();
    }

    public ApiProfile ActiveProfile =>
        Profiles.FirstOrDefault(p => p.Id == Settings.ActiveProfileId) ?? Profiles[0];

    public void SaveProfiles()
    {
        foreach (ApiProfile profile in Profiles)
        {
            profile.EncryptedApiKey = SecretProtector.Protect(profile.ApiKey);
            profile.UpdatedAt = DateTime.Now;
        }
        Store.Save("profiles.json", Profiles);
    }

    public void SaveConversations()
    {
        Store.Save("conversations.json", Conversations);
    }

    public void SaveSettings()
    {
        Store.Save("settings.json", Settings);
    }

    public void SaveToolAudits()
    {
        Store.Save("tool-audit.json", ToolAudits);
    }
}
