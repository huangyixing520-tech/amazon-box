# Shopick Single Agent 服务接口

WPF 客户端只负责交互、文件选择、历史记录和结果展示。模型密钥、Skill 内容、积分扣减与用户鉴权应放在服务端，不能写进 Windows 安装包。

## Agent 接口

`POST /v1/agent`

`POST /v1/generate` 保留为兼容别名，执行同一套 Single Agent 流程。

请求类型：`multipart/form-data`

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `conversationId` | string | 客户端会话 ID；相同 ID 共享记忆，最长 128 字符 |
| `creationMode` | string | `agent`、`image` 或 `video` |
| `skillId` | string | 图片：`suite`、`selling-points`、`aplus`、`amazon-scene`、`china-main-image`、`china-seeding`、`white-background`；视频：`video-replica`、`video-talking` |
| `prompt` | string | 用户输入，可为空 |
| `salesRegion` | string | 销售国家/地区，影响模特人种、场景和市场风格；默认 `United States` |
| `language` | string | 图片内文案的目标语言；默认 `English` |
| `platform` | string | 发布平台，如 `Amazon`、`TikTok Shop`、`Shopee`；默认 `Amazon` |
| `aPlusType` | string | 仅 `suite`、`aplus` 使用：`高级 A+（1460 × 600）` 或 `普通 A+（970 × 600）` |
| `generateMobileAPlus` | bool | 仅高级 A+ 可为 `true`，表示规划对应手机 A+ |
| `generationCount` | int | 图片生成数量，1-8，默认 4；视频固定生成 1 条 |
| `images` | file[] | 可选；0-6 张 PNG、JPG 或 WebP 商品图，单张最大 20 MB，总计最大 50 MB。除 `china-seeding` 可接收明确文字主体外，其余结构化 Skill 需要至少 1 张可靠商品图；裸文生图可为 0 张 |

开发环境可通过 `SHOPICK_API_TOKEN` 环境变量提供 Bearer Token。正式版应由登录流程换取短期访问令牌，并保存在 Windows 凭据管理器中。

成功响应：

```json
{
  "conversationId": "session-123",
  "message": "已完成亚马逊套图生成，共 4 张。",
  "planSummary": "计划：完成亚马逊套图 · skill → image",
  "plan": {
    "intent": "用户需要使用套图 Skill 生成 4 张 Amazon 商品图。",
    "asset_understanding": "商品参考图展示同一商品的正面与侧面，应保留可见颜色、材质、结构和标识。",
    "selected_skill": "suite",
    "goal": "完成亚马逊套图",
    "steps": [
      {
        "order": 1,
        "tool": "skill",
        "instruction": "执行所选电商 Skill。",
        "expected_output": "4 条生图提示词"
      },
      {
        "order": 2,
        "tool": "image",
        "instruction": "生成 4 张图片。",
        "expected_output": "4 张 PNG 图片"
      }
    ]
  },
  "images": [
    "https://cdn.example.com/result/1.png",
    "https://cdn.example.com/result/2.png",
    "https://cdn.example.com/result/3.png",
    "https://cdn.example.com/result/4.png"
  ],
  "videos": []
}
```

`images` 和 `videos` 可以返回绝对 URL，也可以返回相对于服务地址的 URL。客户端会携带同一个 Bearer Token 下载结果，并保存到 `%LocalAppData%\Shopick\Generations`。图片可在应用内预览，视频通过系统默认播放器打开。

失败时返回非 2xx 状态码和可读错误信息。客户端会把错误显示在当前对话中。

## 仓库内置适配器

`src/Shopick.Api` 已实现上述接口：

- 按 `skillId` 加载 `skills/amazon-image-set`、`amazon-scene-image`、`china-ecommerce-main-image`、`china-seeding-image` 或 `white-background-image`；兼容单文件自包含 Skill 和带 `references` 的旧 Skill。
- 系统提示词只允许处理电商视觉设计；Planner 直接读取输入图片，先输出意图、事实化素材结论和 `selected_skill`，再在 `respond`、`skill → image`、`image`、`video` 四条白名单路径中选择，不使用 ReAct 或动态重规划。
- 按 `conversationId` 将摘要和最近对话保存在 `SHOPICK_MEMORY_PATH`；超过 12 轮或 `SHOPICK_CONTEXT_COMPACT_CHARS` 阈值时由 LLM 压缩。
- 每个 Skill 都以最新 `SKILL.md` 作为对应任务的最高优先级规则；宿主只负责注入意图、素材、平台、数量等上下文并结构化接收内部生图提示词。
- 将市场表单和 A+ 选项注入商品分析与视觉总监流程，不使用写死市场参数。
- 结构化分析默认使用 `gpt-5.6`，可用 `OPENAI_TEXT_MODEL` 覆盖；生图默认使用 `gpt-image-2`，可用 `OPENAI_IMAGE_MODEL` 覆盖。
- 系统校验请求数量对应的完整且不同提示词并并行生成；白底图按 Skill 先生成一条精修指令，再按请求数量调用图片工具；国内种草图支持 1-8 张。
- 将 PNG/MP4 保存在 `SHOPICK_OUTPUT_PATH` 或系统本地应用数据目录，通过 `/generated/{fileName}` 返回。
- 当设置 `SHOPICK_FAKE_GENERATION=1` 时返回确定性测试媒体，不调用外网，供四条路由的冒烟测试使用。

服务健康检查为 `GET /health`，其中 `skillReady` 表示全部内置 Skill 是否可读取，`installedSkills` 返回可调用的 Skill ID。

没有商品图时，裸生图可以根据文字从零创作；需要保留真实商品的结构化 Skill 会返回上传引导，不会凭空猜测产品。

视频工具默认调用 `sora-2` 生成 8 秒 `720x1280` MP4，可用 `OPENAI_VIDEO_MODEL` 覆盖。当前先做文字到视频，不把商品图作为首帧参考。OpenAI 已公告 Videos API 与 Sora 2 系列将在 2026-09-24 下线，因此正式发布前应替换 `OpenAiVideoClient`，Agent 和接口契约无需改变。
