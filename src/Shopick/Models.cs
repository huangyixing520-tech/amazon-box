using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Windows.Input;

namespace Shopick;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null) : ICommand
{
    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => canExecute?.Invoke(parameter) ?? true;

    public void Execute(object? parameter) => execute(parameter);

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public sealed class AsyncRelayCommand(Func<Task> execute, Func<bool>? canExecute = null) : ICommand
{
    private bool _isExecuting;

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => !_isExecuting && (canExecute?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        _isExecuting = true;
        RaiseCanExecuteChanged();
        try
        {
            await execute();
        }
        finally
        {
            _isExecuting = false;
            RaiseCanExecuteChanged();
        }
    }

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public sealed class SkillOption : ObservableObject
{
    private bool _isSelected;

    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Hint { get; set; } = string.Empty;
    public string Glyph { get; set; } = string.Empty;

    [JsonIgnore]
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    [JsonIgnore]
    public bool IsVideo => Id.StartsWith("video-", StringComparison.Ordinal);
}

public sealed class CreationModeOption : ObservableObject
{
    private bool _isSelected;

    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Glyph { get; set; } = string.Empty;

    [JsonIgnore]
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed class ImageAsset
{
    public string Path { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool IsGenerated { get; set; }
}

public sealed class VideoAsset
{
    public string Path { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public sealed class ChatMessage : ObservableObject
{
    private string _text = string.Empty;
    private string _contextSummary = string.Empty;
    private bool _isGenerating;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Role { get; set; } = "assistant";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public ObservableCollection<ImageAsset> Images { get; set; } = [];
    public ObservableCollection<VideoAsset> Videos { get; set; } = [];

    public string Text
    {
        get => _text;
        set => SetProperty(ref _text, value);
    }

    public string ContextSummary
    {
        get => _contextSummary;
        set
        {
            if (SetProperty(ref _contextSummary, value))
            {
                OnPropertyChanged(nameof(HasContextSummary));
            }
        }
    }

    public bool IsGenerating
    {
        get => _isGenerating;
        set
        {
            if (SetProperty(ref _isGenerating, value))
            {
                OnPropertyChanged(nameof(StatusText));
            }
        }
    }

    [JsonIgnore]
    public bool IsUser => Role == "user";

    [JsonIgnore]
    public bool IsAssistant => !IsUser;

    [JsonIgnore]
    public bool HasContextSummary => !string.IsNullOrWhiteSpace(ContextSummary);

    [JsonIgnore]
    public string StatusText => IsGenerating ? "生成中" : "已完成";
}

public sealed class ConversationSession : ObservableObject
{
    private string _title = "新对话";
    private DateTime _updatedAt = DateTime.Now;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string SkillId { get; set; } = string.Empty;
    public string CreationModeId { get; set; } = "agent";
    public string SalesRegion { get; set; } = string.Empty;
    public string Language { get; set; } = string.Empty;
    public string Platform { get; set; } = string.Empty;
    public string APlusType { get; set; } = string.Empty;
    public bool GenerateMobileAPlus { get; set; }
    public int GenerationCount { get; set; } = 4;
    public ObservableCollection<ChatMessage> Messages { get; set; } = [];

    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value);
    }

    public DateTime UpdatedAt
    {
        get => _updatedAt;
        set
        {
            if (SetProperty(ref _updatedAt, value))
            {
                OnPropertyChanged(nameof(DisplayTime));
            }
        }
    }

    [JsonIgnore]
    public string DisplayTime => UpdatedAt.Date == DateTime.Today
        ? UpdatedAt.ToString("HH:mm")
        : UpdatedAt.ToString("M月d日");

    [JsonIgnore]
    public int ImageCount => Messages.SelectMany(message => message.Images).Count(image => image.IsGenerated);

    [JsonIgnore]
    public int VideoCount => Messages.Sum(message => message.Videos.Count);

    [JsonIgnore]
    public int AssetCount => ImageCount + VideoCount;

    public void RefreshSummary()
    {
        OnPropertyChanged(nameof(ImageCount));
        OnPropertyChanged(nameof(VideoCount));
        OnPropertyChanged(nameof(AssetCount));
        OnPropertyChanged(nameof(DisplayTime));
    }
}

public sealed class AppSettings : ObservableObject
{
    public const string LocalApiBaseUrl = "http://127.0.0.1:5080";

    private string _apiBaseUrl = LocalApiBaseUrl;
    private string _openAiApiKey = string.Empty;
    private bool _launchAtStartup;

    public string ApiBaseUrl
    {
        get => _apiBaseUrl;
        set => SetProperty(ref _apiBaseUrl, value);
    }

    [JsonIgnore]
    public string OpenAiApiKey
    {
        get => _openAiApiKey;
        set => SetProperty(ref _openAiApiKey, value);
    }

    public bool LaunchAtStartup
    {
        get => _launchAtStartup;
        set => SetProperty(ref _launchAtStartup, value);
    }
}

public sealed class UserProfile : ObservableObject
{
    private string _displayName = "林默";
    private string _email = "lin***@shopick.ai";
    private int _credits = 1280;
    private decimal _balance = 42.60m;
    private bool _isSignedIn = true;

    public string DisplayName
    {
        get => _displayName;
        set
        {
            if (SetProperty(ref _displayName, value))
            {
                OnPropertyChanged(nameof(AvatarText));
            }
        }
    }

    public string Email
    {
        get => _email;
        set => SetProperty(ref _email, value);
    }

    public int Credits
    {
        get => _credits;
        set => SetProperty(ref _credits, value);
    }

    public decimal Balance
    {
        get => _balance;
        set
        {
            if (SetProperty(ref _balance, value))
            {
                OnPropertyChanged(nameof(BalanceText));
            }
        }
    }

    public bool IsSignedIn
    {
        get => _isSignedIn;
        set => SetProperty(ref _isSignedIn, value);
    }

    [JsonIgnore]
    public string AvatarText => string.IsNullOrWhiteSpace(DisplayName) ? "访" : DisplayName[..1];

    [JsonIgnore]
    public string BalanceText => $"¥{Balance:F2}";
}

public sealed class PersistedState
{
    public List<ConversationSession> Sessions { get; set; } = [];
    public AppSettings Settings { get; set; } = new();
    public UserProfile User { get; set; } = new();
}

public sealed record GenerationResult(
    string Message,
    string PlanSummary,
    IReadOnlyList<ImageAsset> Images,
    IReadOnlyList<VideoAsset> Videos);
