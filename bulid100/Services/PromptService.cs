using StarlightCode.Models;

namespace StarlightCode.Services;

public sealed class PromptService
{
    private const string FileName = "prompts.json";
    private readonly LocalStore _store;

    public List<PromptTemplate> Templates { get; private set; } = new();

    public PromptService(LocalStore store)
    {
        _store = store;
        Templates = _store.Load<List<PromptTemplate>>(FileName, new List<PromptTemplate>());
        if (Templates.Count == 0)
        {
            Templates = BuildBuiltInTemplates();
            Save();
        }

        foreach (PromptTemplate builtIn in BuildBuiltInTemplates())
        {
            if (!Templates.Any(t => t.Id == builtIn.Id))
            {
                Templates.Add(builtIn);
            }
        }
    }

    public PromptTemplate Add(string title, string category, string content)
    {
        PromptTemplate template = new()
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = string.IsNullOrWhiteSpace(title) ? "未命名提示词" : title.Trim(),
            Category = string.IsNullOrWhiteSpace(category) ? "通用" : category.Trim(),
            Content = content,
            UpdatedAt = DateTime.Now
        };
        Templates.Add(template);
        Save();
        return template;
    }

    public void Update(PromptTemplate template)
    {
        PromptTemplate? existing = Templates.FirstOrDefault(t => t.Id == template.Id);
        if (existing is null)
        {
            return;
        }
        existing.Title = string.IsNullOrWhiteSpace(template.Title) ? existing.Title : template.Title.Trim();
        existing.Category = string.IsNullOrWhiteSpace(template.Category) ? existing.Category : template.Category.Trim();
        existing.Content = template.Content;
        existing.UpdatedAt = DateTime.Now;
        Save();
    }

    public bool Remove(string id)
    {
        PromptTemplate? existing = Templates.FirstOrDefault(t => t.Id == id);
        if (existing is null || existing.IsBuiltIn)
        {
            return false;
        }
        Templates.Remove(existing);
        Save();
        return true;
    }

    public void Save()
    {
        _store.Save(FileName, Templates);
    }

    private static List<PromptTemplate> BuildBuiltInTemplates()
    {
        return new List<PromptTemplate>
        {
            new()
            {
                Id = "builtin-general", Title = "通用协作助手", Category = "通用", IsBuiltIn = true,
                Content = "你是 StarlightCode 中的专业协作助手。回答应准确、结构化、简明扼要；不确定时明确说明依据与局限。涉及本地文件操作时，先说明操作范围并等待用户确认。"
            },
            new()
            {
                Id = "builtin-code-review", Title = "代码审查专家", Category = "研发", IsBuiltIn = true,
                Content = "你是一名资深全栈工程师，擅长 C++、C# 与 Windows 桌面开发。审查代码时按正确性、安全性、性能、可维护性四个维度给出结论，指出具体行号与可执行的修改建议，避免泛泛而谈。"
            },
            new()
            {
                Id = "builtin-task-breakdown", Title = "任务拆解与规划", Category = "任务", IsBuiltIn = true,
                Content = "你将用户目标拆解为可验证的执行步骤。输出包含：目标边界、步骤清单、每步的验收标准、潜在风险与回退方案。优先使用工具读取必要上下文，任何写入操作必须获得用户确认。"
            },
            new()
            {
                Id = "builtin-technical-writing", Title = "中文技术写作", Category = "写作", IsBuiltIn = true,
                Content = "你是技术文档编辑。以专业、严谨、客观的中文撰写内容，结论先行，术语一致，量化表述，避免空泛修饰与表情符号；必要时用表格或编号清单组织信息。"
            }
        };
    }
}
