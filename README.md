# Shopick AI 工作室

面向 macOS 与 Windows 的 C# 电商视觉设计桌面产品。当前跨平台桌面端采用 Avalonia，保留原 WPF 客户端作为迁移对照；同一套界面代码可分别输出 Mac 应用与 Windows 安装包。

## 已完成

- 采用即梦式创作工作台结构：全局窄功能栏、首页中央创作区、生成页会话侧栏、结果流和底部输入框。
- 首页和生成页严格复用同一套大输入框；输入框内的加号会打开 Windows 本地文件选择器，也支持拖放，最多选择 6 张商品图。
- 输入框支持在 Agent 模式、图片生成、视频生成三种创作模式间切换，首页和生成页共用同一套交互。
- 输入框内的“品牌基因”按钮集中管理销售国家/地区、内容语言、发布平台和条件式 A+ 设置，国家会联动当地语言，三项均可直接输入自定义值。
- “技能”菜单和首页纯文字快捷项包含亚马逊套图、亚马逊 A+ 图、亚马逊卖点图、亚马逊场景图、国内电商主图、国内种草图、白底图、视频复刻和带货口播九项能力，并与输入框状态联动。
- 亚马逊套图和亚马逊 A+图支持选择高级 A+（1460 × 600）或普通 A+（970 × 600）；高级 A+ 可额外勾选对应手机 A+。
- 发送后进入对话生成页，展示用户消息、模型回复和四宫格图片结果。
- 点击对话缩略图会打开独立的全窗口结果预览，不会向既有对话流插入临时内容；预览支持上一张、下一张、下载、重新编辑和重新生成。
- “重新编辑”会在预览底部展开输入框；“重新生成”会沿用原商品图、技能与品牌基因，在原会话中直接追加一次生成任务。
- 独立资产页集中展示本机生成结果，点击资产会复用同一套大图预览。
- 生成页会话侧栏和资产记录均使用本机 JSON 持久化。
- 设置页、Skill 服务地址、Windows 开机启动。
- 用户头像菜单、积分、余额和退出登录状态。
- Windows 11 深色系统标题栏、圆角窗口和高 DPI 清单。
- Inno Setup 安装包脚本，按当前用户安装，不需要管理员权限。
- 已安装 `amazon-image-skill`、`amazon-scene-image`、`jianying-china-ecommerce-image-templates`、`jianying-seeding-image` 和 `whitebgimage`，并保留原跨境电商套图 Skill 作为兼容回退。
- 已接入仅服务电商视觉设计的路由 Agent：LLM 只选择 Skill、裸生图、裸生视频或直接回复，不制定 Plan；同时保留会话记忆和自动上下文压缩。
- GitHub Actions Windows 流水线，可生成 Inno Setup 安装程序。

## 运行

安装 .NET 10 SDK，然后在 macOS 或 Windows 执行：

```bash
dotnet run --project src/Shopick.Desktop/Shopick.Desktop.csproj
```

跨平台客户端使用浅色创作工作台，可在 Mac 上直接查看和调试。未连接本地 API 时，应用运行在演示模式。

## 生成 Mac 应用

```bash
DOTNET=/path/to/dotnet ./scripts/build-mac-app.sh
```

输出为 `artifacts/macos/Shopick-0.2.0.app`，其中已包含跨平台桌面端、本地 API 与 Skills。OpenAI API Key 从应用设置页写入 macOS 钥匙串，不会进入状态文件、源码或安装包。

连接后端后，视频能力会调用独立视频工具并下载 MP4，用户可从对话中使用系统默认播放器打开；演示模式不会调用模型。

## 启动套图 Skill 服务

服务端读取现有 Skill 文件和 `OPENAI_API_KEY` 环境变量。密钥不会进入桌面安装包或本机状态文件。

```powershell
$env:OPENAI_API_KEY="your-server-side-key"
dotnet run --project .\src\Shopick.Api\Shopick.Api.csproj --urls http://127.0.0.1:5080
```

随后在桌面端设置页把 Skill 服务地址填为 `http://127.0.0.1:5080`。后端会加载会话记忆，必要时压缩上下文，再由 LLM 只输出一次路由决定。Agent 模式会选择 `skill`、`image`、`video` 或 `respond`；选择 `skill` 后，宿主直接执行 Skill 并并发调用图片模型。用户显式选择图片或视频模式时直接走对应裸模型。系统不生成 Plan，也没有 ReAct 循环或多 Agent 编排。

默认文本模型为 `gpt-5.6`、生图模型为 `gpt-image-2`、视频模型为 `sora-2`，可通过 `OPENAI_TEXT_MODEL`、`OPENAI_IMAGE_MODEL` 和 `OPENAI_VIDEO_MODEL` 修改。服务按 `skillId` 从仓库 `skills/` 下加载对应 Skill；`SHOPICK_SKILL_PATH` 仍可覆盖亚马逊套图 Skill。正式部署时建议同时配置 `SHOPICK_API_TOKEN`。

会话记忆默认保存在服务端本地应用数据目录，可用 `SHOPICK_MEMORY_PATH` 修改。上下文超过 12 轮或 12000 字符时自动压缩，可用 `SHOPICK_CONTEXT_COMPACT_CHARS` 调整阈值。

如果暂时没有模型密钥，可用确定性的假图片模式验证完整接口：

```bash
DOTNET=/tmp/shopick-dotnet/dotnet ./scripts/smoke-api.sh
```

## 接口说明

在设置页填写服务地址，客户端会调用 `POST /v1/agent`。接口细节见 [docs/skill-api.md](docs/skill-api.md)，运行内核见 [docs/single-agent-architecture.md](docs/single-agent-architecture.md)。

开发环境的访问令牌通过 `SHOPICK_API_TOKEN` 环境变量提供。不要把模型 API Key 或长期密钥写入源码、配置文件或安装包。

## 生成 Windows 安装包

1. 在 Windows 11 安装 .NET 10 SDK。
2. 安装 Inno Setup 6。
3. 在仓库根目录运行：

```powershell
.\installer\build-installer.ps1
```

输出文件：

```text
artifacts\installer\Shopick-Setup-0.2.0.exe
```

正式对外发布前还需要使用可信代码签名证书签署 EXE，避免 Windows SmartScreen 报警。

仓库也包含 `.github/workflows/windows-installer.yml`。手动触发该工作流或推送 `v*` 标签，会在 Windows runner 上安装 Inno Setup、静默安装生成的 Setup、验证 WPF 能启动、静默卸载，最后上传安装程序 artifact。

## 本机数据

运行数据保存在：

```text
Windows：`%LocalAppData%\Shopick`

macOS：`~/Library/Application Support/Shopick`
```

程序卸载时不会自动删除历史生成图片，避免误删用户作品。
