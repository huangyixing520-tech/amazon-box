using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Win32;

namespace Shopick;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        _viewModel.RequestScrollToEnd += (_, _) =>
            Dispatcher.BeginInvoke(() => MessagesScrollViewer.ScrollToEnd());
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            return;
        }

        var handle = new WindowInteropHelper(this).Handle;
        var darkMode = 0;
        var roundedCorners = 2;
        DwmSetWindowAttribute(handle, 20, ref darkMode, sizeof(int));
        DwmSetWindowAttribute(handle, 33, ref roundedCorners, sizeof(int));
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel.InitializeAsync();
        }
        catch (Exception exception)
        {
            _viewModel.ComposerNotice = $"本地数据加载失败：{exception.Message}";
        }
    }

    private async void AddImages_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择商品图片（最多 6 张）",
            Filter = "图片文件|*.png;*.jpg;*.jpeg;*.webp",
            Multiselect = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            await _viewModel.AddImagesAsync(dialog.FileNames);
        }
    }

    private void Composer_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Composer_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            await _viewModel.AddImagesAsync(files);
        }
    }

    private void PromptTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            return;
        }

        if (_viewModel.SendCommand.CanExecute(null))
        {
            _viewModel.SendCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void ApiKeyPasswordBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (sender is PasswordBox passwordBox)
        {
            _viewModel.Settings.OpenAiApiKey = passwordBox.Password;
        }
    }

    private void DownloadPreview_Click(object sender, RoutedEventArgs e)
    {
        var image = _viewModel.PreviewImage;
        if (image is null || !File.Exists(image.Path))
        {
            MessageBox.Show(this, "当前结果文件不存在。", "无法下载", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var extension = Path.GetExtension(image.Path);
        var dialog = new SaveFileDialog
        {
            Title = "保存生成结果",
            FileName = string.IsNullOrWhiteSpace(image.Name) ? $"Shopick-result{extension}" : image.Name,
            DefaultExt = extension,
            Filter = "图片文件|*.png;*.jpg;*.jpeg;*.webp|所有文件|*.*",
            AddExtension = true,
            OverwritePrompt = true
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        File.Copy(image.Path, dialog.FileName, true);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
