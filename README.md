# StarlightCode

基于 WinUI 3 与 Windows App SDK 的 Windows 桌面 AI Agent 工作台。支持多服务配置、API 模型自动发现、流式对话、主题管理、提示词模板管理与受控本地工具执行，面向后续扩展更多 AI 服务与 Agent 能力而设计。

## 核心能力

| 模块 | 说明 |
| --- | --- |
| 服务配置 | 多套配置档案管理，支持 API 地址、API KEY、调用协议、Temperature、Max Tokens、超时、自定义路径与自定义请求头 |
| 模型自动发现 | 保存配置后自动请求模型列表并默认选中；提供刷新、测试连接与结构化失败提示（HTTP 状态、原因、服务端错误信息） |
| 密钥保护 | 使用 Windows DPAPI（当前用户作用域）加密后持久化，界面默认掩码显示并可切换明文，错误提示自动脱敏 |
| 对话与任务 | 多会话管理、流式输出、停止请求、系统提示词一键应用、模型即时切换 |
| 主题管理 | 内置 5 套明暗主题（曜石深空、云岫晨光、极光青蓝、雾蓝浅灰、琥珀暖夜），支持自定义配色新增、编辑、删除与即时切换 |
| 提示词管理 | 内置 4 套模板，支持新增、编辑、保存、删除与一键应用到当前对话 |
| 本地工具 | 白名单机制 + 工作目录隔离 + 执行前确认弹窗 + 调用审计记录；支持读取当前时间、列出目录、读取文本文件、写入文本文件 |

## 协议与典型服务

当前内置两种协议适配器，通过 `IAIProtocolAdapter` 接口可扩展更多协议：

- **OpenAI 兼容**：OpenAI、DeepSeek、通义千问、硅基流动、vLLM、Ollama（`/v1`）等，使用 `Authorization: Bearer` 与 `/models`、`/chat/completions`。
- **Anthropic Messages API**：使用 `x-api-key`、`anthropic-version: 2023-06-01` 与 `/v1/models`、`/v1/messages`。

常见 API 地址示例：

| 服务 | 协议 | API 地址 |
| --- | --- | --- |
| OpenAI | OpenAI 兼容 | `https://api.openai.com/v1` |
| DeepSeek | OpenAI 兼容 | `https://api.deepseek.com/v1` |
| 通义千问 | OpenAI 兼容 | `https://dashscope.aliyuncs.com/compatible-mode/v1` |
| 硅基流动 | OpenAI 兼容 | `https://api.siliconflow.cn/v1` |
| Ollama 本地 | OpenAI 兼容 | `http://localhost:11434/v1` |
| Anthropic | Anthropic | `https://api.anthropic.com` |

若服务使用非标准接口路径，可在「请求参数与扩展」中填写自定义聊天路径、模型路径与 JSON 格式的自定义请求头。

## 构建与运行

**运行环境要求**

- Windows 10 1809 / Windows 11（x64、x86 或 ARM64）
- .NET 8 SDK 及以上
- Windows App Runtime 1.8（x64/x86/ARM64 对应版本）；未安装时可从微软官方渠道安装 Windows App Runtime 1.8，或在项目文件中启用 `<WindowsAppSDKSelfContained>true</WindowsAppSDKSelfContained>` 进行自包含发布

**构建**

```bash
dotnet restore StarlightCode.sln
dotnet build StarlightCode.sln -c Release -p:Platform=x64
```

**启动**

```bash
dotnet run --project src/StarlightCode/StarlightCode.csproj -p:Platform=x64
```

也可直接运行 `src\StarlightCode\bin\x64\Release\net8.0-windows10.0.19041.0\StarlightCode.exe`。本项目采用非打包（unpackaged）WinUI 3 部署方式，无需 MSIX 签名即可本地运行。

`NuGet.Config` 优先使用华为云 NuGet 国内镜像，其次回退至 nuget.org。

## 数据与密钥存储

所有用户数据位于 `%LOCALAPPDATA%\StarlightCode\`：

| 文件 | 内容 |
| --- | --- |
| `profiles.json` | 服务配置，API KEY 仅以 DPAPI 密文形式保存 |
| `conversations.json` | 会话与消息记录 |
| `prompts.json` | 提示词模板 |
| `themes.json` | 内置与自定义主题 |
| `settings.json` | 当前配置、主题、工具白名单与工作目录 |
| `model-cache.json` | 模型列表缓存（缓存键含密钥哈希，不保存密钥明文） |
| `tool-audit.json` | 本地工具调用审计 |

DPAPI 使用 `DataProtectionScope.CurrentUser` 与固定应用熵值，密文仅能在当前 Windows 用户账户下解密；更换用户或重装系统后需重新填写 API KEY。

## 本地工具安全策略

- 工具仅在「工具与权限」页配置的**工作目录**内生效，路径越界请求直接拒绝。
- 禁止读取 `.` 开头的隐藏文件，以及 `.env`、`*.key`、`*.pem`、`*.pfx`、凭据与配置文件。
- `write_text_file` 始终弹出确认框；其余工具可在设置中统一要求确认。
- 每次调用（含用户拒绝）写入审计记录；模型连续调用工具受「最大工具轮数」限制。

## 扩展方式

1. **新增 AI 协议**：实现 `Services/IAIProtocolAdapter.cs`，在 `Services/ProtocolRegistry.cs` 中注册，并在 `Models/ApiProfile.cs` 的 `ApiProtocol` 枚举与设置页协议下拉中补充选项。
2. **新增本地工具**：实现 `Services/Tools/ITool.cs`，在 `Services/Tools/ToolRegistry.cs` 中注册；工具会自动出现在白名单并生成对应的 JSON Schema 供模型调用。
3. **新增主题**：在「主题管理」页编辑 11 项配色并另存为新主题，或在 `ThemeService.BuildBuiltInThemes()` 中添加内置方案。

## 已知边界

- Anthropic 的模型自动发现依赖服务端提供 `/v1/models` 接口；若代理服务未实现该接口，会显示连接失败提示，可在配置中通过自定义模型路径适配。
- 流式工具调用的参数按分片累积后一次性执行，执行期间不支持中途修改参数。
- 本期本地工具为工作目录内的文件与时间能力，不包含任意 Shell 命令执行。
