# Shopick Router Agent 架构

Shopick 采用一个简单的 Router Agent。LLM 每轮只选择一次 `skill`、`image`、`video` 或 `respond`，不生成 Plan、不拆解步骤，也没有 ReAct 循环或多 Agent 编排。

```mermaid
flowchart LR
    UI[WPF 客户端] --> API[POST /v1/agent]
    API --> MEMORY[加载会话记忆]
    MEMORY --> COMPACT{超过上下文阈值?}
    COMPACT -- 是 --> SUMMARY[LLM 压缩摘要]
    COMPACT -- 否 --> ROUTE
    SUMMARY --> ROUTE[LLM 意图分析 + 素材理解 + Route]
    ROUTE --> SKILL_PATH[skill → 并发 image]
    ROUTE --> IMAGE_PATH[image]
    ROUTE --> VIDEO_PATH[video]
    ROUTE --> RESPOND_PATH[respond]
    SKILL_PATH --> STORE[结果存储]
    IMAGE_PATH --> STORE
    VIDEO_PATH --> STORE
    RESPOND_PATH --> STORE
    STORE --> SAVE[写回会话记忆]
    SAVE --> OUTPUT[文字 + 路由摘要 + 图片/视频 URL]
```

## 一轮请求

1. 使用 `conversationId` 从本地 JSON 加载摘要和最近对话。
2. 最近对话超过 12 轮或默认 12000 字符时，调用 LLM 生成压缩摘要，只保留最近 2 轮原文。
3. Router 同时接收文字、会话上下文和商品图，通过严格 JSON Schema 只输出 `intent`、`asset_understanding`、`action`、`selected_skill` 和 `instruction`。
4. `action=skill` 时直接执行 Skill，并把 Skill 输出的若干生图提示词并发交给图片模型；`image`、`video` 和 `respond` 直接调用对应能力。
5. 工具结果不会重新喂给 Router。
6. 生成结果、意图和素材结论写回会话记忆，再返回客户端。

## 核心边界

- `SingleAgent.cs`：电商视觉路由 SP、Skill 选择、压缩判断、直接执行和最终回复。
- `AgentMemoryStore.cs`：按会话隔离、并发锁、原子 JSON 持久化。
- `SkillLoader.cs`：按 `skillId` 读取仓库内对应的新 Skill，亚马逊套图缺失时才回退旧 Skill。
- `SkillWorkflow.cs`：以新 Skill 内容为最高优先级，生成请求数量对应的受约束图片提示词。
- `OpenAiImageClient.cs`：图片工具；无参考图走文生图，有参考图走编辑。
- `OpenAiVideoClient.cs`：视频工具的供应商隔离层。
- `GenerationStore.cs`：保存 PNG/MP4，并通过受鉴权的 URL 输出。

## 配置

| 环境变量 | 默认值 | 说明 |
| --- | --- | --- |
| `OPENAI_TEXT_MODEL` | `gpt-5.6` | Route、记忆压缩和 Skill 结构化生成 |
| `OPENAI_IMAGE_MODEL` | `gpt-image-2` | 图片工具 |
| `OPENAI_VIDEO_MODEL` | `sora-2` | 视频工具 |
| `SHOPICK_MEMORY_PATH` | 系统本地应用数据目录 | 会话记忆目录 |
| `SHOPICK_CONTEXT_COMPACT_CHARS` | `12000` | 触发上下文压缩的字符阈值，最小 1000 |
| `SHOPICK_OUTPUT_PATH` | 系统本地应用数据目录 | PNG/MP4 输出目录 |

当前视频工具先实现文字到 8 秒竖屏视频，不把商品图作为首帧参考。需要商品一致性时，再在视频工具内部增加供应商要求的图片归一化，不改 Agent 内核。

OpenAI 已宣布 Videos API 和 Sora 2 系列将在 2026-09-24 下线，因此 `OpenAiVideoClient` 是明确的可替换边界：[官方视频生成说明](https://developers.openai.com/api/docs/guides/video-generation)。
