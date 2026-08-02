using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace Shopick;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
        Opened += async (_, _) => await _viewModel.InitializeAsync();
        _viewModel.RequestScrollToEnd += (_, _) => MessagesScrollViewer.ScrollToEnd();
    }

    private async void AddImages_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择商品图片",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("图片")
                {
                    Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp"]
                }
            ]
        });
        await _viewModel.AddImagesAsync(files.Select(file => file.Path.LocalPath));
    }

    private void Prompt_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            return;
        }

        if (_viewModel.SendCommand.CanExecute(null))
        {
            _viewModel.SendCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void ApiKey_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (sender is TextBox textBox)
        {
            _viewModel.Settings.OpenAiApiKey = textBox.Text ?? string.Empty;
        }
    }

    private async void DownloadPreview_Click(object? sender, RoutedEventArgs e)
    {
        var image = _viewModel.PreviewImage;
        if (image is null || !File.Exists(image.Path))
        {
            return;
        }

        var target = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "保存生成结果",
            SuggestedFileName = image.Name
        });
        if (target is not null)
        {
            File.Copy(image.Path, target.Path.LocalPath, true);
        }
    }
}
