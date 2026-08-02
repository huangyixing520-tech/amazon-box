using System.Collections.ObjectModel;
using System.Diagnostics;
using Shopick.Services;

namespace Shopick;

public sealed class MainViewModel : ObservableObject
{
    private readonly AppStateStore _store = new();
    private readonly GenerationService _generationService;
    private string _currentPage = "home";
    private string _prompt = string.Empty;
    private string _composerNotice = string.Empty;
    private string _settingsNotice = string.Empty;
    private string _salesRegion = "美国（United States）";
    private string _language = "英语（English）";
    private string _platform = "Amazon";
    private string _aPlusType = "高级 A+（1460 × 600）";
    private bool _generateMobileAPlus;
    private int _generationCount = 4;
    private CreationModeOption _selectedCreationMode;
    private SkillOption _selectedSkill;
    private ConversationSession? _currentSession;
    private AppSettings _settings = new();
    private UserProfile _user = new();
    private bool _isAccountMenuOpen;
    private bool _isModeMenuOpen;
    private bool _isBrandGeneMenuOpen;
    private bool _isSkillMenuOpen;
    private string _assetFilter = "all";
    private bool _isPreviewOpen;
    private bool _isPreviewEditOpen;
    private string _previewEditPrompt = string.Empty;
    private string _previewPrompt = string.Empty;
    private ImageAsset? _previewImage;
    private List<ImageAsset> _previewImages = [];
    private int _previewIndex;
    private ConversationSession? _previewSession;
    private ChatMessage? _previewUserMessage;

