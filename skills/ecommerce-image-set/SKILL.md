---
name: cross-border-ecommerce-image-gen
description: |
  跨境电商套图生成 Skill。用于为亚马逊/TikTok/Shopee等电商平台生成一套完整的商品营销图片提示词。
  当用户需要：(1) 根据商品图生成一套电商营销图的提示词 (2) 为跨境电商产品生成A+页面视觉方案
  (3) 批量生成多张不同版式的商品展示图提示词时，使用此 Skill。
  输入：商品图片 + 生成张数。输出：一组可直接喂给生图模型的结构化提示词数组。
---

# 跨境电商套图生成

## 概述

将一张商品图片转化为一组高质量的电商营销图生成提示词。流程：

1. 分析商品图 → 提取卖点 (T1)
2. 根据生成张数从排版词库选取版式 (T2)
3. 综合 T1 + T2 → 写出完整排版提示词 (T3)
4. 输出可直接喂给生图模型的提示词数组

## 工作流程

### Step 1: 接收输入

必须获取以下信息（用户未提供时主动询问）：

| 参数 | 说明 | 是否必填 |
|------|------|----------|
| 商品图片 | 用户上传的产品图 | ✅ |
| 生成张数 (layoutAmount) | 需要生成几张图 | ✅ |
| brandKey | 品牌信息（brandColor + fontStyle） | 可选，无则自动推荐 |
| salesRegion | 销售地区（决定模特人种/场景风格） | 可选，默认美国 |
| platform | 发布平台（Amazon/TikTok/Shopee等） | 可选，默认 Amazon |
| language | 目标语言 | 可选，默认 English |
| Ratio | 生图比例 | 可选，默认 --ar 4:3 |
| customSetting | 用户自定义设置 | 可选 |
| infringingWords | 侵权词列表 | 可选 |

### Step 2: 分析商品卖点 (生成 T1)

读取 `references/product-analysis-prompt.md` 获取完整的商品分析 prompt。

对用户上传的商品图执行分析，输出 JSON 格式的卖点信息：
- product_name: 产品名称
- target_audience: 目标人群与场景
- selling_points_description: 核心卖点
- craftsmanship_details: 材质/工艺细节
- usage_method: 使用方法
- category_path: Amazon 类目路径

将 `selling_points_description` + `craftsmanship_details` 合并作为 `customer_keywords`。

### Step 3: 从排版词库选取版式 (生成 T2)

读取 `references/layout-library.md` 获取完整的排版词库。

词库分类：
- **A系列 (A1-A9)**: 方形比例通用版式（沉浸场景/切片/卡片/极简/拼图/流程/辐射/全景/多视窗）
- **M系列 (M1-M18)**: 方形比例模特/服装专用版式（封面/对称/平铺/杂志/微观/图解/窗口/仪表/故事/网格/全景/阵列/画廊/对比/技术/感官/侧栏/矩阵）
- **L系列 (L1-L7)**: 带文字面板的通用版式
- **C模块 (C1-C19)**: 竖版模块（搭配/材质/功能/生活化）

**选取策略**：
1. 根据商品品类智能匹配（服装优先 M/C 系列，非服装优先 A/L 系列）
2. 根据 layoutAmount 选取对应数量的版式
3. 确保版式多样性（不重复同类型）
4. 第一张优先选择视觉冲击力强的版式（A1/M1/A8 等）

### Step 4: 写排版提示词 (生成 T3)

读取 `references/visual-director-prompt.md` 获取完整的 A+ 视觉营销总监 prompt。

将以下参数填入该 prompt 的工作流中：
- `{customer_keywords}` ← Step 2 提取的卖点
- `{layoutInfo}` ← Step 3 选取的版式词列表
- `{brandKey}` / `{brandColor}` / `{fontStyle}` ← 用户输入或自动推荐
- `{salesRegion}` / `{platform}` / `{language}` / `{Ratio}` ← 用户输入或默认值
- `{infringingWords}` / `{customSetting}` ← 用户输入或空
- `{layoutAmount}` ← 生成张数

### Step 5: 输出最终提示词

输出格式为 JSON 数组，每个元素包含：
```json
[
  {
    "prompt": "【视觉构图描述】...【brandColor】...【fontStyle】...【Text Color】...【Text on Image】...【language】...【宽高比】...【严格执行策略】...",
    "selling_point": "中文卖点，10字以内"
  }
]
```

**关键规则**（来自视觉营销总监 prompt）：
1. `selling_point` 必须中文输出，≤10字
2. `Text on Image` 必须使用目标语言，禁止出现敏感词
3. `brandColor` 只控制主色调/背景，禁止影响产品本身颜色
4. 产品颜色严格与输入图一致
5. 背景避免纯白，优先使用质感/场景
6. 禁止出现名牌元素/logo
7. 数组长度必须等于 layoutAmount

## 快速示例

**用户输入**: "帮我生成5张亚马逊A+图，品牌色#8B252E，卖美国，英语"（附商品图）

**执行流程**:
1. 分析商品图 → 得出卖点（如"四面弹面料、修身版型、防皱"）
2. 选5个版式 → [A1, A4, M5, L2, A3]
3. 综合生成5条完整 prompt
4. 输出 JSON 数组（5个元素）

## 注意事项

- 如果用户只给了图片没给张数，主动问"需要生成几张？"
- 如果商品明显是服装类，优先使用 M/C 系列版式
- 非服装品类（电子/家居/户外等）优先使用 A/L 系列
- 每次选版式时要考虑多样性，避免风格雷同
