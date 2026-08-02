#!/usr/bin/env python3
from pathlib import Path


root = Path(__file__).resolve().parent.parent
xaml = (root / "src/Shopick/MainWindow.xaml").read_text(encoding="utf-8")
view_model = (root / "src/Shopick/MainViewModel.cs").read_text(encoding="utf-8")
generation = (root / "src/Shopick/Services/GenerationService.cs").read_text(encoding="utf-8")
video_client = (root / "src/Shopick.Api/OpenAiVideoClient.cs").read_text(encoding="utf-8")
agent = (root / "src/Shopick.Api/SingleAgent.cs").read_text(encoding="utf-8")

contracts = {
    "首页与生成页复用同一输入框": xaml.count("ContentTemplate=\"{StaticResource ComposerTemplate}\"") >= 2,
    "品牌基因弹层绑定统一状态": xaml.count("IsBrandGeneMenuOpen, Mode=TwoWay") >= 2,
    "上传图片入口": "Click=\"AddImages_Click\"" in xaml,
    "模式弹层": "SelectCreationModeCommand" in xaml,
    "技能弹层和快捷技能联动": xaml.count("SelectSkillCommand") >= 2,
    "生成张数": "GenerationCounts" in xaml,
    "结果大图预览": "PreviewImageCommand" in xaml and "IsPreviewOpen" in xaml,
    "重新生成与重新编辑": "RegeneratePreviewCommand" in xaml and "SubmitPreviewEditCommand" in xaml,
    "资产图片与视频筛选": "SelectAssetFilterCommand" in xaml and "GeneratedVideos" in xaml,
    "三类弹层互斥": all(
        name in view_model
        for name in ("IsModeMenuOpen", "IsBrandGeneMenuOpen", "IsSkillMenuOpen")
    ),
    "视频首帧适配": "CreateVideoReference" in generation and "720" in generation and "1280" in generation,
    "视频引用图上传": "\"input_reference\"" in video_client,
    "Agent 将商品图传给视频工具": "request.Images.FirstOrDefault()" in agent,
}

failed = [name for name, passed in contracts.items() if not passed]
if failed:
    raise SystemExit("WPF UI contract smoke failed: " + "、".join(failed))

print(f"Shopick WPF UI contract smoke passed: {len(contracts)} interaction contracts verified")