    public MainViewModel()
    {
        _generationService = new GenerationService(_store);
        CreationModes =
        [
            new CreationModeOption { Id = "agent", Name = "Agent 模式", Glyph = "\uE945" },
            new CreationModeOption { Id = "image", Name = "图片生成", Glyph = "\uEB9F" },
            new CreationModeOption { Id = "video", Name = "视频生成", Glyph = "\uE714" }
        ];
        _selectedCreationMode = CreationModes[0];
        _selectedCreationMode.IsSelected = true;

        NoSkill = new SkillOption
        {
            Id = string.Empty,
            Name = "未选择",
            Description = "不调用技能，直接与 Agent 对话",
            Hint = "输入电商视觉问题，直接与 Shopick Agent 对话",
            Glyph = "\uE8BD"
        };
        Skills =
        [
            new SkillOption
            {
                Id = "listing",
                Name = "Listing 生成",
                Description = "生成 Amazon Listing 文案与配套商品套图",
                Hint = "上传商品图，补充商品类型、材质、规格和核心卖点",
                Glyph = "\uE8A5"
            },
            new SkillOption
            {
                Id = "suite",
                Name = "亚马逊套图",
                Description = "生成风格统一的亚马逊卖点图与 A+ 素材",
                Hint = "上传商品图，选择 A+ 类型并描述想突出的卖点",
                Glyph = "\uE91B"
            },
            new SkillOption
            {
                Id = "aplus",
                Name = "亚马逊 A+图",
                Description = "生成适配亚马逊详情页的 A+ 素材",
                Hint = "输入站点、类目和品牌调性，生成 A+ 页面素材",
                Glyph = "\uEA86"
            },
            new SkillOption
            {
                Id = "selling-points",
                Name = "亚马逊卖点图",
                Description = "生成亚马逊卖点图或商品信息图",
                Hint = "告诉我产品的核心功能、材质或用户痛点",
                Glyph = "\uE8D2"
            },
            new SkillOption
            {
                Id = "amazon-scene",
                Name = "亚马逊场景图",
                Description = "生成写实的亚马逊生活方式商品图",
                Hint = "上传可靠商品图，描述受众、场景和想表达的卖点",
                Glyph = "\uE91B"
            },
            new SkillOption
            {
                Id = "china-main-image",
                Name = "国内电商主图",
                Description = "生成淘宝、天猫、京东等中文商品主图",
                Hint = "上传商品图，补充平台、促销主题或主图要求",
                Glyph = "\uEB9F"
            },
            new SkillOption
            {
                Id = "china-seeding",
                Name = "国内种草图",
                Description = "生成种草组图、好物分享图和探店图",
                Hint = "上传素材或直接描述要种草的商品、服务或场景",
                Glyph = "\uE8D2"
            },
            new SkillOption
            {
                Id = "white-background",
                Name = "白底图",
                Description = "生成标准主图与干净构图",
                Hint = "上传商品图，补充需要保留的角度和细节",
                Glyph = "\uEB9F"
            },
            new SkillOption
            {
                Id = "video-replica",
                Name = "视频复刻",
                Description = "复刻参考视频的镜头结构与节奏",
                Hint = "描述需要复刻的镜头、节奏和视觉风格",
                Glyph = "\uE8B8"
            },
            new SkillOption
            {
                Id = "video-talking",
                Name = "带货口播",
                Description = "生成本地化商品口播短片",
                Hint = "上传商品图，描述口播人设、语气和核心卖点",
                Glyph = "\uE720"
            }
        ];
        SkillMenuOptions = [NoSkill, .. Skills];
        _selectedSkill = NoSkill;
        _selectedSkill.IsSelected = true;

        SendCommand = new AsyncRelayCommand(SendAsync, CanSend);
        SelectCreationModeCommand = new RelayCommand(SelectCreationMode);
        SelectSkillCommand = new RelayCommand(SelectSkill);
        SelectAssetFilterCommand = new RelayCommand(SelectAssetFilter);
        RemoveComposerImageCommand = new RelayCommand(RemoveComposerImage);
        GoHomeCommand = new RelayCommand(_ => GoHome());
        ShowGenerationCommand = new RelayCommand(_ => ShowGeneration());
        ShowAssetsCommand = new RelayCommand(_ => SetPage("assets"));
        ShowSettingsCommand = new RelayCommand(_ => SetPage("settings"));
        OpenSessionCommand = new RelayCommand(OpenSession);
        NewChatCommand = new RelayCommand(_ => GoHome());
        SaveSettingsCommand = new AsyncRelayCommand(SaveSettingsAsync);
        ToggleAccountMenuCommand = new RelayCommand(_ => IsAccountMenuOpen = !IsAccountMenuOpen);
        LogoutCommand = new AsyncRelayCommand(LogoutAsync);
        PreviewImageCommand = new RelayCommand(OpenPreview);
        OpenVideoCommand = new RelayCommand(OpenVideo);
        ClosePreviewCommand = new RelayCommand(_ => ClosePreview());
        PreviousPreviewCommand = new RelayCommand(_ => MovePreview(-1));
        NextPreviewCommand = new RelayCommand(_ => MovePreview(1));
        TogglePreviewEditCommand = new RelayCommand(_ => IsPreviewEditOpen = !IsPreviewEditOpen);
        RegeneratePreviewCommand = new AsyncRelayCommand(RegeneratePreviewAsync, () => PreviewImage is not null);
        SubmitPreviewEditCommand = new AsyncRelayCommand(
            SubmitPreviewEditAsync,
            () => !string.IsNullOrWhiteSpace(PreviewEditPrompt));

        ComposerImages.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasComposerImages));
            SendCommand.RaiseCanExecuteChanged();
        };
    }

    public ObservableCollection<CreationModeOption> CreationModes { get; }
    public ObservableCollection<SkillOption> Skills { get; }
    public SkillOption NoSkill { get; }
    public IReadOnlyList<SkillOption> SkillMenuOptions { get; }
    public ObservableCollection<ConversationSession> Sessions { get; } = [];
    public ObservableCollection<ImageAsset> ComposerImages { get; } = [];
    public IReadOnlyList<int> GenerationCounts { get; } = [1, 2, 3, 4, 5, 6, 7, 8];
    public IReadOnlyList<string> SalesRegions { get; } =
    [
        "美国（United States）", "英国（United Kingdom）", "加拿大（Canada）", "澳大利亚（Australia）",
        "德国（Germany）", "法国（France）", "意大利（Italy）", "西班牙（Spain）",
        "荷兰（Netherlands）", "波兰（Poland）", "瑞典（Sweden）", "日本（Japan）",
        "韩国（South Korea）", "印度（India）", "新加坡（Singapore）", "泰国（Thailand）",
        "越南（Vietnam）", "马来西亚（Malaysia）", "印度尼西亚（Indonesia）", "菲律宾（Philippines）",
        "巴西（Brazil）", "墨西哥（Mexico）", "智利（Chile）", "阿联酋（United Arab Emirates）",
        "沙特阿拉伯（Saudi Arabia）", "中国（China）", "俄罗斯（Russia）", "欧洲（Europe）",
        "拉丁美洲（Latin America）", "中东海湾（GCC）"
    ];
    public IReadOnlyList<string> Languages { get; } =
    [
        "英语（English）", "中文（Chinese）", "日语（Japanese）", "德语（German）",
        "法语（French）", "意大利语（Italian）", "西班牙语（Spanish）", "葡萄牙语（Portuguese）",
        "韩语（Korean）", "泰语（Thai）", "越南语（Vietnamese）", "马来语（Malay）",
        "印度尼西亚语（Indonesian）", "菲律宾语（Filipino）", "阿拉伯语（Arabic）", "荷兰语（Dutch）",
        "波兰语（Polish）", "瑞典语（Swedish）", "土耳其语（Turkish）", "俄语（Russian）"
    ];
    public IReadOnlyList<string> Platforms { get; } =
    [
        "Amazon", "淘宝", "天猫", "京东", "拼多多", "抖音电商", "小红书",
        "TikTok Shop", "Temu", "Shopee", "SHEIN", "AliExpress", "Shopify",
        "eBay", "Etsy", "Lazada", "Walmart Marketplace", "Mercado Libre", "Rakuten", "Coupang"
    ];
    public IReadOnlyList<string> APlusTypes { get; } =
    [
        "高级 A+（1460 × 600）",
        "普通 A+（970 × 600）"
    ];

    public AsyncRelayCommand SendCommand { get; }
    public RelayCommand SelectCreationModeCommand { get; }
    public RelayCommand SelectSkillCommand { get; }
    public RelayCommand SelectAssetFilterCommand { get; }
    public RelayCommand RemoveComposerImageCommand { get; }
    public RelayCommand GoHomeCommand { get; }
    public RelayCommand ShowGenerationCommand { get; }
    public RelayCommand ShowAssetsCommand { get; }
    public RelayCommand ShowSettingsCommand { get; }
    public RelayCommand OpenSessionCommand { get; }
    public RelayCommand NewChatCommand { get; }
    public AsyncRelayCommand SaveSettingsCommand { get; }
    public RelayCommand ToggleAccountMenuCommand { get; }
    public AsyncRelayCommand LogoutCommand { get; }
    public RelayCommand PreviewImageCommand { get; }
    public RelayCommand OpenVideoCommand { get; }
    public RelayCommand ClosePreviewCommand { get; }
    public RelayCommand PreviousPreviewCommand { get; }
    public RelayCommand NextPreviewCommand { get; }
    public RelayCommand TogglePreviewEditCommand { get; }
    public AsyncRelayCommand RegeneratePreviewCommand { get; }
    public AsyncRelayCommand SubmitPreviewEditCommand { get; }

    public event EventHandler? RequestScrollToEnd;

    public string Prompt
    {
        get => _prompt;
        set
        {
            if (SetProperty(ref _prompt, value))
            {
                OnPropertyChanged(nameof(IsPromptEmpty));
                SendCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string SalesRegion
    {
        get => _salesRegion;
        set
        {
            if (SetProperty(ref _salesRegion, value) && RecommendedLanguages.TryGetValue(value, out var language))
            {
                Language = language;
            }
        }
    }

    public string Language
    {
        get => _language;
        set => SetProperty(ref _language, value);
    }

    public string Platform
    {
        get => _platform;
        set => SetProperty(ref _platform, value);
    }

    public string APlusType
    {
        get => _aPlusType;
        set
        {
            if (!SetProperty(ref _aPlusType, value))
            {
                return;
            }

            if (!IsAdvancedAPlus)
            {
                GenerateMobileAPlus = false;
            }

            OnPropertyChanged(nameof(IsAdvancedAPlus));
            OnPropertyChanged(nameof(ShowMobileAPlusOption));
        }
    }

    public bool GenerateMobileAPlus
    {
        get => _generateMobileAPlus;
        set => SetProperty(ref _generateMobileAPlus, value);
    }

    public string ComposerNotice
    {
        get => _composerNotice;
        set
        {
            if (SetProperty(ref _composerNotice, value))
            {
                OnPropertyChanged(nameof(HasComposerNotice));
            }
        }
    }

    public string SettingsNotice
    {
        get => _settingsNotice;
        set
        {
            if (SetProperty(ref _settingsNotice, value))
            {
                OnPropertyChanged(nameof(HasSettingsNotice));
            }
        }
    }

    public SkillOption SelectedSkill
    {
        get => _selectedSkill;
        private set
        {
            if (SetProperty(ref _selectedSkill, value))
            {
                OnPropertyChanged(nameof(ComposerHint));
                OnPropertyChanged(nameof(ShowAPlusSettings));
                OnPropertyChanged(nameof(ShowMobileAPlusOption));
            }
        }
    }

    public int GenerationCount
    {
        get => _generationCount;
        set => SetProperty(ref _generationCount, Math.Clamp(value, 1, 8));
    }

    public CreationModeOption SelectedCreationMode
    {
        get => _selectedCreationMode;
        private set => SetProperty(ref _selectedCreationMode, value);
    }

    public ConversationSession? CurrentSession
    {
        get => _currentSession;
        private set
        {
            if (SetProperty(ref _currentSession, value))
            {
                OnPropertyChanged(nameof(CurrentMessages));
                OnPropertyChanged(nameof(CurrentSessionTitle));
            }
        }
    }

    public AppSettings Settings
    {
        get => _settings;
        private set
        {
            if (SetProperty(ref _settings, value))
            {
                OnPropertyChanged(nameof(ServiceStatus));
            }
        }
    }

    public UserProfile User
    {
        get => _user;
        private set => SetProperty(ref _user, value);
    }

    public bool IsAccountMenuOpen
    {
        get => _isAccountMenuOpen;
        set => SetProperty(ref _isAccountMenuOpen, value);
    }

    public bool IsModeMenuOpen
    {
        get => _isModeMenuOpen;
        set
        {
            if (SetProperty(ref _isModeMenuOpen, value) && value)
            {
                IsBrandGeneMenuOpen = false;
                IsSkillMenuOpen = false;
            }
        }
    }

    public bool IsBrandGeneMenuOpen
    {
        get => _isBrandGeneMenuOpen;
        set
        {
            if (SetProperty(ref _isBrandGeneMenuOpen, value) && value)
            {
                IsModeMenuOpen = false;
                IsSkillMenuOpen = false;
            }
        }
    }

    public bool IsSkillMenuOpen
    {
        get => _isSkillMenuOpen;
        set
        {
            if (SetProperty(ref _isSkillMenuOpen, value) && value)
            {
                IsModeMenuOpen = false;
                IsBrandGeneMenuOpen = false;
            }
        }
    }

    public bool IsPreviewOpen
    {
        get => _isPreviewOpen;
        private set => SetProperty(ref _isPreviewOpen, value);
    }

    public ImageAsset? PreviewImage
    {
        get => _previewImage;
        private set
        {
            if (SetProperty(ref _previewImage, value))
            {
                OnPropertyChanged(nameof(PreviewCounter));
            }
        }
    }

    public bool IsPreviewEditOpen
    {
        get => _isPreviewEditOpen;
        private set => SetProperty(ref _isPreviewEditOpen, value);
    }

    public string PreviewEditPrompt
    {
        get => _previewEditPrompt;
        set
        {
            if (SetProperty(ref _previewEditPrompt, value))
            {
                SubmitPreviewEditCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string PreviewPrompt
    {
        get => _previewPrompt;
        private set => SetProperty(ref _previewPrompt, value);
    }

    public ObservableCollection<ChatMessage> CurrentMessages => CurrentSession?.Messages ?? [];
    public string CurrentSessionTitle => CurrentSession?.Title ?? "新对话";
    public string ComposerHint => SelectedSkill.Hint;
    public bool ShowAPlusSettings => SelectedSkill.Id is "suite" or "aplus" or "listing";
    public bool IsAdvancedAPlus => APlusType.StartsWith("高级 A+", StringComparison.Ordinal);
    public bool ShowMobileAPlusOption => ShowAPlusSettings && IsAdvancedAPlus;
    public string ServiceStatus => string.IsNullOrWhiteSpace(Settings.ApiBaseUrl)
        ? "演示模式：界面流程可用，尚未连接套图 Skill 服务"
        : $"已配置服务：{Settings.ApiBaseUrl.TrimEnd('/')}";
    public string ApiKeyStatus => string.IsNullOrWhiteSpace(PlatformServices.GetStoredApiKey())
        ? "尚未配置 API Key"
        : "API Key 已配置，可直接使用本地生成服务";
    public string PreviewCounter => _previewImages.Count == 0 ? string.Empty : $"{_previewIndex + 1} / {_previewImages.Count}";
    public string PreviewModeName => CreationModes.FirstOrDefault(option => option.Id == _previewSession?.CreationModeId)?.Name
                                     ?? SelectedCreationMode.Name;
    public string PreviewSkillName => _previewSession is null
        ? SelectedSkill.Name
        : string.IsNullOrWhiteSpace(_previewSession.SkillId)
            ? NoSkill.Name
            : Skills.FirstOrDefault(option => option.Id == _previewSession.SkillId)?.Name ?? SelectedSkill.Name;
    public string PreviewDetails => _previewSession is null
        ? $"{Platform}  ·  {Language}  ·  {SalesRegion}"
        : $"{_previewSession.Platform}  ·  {_previewSession.Language}  ·  {_previewSession.SalesRegion}";
    public IReadOnlyList<ImageAsset> GeneratedAssets => Sessions
        .SelectMany(session => session.Messages)
        .SelectMany(message => message.Images)
        .Where(image => image.IsGenerated)
        .GroupBy(image => $"{image.Path}\u001f{image.Name}", StringComparer.OrdinalIgnoreCase)
        .Select(group => group.First())
        .ToList();
    public IReadOnlyList<VideoAsset> GeneratedVideos => Sessions
        .SelectMany(session => session.Messages)
        .SelectMany(message => message.Videos)
        .Where(video => File.Exists(video.Path))
        .GroupBy(video => $"{video.Path}\u001f{video.Name}", StringComparer.OrdinalIgnoreCase)
        .Select(group => group.First())
        .ToList();
    public bool IsPromptEmpty => string.IsNullOrWhiteSpace(Prompt);
    public bool HasComposerImages => ComposerImages.Count > 0;
    public bool HasComposerNotice => !string.IsNullOrWhiteSpace(ComposerNotice);
    public bool HasSettingsNotice => !string.IsNullOrWhiteSpace(SettingsNotice);
    public bool HasSessions => Sessions.Count > 0;
    public bool HasGeneratedAssets => GeneratedAssets.Count > 0 || GeneratedVideos.Count > 0;
    public bool ShowImageAssets => _assetFilter != "videos" && GeneratedAssets.Count > 0;
    public bool ShowVideoAssets => _assetFilter != "images" && GeneratedVideos.Count > 0;
    public bool HasVisibleAssets => ShowImageAssets || ShowVideoAssets;
    public bool IsAllAssetsSelected => _assetFilter == "all";
    public bool IsImageAssetsSelected => _assetFilter == "images";
    public bool IsVideoAssetsSelected => _assetFilter == "videos";
    public bool IsHomeVisible => _currentPage == "home";
    public bool IsChatVisible => _currentPage == "chat";
    public bool IsAssetsVisible => _currentPage == "assets";
    public bool IsSettingsVisible => _currentPage == "settings";
    public bool IsHomeActive => _currentPage == "home";
    public bool IsGenerationActive => _currentPage == "chat";
    public bool IsAssetsActive => _currentPage == "assets";
    public bool IsSettingsActive => _currentPage == "settings";

    public async Task InitializeAsync()
    {
        var state = await _store.LoadAsync();
        Settings = state.Settings;
        if (string.IsNullOrWhiteSpace(Settings.ApiBaseUrl))
        {
            Settings.ApiBaseUrl = AppSettings.LocalApiBaseUrl;
        }
        User = state.User;
        foreach (var session in state.Sessions.OrderByDescending(session => session.UpdatedAt))
        {
            foreach (var interruptedMessage in session.Messages.Where(message => message.IsGenerating))
            {
                interruptedMessage.IsGenerating = false;
                interruptedMessage.Text = "上次生成被中断，请重新发送。";
            }

            Sessions.Add(session);
        }

        OnPropertyChanged(nameof(HasSessions));
        NotifyGeneratedAssetsChanged();
    }

    public async Task AddImagesAsync(IEnumerable<string> paths)
    {
        ComposerNotice = string.Empty;
        var accepted = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".webp" };
        foreach (var path in paths.Where(File.Exists))
        {
            if (ComposerImages.Count >= 6)
            {
                ComposerNotice = "每次最多上传 6 张商品图。";
                break;
            }

            if (!accepted.Contains(Path.GetExtension(path)))
            {
                ComposerNotice = "支持 PNG、JPG 和 WebP 图片。";
                continue;
            }

            ComposerImages.Add(await _store.ImportImageAsync(path));
        }
    }

    private bool CanSend() => !string.IsNullOrWhiteSpace(Prompt) || ComposerImages.Count > 0;

    private void SelectCreationMode(object? parameter)
    {
        if (parameter is not CreationModeOption mode)
        {
            return;
        }

        foreach (var option in CreationModes)
        {
            option.IsSelected = option == mode;
        }

        SelectedCreationMode = mode;
        IsModeMenuOpen = false;
    }

    private void SelectSkill(object? parameter)
    {
        if (parameter is not SkillOption skill)
        {
            return;
        }

        foreach (var option in Skills)
        {
            option.IsSelected = option == skill;
        }
        NoSkill.IsSelected = skill == NoSkill;

        SelectedSkill = skill;
        IsSkillMenuOpen = false;
        ComposerNotice = skill == NoSkill
            ? "未选择技能，可直接与 Agent 对话"
            : $"已选择「{skill.Name}」";
    }

    private void SelectAssetFilter(object? parameter)
    {
        var filter = parameter as string;
        if (filter is not ("all" or "images" or "videos") || _assetFilter == filter)
        {
            return;
        }

        _assetFilter = filter;
        OnPropertyChanged(nameof(ShowImageAssets));
        OnPropertyChanged(nameof(ShowVideoAssets));
        OnPropertyChanged(nameof(HasVisibleAssets));
        OnPropertyChanged(nameof(IsAllAssetsSelected));
        OnPropertyChanged(nameof(IsImageAssetsSelected));
        OnPropertyChanged(nameof(IsVideoAssetsSelected));
    }

    private void RemoveComposerImage(object? parameter)
    {
        if (parameter is ImageAsset image)
        {
            ComposerImages.Remove(image);
        }
    }

    private async Task SendAsync()
    {
        ComposerNotice = string.Empty;
        var text = Prompt.Trim();
        var images = ComposerImages.ToList();
        var salesRegion = ValueOrDefault(SalesRegion, "美国（United States）");
        var language = ValueOrDefault(Language, "英语（English）");
        var platform = ValueOrDefault(Platform, "Amazon");
        var aPlusType = ShowAPlusSettings ? APlusType : string.Empty;
        var generateMobileAPlus = ShowMobileAPlusOption && GenerateMobileAPlus;
        var creationMode = SelectedCreationMode;
        SalesRegion = salesRegion;
        Language = language;
        Platform = platform;

        if (CurrentSession is null || _currentPage != "chat")
        {
            CurrentSession = new ConversationSession
            {
                Title = CreateSessionTitle(text),
                CreationModeId = creationMode.Id,
                SkillId = SelectedSkill.Id,
                SalesRegion = salesRegion,
                Language = language,
                Platform = platform,
                APlusType = aPlusType,
                GenerateMobileAPlus = generateMobileAPlus,
                GenerationCount = GenerationCount
            };
            Sessions.Insert(0, CurrentSession);
            OnPropertyChanged(nameof(HasSessions));
        }

        var session = CurrentSession;
        var userMessage = new ChatMessage
        {
            Role = "user",
            Text = string.IsNullOrWhiteSpace(text)
                ? string.IsNullOrWhiteSpace(SelectedSkill.Id)
                    ? "请分析这些商品图并给出电商视觉建议。"
                    : $"请使用{SelectedSkill.Name}处理这些商品图。"
                : text,
            ContextSummary = CreateContextSummary(
                creationMode.Name,
                salesRegion,
                language,
                platform,
                aPlusType,
                generateMobileAPlus,
                GenerationCount),
            Images = new ObservableCollection<ImageAsset>(images)
        };
        session.Messages.Add(userMessage);
        session.SkillId = SelectedSkill.Id;
        session.CreationModeId = creationMode.Id;
        session.SalesRegion = salesRegion;
        session.Language = language;
        session.Platform = platform;
        session.APlusType = aPlusType;
        session.GenerateMobileAPlus = generateMobileAPlus;
        session.GenerationCount = GenerationCount;
        session.UpdatedAt = DateTime.Now;

        var assistantMessage = new ChatMessage
        {
            Role = "assistant",
            Text = "正在理解商品与生成目标...",
            IsGenerating = true
        };
        session.Messages.Add(assistantMessage);

        Prompt = string.Empty;
        ComposerImages.Clear();
        SetPage("chat");
        RequestScrollToEnd?.Invoke(this, EventArgs.Empty);

        try
        {
            await PersistAsync();
        }
        catch (Exception exception)
        {
            ComposerNotice = $"对话暂时无法保存：{exception.Message}";
        }

        try
        {
            var result = await _generationService.GenerateAsync(
                SelectedSkill,
                text,
                images,
                salesRegion,
                language,
                platform,
                aPlusType,
                generateMobileAPlus,
                GenerationCount,
                session.Id,
                creationMode.Id,
                Settings);
            assistantMessage.Text = result.Message;
            assistantMessage.ContextSummary = result.PlanSummary;
            foreach (var image in result.Images)
            {
                assistantMessage.Images.Add(image);
            }

            foreach (var video in result.Videos)
            {
                assistantMessage.Videos.Add(video);
            }
        }
        catch (Exception exception)
        {
            assistantMessage.Text = $"生成失败：{exception.Message}";
        }
        finally
        {
            assistantMessage.IsGenerating = false;
            session.UpdatedAt = DateTime.Now;
            session.RefreshSummary();
            MoveSessionToTop(session);
            NotifyGeneratedAssetsChanged();
            try
            {
                await PersistAsync();
            }
            catch (Exception exception)
            {
                ComposerNotice = $"生成已完成，但历史记录保存失败：{exception.Message}";
            }

            RequestScrollToEnd?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OpenSession(object? parameter)
    {
        if (parameter is not ConversationSession session)
        {
            return;
        }

        CurrentSession = session;
        var creationMode = CreationModes.FirstOrDefault(option => option.Id == session.CreationModeId) ?? CreationModes[0];
        SelectCreationMode(creationMode);
        var skill = string.IsNullOrWhiteSpace(session.SkillId)
            ? NoSkill
            : Skills.FirstOrDefault(option => option.Id == session.SkillId) ?? NoSkill;
        SelectSkill(skill);
        GenerationCount = session.GenerationCount;
        if (!string.IsNullOrWhiteSpace(session.SalesRegion))
        {
            SalesRegion = session.SalesRegion;
            Language = string.IsNullOrWhiteSpace(session.Language) ? Language : session.Language;
            Platform = string.IsNullOrWhiteSpace(session.Platform) ? Platform : session.Platform;
            if (!string.IsNullOrWhiteSpace(session.APlusType))
            {
                APlusType = session.APlusType;
                GenerateMobileAPlus = session.GenerateMobileAPlus;
            }
        }
        ComposerNotice = string.Empty;
        SetPage("chat");
        RequestScrollToEnd?.Invoke(this, EventArgs.Empty);
    }

    private void GoHome()
    {
        CurrentSession = null;
        Prompt = string.Empty;
        ComposerImages.Clear();
        ComposerNotice = string.Empty;
        SetPage("home");
    }

    private void ShowGeneration()
    {
        if (CurrentSession is not null)
        {
            SetPage("chat");
            RequestScrollToEnd?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (Sessions.FirstOrDefault() is { } session)
        {
            OpenSession(session);
            return;
        }

        ComposerNotice = string.Empty;
        SetPage("chat");
    }

    private void SetPage(string page)
    {
        _currentPage = page;
        IsAccountMenuOpen = false;
        IsModeMenuOpen = false;
        IsBrandGeneMenuOpen = false;
        IsSkillMenuOpen = false;
        OnPropertyChanged(nameof(IsHomeVisible));
        OnPropertyChanged(nameof(IsChatVisible));
        OnPropertyChanged(nameof(IsAssetsVisible));
        OnPropertyChanged(nameof(IsSettingsVisible));
        OnPropertyChanged(nameof(IsHomeActive));
        OnPropertyChanged(nameof(IsGenerationActive));
        OnPropertyChanged(nameof(IsAssetsActive));
        OnPropertyChanged(nameof(IsSettingsActive));
    }

    private async Task SaveSettingsAsync()
    {
        try
        {
            Settings.ApiBaseUrl = Settings.ApiBaseUrl.Trim();
            if (!string.IsNullOrWhiteSpace(Settings.OpenAiApiKey))
            {
                var apiKey = Settings.OpenAiApiKey.Trim();
                PlatformServices.StoreApiKey(apiKey);
                Settings.OpenAiApiKey = string.Empty;
            }

            _store.ApplyLaunchAtStartup(Settings.LaunchAtStartup);
            await PersistAsync();
            var serviceStarted = App.EnsureLocalApiStarted();
            SettingsNotice = serviceStarted
                ? "设置已保存，本地生成服务已启动。"
                : "设置已保存。输入 API Key 后即可启动本地生成服务。";
            OnPropertyChanged(nameof(ServiceStatus));
            OnPropertyChanged(nameof(ApiKeyStatus));
        }
        catch (Exception exception)
        {
            SettingsNotice = $"保存失败：{exception.Message}";
        }
    }

    private async Task LogoutAsync()
    {
        User.DisplayName = "未登录";
        User.Email = "登录后同步积分与余额";
        User.Credits = 0;
        User.Balance = 0;
        User.IsSignedIn = false;
        IsAccountMenuOpen = false;
        try
        {
            await PersistAsync();
        }
        catch (Exception exception)
        {
            ComposerNotice = $"退出状态保存失败：{exception.Message}";
        }
    }

    private void OpenPreview(object? parameter)
    {
        if (parameter is not ImageAsset image)
        {
            return;
        }

        _previewSession = Sessions.FirstOrDefault(session =>
            session.Messages.Any(message => message.Images.Any(item => SameImage(item, image))));
        var sourceMessage = _previewSession?.Messages.FirstOrDefault(message =>
            message.Images.Any(item => SameImage(item, image)));
        _previewUserMessage = null;
        if (_previewSession is not null && sourceMessage is not null)
        {
            var sourceIndex = _previewSession.Messages.IndexOf(sourceMessage);
            _previewUserMessage = _previewSession.Messages
                .Take(sourceIndex)
                .LastOrDefault(message => message.IsUser);
        }

        _previewImages = image.IsGenerated
            ? _previewSession?.Messages
                .SelectMany(message => message.Images)
                .Where(item => item.IsGenerated)
                .ToList() ?? []
            : [image];
        if (_previewImages.Count == 0)
        {
            _previewImages = [image];
        }

        _previewIndex = Math.Max(0, _previewImages.FindIndex(item => SameImage(item, image)));
        PreviewImage = _previewImages[_previewIndex];
        PreviewPrompt = _previewUserMessage?.Text ?? "生成结果";
        PreviewEditPrompt = PreviewPrompt;
        IsPreviewEditOpen = false;
        NotifyPreviewMetadataChanged();
        IsPreviewOpen = true;
        RegeneratePreviewCommand.RaiseCanExecuteChanged();
    }

    private static void OpenVideo(object? parameter)
    {
        if (parameter is not VideoAsset video || !File.Exists(video.Path))
        {
            return;
        }

        Process.Start(new ProcessStartInfo(video.Path) { UseShellExecute = true });
    }

    private void MovePreview(int offset)
    {
        if (_previewImages.Count == 0)
        {
            return;
        }

        _previewIndex = (_previewIndex + offset + _previewImages.Count) % _previewImages.Count;
        PreviewImage = _previewImages[_previewIndex];
        OnPropertyChanged(nameof(PreviewCounter));
    }

    private void ClosePreview()
    {
        IsPreviewOpen = false;
        IsPreviewEditOpen = false;
        PreviewImage = null;
        _previewImages = [];
        _previewSession = null;
        _previewUserMessage = null;
        PreviewPrompt = string.Empty;
        PreviewEditPrompt = string.Empty;
        NotifyPreviewMetadataChanged();
        RegeneratePreviewCommand.RaiseCanExecuteChanged();
    }

    private async Task RegeneratePreviewAsync()
    {
        var prompt = _previewUserMessage?.Text ?? PreviewPrompt;
        await StartPreviewGenerationAsync(prompt);
    }

    private async Task SubmitPreviewEditAsync()
    {
        var prompt = PreviewEditPrompt.Trim();
        if (string.IsNullOrWhiteSpace(prompt))
        {
            return;
        }

        await StartPreviewGenerationAsync(prompt);
    }

    private async Task StartPreviewGenerationAsync(string prompt)
    {
        var session = _previewSession;
        var inputImages = _previewUserMessage?.Images.Where(image => File.Exists(image.Path)).ToList() ?? [];
        var creationModeId = session?.CreationModeId;
        var skillId = session?.SkillId;
        var salesRegion = session?.SalesRegion;
        var language = session?.Language;
        var platform = session?.Platform;
        var aPlusType = session?.APlusType;
        var generateMobileAPlus = session?.GenerateMobileAPlus ?? false;
        var generationCount = session?.GenerationCount;

        ClosePreview();
        if (session is not null)
        {
            CurrentSession = session;
        }

        SelectCreationMode(CreationModes.FirstOrDefault(option => option.Id == creationModeId) ?? SelectedCreationMode);
        SelectSkill(session is null
            ? SelectedSkill
            : string.IsNullOrWhiteSpace(skillId)
                ? NoSkill
                : Skills.FirstOrDefault(option => option.Id == skillId) ?? NoSkill);
        GenerationCount = generationCount ?? GenerationCount;
        SalesRegion = ValueOrDefault(salesRegion ?? string.Empty, SalesRegion);
        Language = ValueOrDefault(language ?? string.Empty, Language);
        Platform = ValueOrDefault(platform ?? string.Empty, Platform);
        if (!string.IsNullOrWhiteSpace(aPlusType))
        {
            APlusType = aPlusType;
            GenerateMobileAPlus = generateMobileAPlus;
        }

        Prompt = prompt;
        ComposerImages.Clear();
        foreach (var inputImage in inputImages.Take(6))
        {
            ComposerImages.Add(inputImage);
        }

        SetPage("chat");
        await SendAsync();
    }

    private void NotifyGeneratedAssetsChanged()
    {
        OnPropertyChanged(nameof(GeneratedAssets));
        OnPropertyChanged(nameof(GeneratedVideos));
        OnPropertyChanged(nameof(HasGeneratedAssets));
        OnPropertyChanged(nameof(ShowImageAssets));
        OnPropertyChanged(nameof(ShowVideoAssets));
        OnPropertyChanged(nameof(HasVisibleAssets));
    }

    private void NotifyPreviewMetadataChanged()
    {
        OnPropertyChanged(nameof(PreviewModeName));
        OnPropertyChanged(nameof(PreviewSkillName));
        OnPropertyChanged(nameof(PreviewDetails));
    }

    private static bool SameImage(ImageAsset left, ImageAsset right) =>
        string.Equals(left.Path, right.Path, StringComparison.OrdinalIgnoreCase)
        && string.Equals(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);

    private async Task PersistAsync()
    {
        await _store.SaveAsync(new PersistedState
        {
            Sessions = Sessions.ToList(),
            Settings = Settings,
            User = User
        });
    }

    private string CreateSessionTitle(string prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt))
        {
            return $"{(string.IsNullOrWhiteSpace(SelectedSkill.Id) ? "Agent 对话" : SelectedSkill.Name)} {DateTime.Now:MM-dd HH:mm}";
        }

        return prompt.Length <= 20 ? prompt : prompt[..20] + "...";
    }

    private void MoveSessionToTop(ConversationSession session)
    {
        var index = Sessions.IndexOf(session);
        if (index > 0)
        {
            Sessions.Move(index, 0);
        }
    }

    private static string ValueOrDefault(string value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    private static string CreateContextSummary(
        string creationMode,
        string salesRegion,
        string language,
        string platform,
        string aPlusType,
        bool generateMobileAPlus,
        int generationCount)
    {
        var context = $"{creationMode}  ·  销售地区：{salesRegion}  ·  语言：{language}  ·  平台：{platform}  ·  生成 {generationCount} 张";
        return string.IsNullOrWhiteSpace(aPlusType)
            ? context
            : $"{context}  ·  {aPlusType}{(generateMobileAPlus ? "  ·  生成对应手机 A+" : string.Empty)}";
    }

    private static readonly IReadOnlyDictionary<string, string> RecommendedLanguages =
        new Dictionary<string, string>
        {
            ["美国（United States）"] = "英语（English）",
            ["英国（United Kingdom）"] = "英语（English）",
            ["加拿大（Canada）"] = "英语（English）",
            ["澳大利亚（Australia）"] = "英语（English）",
            ["德国（Germany）"] = "德语（German）",
            ["法国（France）"] = "法语（French）",
            ["意大利（Italy）"] = "意大利语（Italian）",
            ["西班牙（Spain）"] = "西班牙语（Spanish）",
            ["荷兰（Netherlands）"] = "荷兰语（Dutch）",
            ["波兰（Poland）"] = "波兰语（Polish）",
            ["瑞典（Sweden）"] = "瑞典语（Swedish）",
            ["日本（Japan）"] = "日语（Japanese）",
            ["韩国（South Korea）"] = "韩语（Korean）",
            ["印度（India）"] = "英语（English）",
            ["新加坡（Singapore）"] = "英语（English）",
            ["泰国（Thailand）"] = "泰语（Thai）",
            ["越南（Vietnam）"] = "越南语（Vietnamese）",
            ["马来西亚（Malaysia）"] = "马来语（Malay）",
            ["印度尼西亚（Indonesia）"] = "印度尼西亚语（Indonesian）",
            ["菲律宾（Philippines）"] = "菲律宾语（Filipino）",
            ["巴西（Brazil）"] = "葡萄牙语（Portuguese）",
            ["墨西哥（Mexico）"] = "西班牙语（Spanish）",
            ["智利（Chile）"] = "西班牙语（Spanish）",
            ["阿联酋（United Arab Emirates）"] = "阿拉伯语（Arabic）",
            ["沙特阿拉伯（Saudi Arabia）"] = "阿拉伯语（Arabic）",
            ["中国（China）"] = "中文（Chinese）",
            ["俄罗斯（Russia）"] = "俄语（Russian）",
            ["欧洲（Europe）"] = "英语（English）",
            ["拉丁美洲（Latin America）"] = "西班牙语（Spanish）",
            ["中东海湾（GCC）"] = "阿拉伯语（Arabic）"
        };
}
