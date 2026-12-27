namespace StarlightCode.Models;

public sealed class PromptTemplate
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "未命名提示词";
    public string Category { get; set; } = "通用";
    public string Content { get; set; } = string.Empty;
    public bool IsBuiltIn { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}
