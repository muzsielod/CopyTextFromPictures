using Microsoft.UI;
using Microsoft.UI.Windowing;
using Windows.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Diagnostics;
using Windows.ApplicationModel.DataTransfer;
using Windows.Media.Ocr;
using WinRT.Interop;

namespace CopyTextFromPictures;

public sealed partial class MainWindow : Window
{
    private readonly GlobalHotkeyService _hotkeyService;
    private bool _captureInProgress;

    public MainWindow()
    {
        InitializeComponent();
        Title = "Copy Text from Pictures";

        var windowHandle = WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(windowHandle);
        AppWindow.GetFromWindowId(windowId).Resize(new SizeInt32(760, 760));

        InitializeLanguageChoices();

        _hotkeyService = new GlobalHotkeyService();
        _hotkeyService.HotkeyPressed += OnHotkeyPressed;
        HotkeyStatusText.Text = _hotkeyService.IsRegistered
            ? "Global shortcut is active: Ctrl + Shift + X"
            : "Could not register Ctrl + Shift + X (another app may use it). Use the button below.";
        if (!_hotkeyService.IsRegistered)
            HotkeyStatusText.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Orange);

        Closed += (_, _) => _hotkeyService.Dispose();
    }

    private void InitializeLanguageChoices()
    {
        LanguageComboBox.Items.Clear();
        LanguageComboBox.Items.Add(new ComboBoxItem
        {
            Content = "Automatic (Windows preferred languages)",
            Tag = string.Empty
        });

        try
        {
            var installed = OcrEngine.AvailableRecognizerLanguages
                .OrderBy(language => language.DisplayName)
                .ToArray();

            foreach (var language in installed)
            {
                LanguageComboBox.Items.Add(new ComboBoxItem
                {
                    Content = $"{language.DisplayName} ({language.LanguageTag})",
                    Tag = language.LanguageTag
                });
            }

            AvailableLanguagesText.Text = installed.Length == 0
                ? "No OCR language packs were found. Add a language in Windows Settings, then reopen this app."
                : $"Installed OCR languages: {string.Join(", ", installed.Select(language => language.LanguageTag))}";
        }
        catch (Exception ex)
        {
            AvailableLanguagesText.Text = $"Could not list Windows OCR languages: {ex.Message}";
        }

        LanguageComboBox.SelectedIndex = 0;
    }

    private void OnHotkeyPressed()
    {
        DispatcherQueue.TryEnqueue(async () => await StartCaptureAsync());
    }

    private async void CaptureButton_Click(object sender, RoutedEventArgs e)
    {
        await StartCaptureAsync();
    }

    private async Task StartCaptureAsync()
    {
        if (_captureInProgress)
            return;

        _captureInProgress = true;
        CaptureButton.IsEnabled = false;

        try
        {
            StatusText.Text = "Select a screen region. Press Esc to cancel.";
            var selectedRegion = await RegionSelectionOverlay.SelectAsync();

            if (selectedRegion is null)
            {
                StatusText.Text = "Capture cancelled.";
                return;
            }

            StatusText.Text = "Reading text…";
            var png = ScreenCaptureService.CapturePng(selectedRegion.Value);
            var languageTag = (LanguageComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            var recognizedText = await OcrService.RecognizePngAsync(png, languageTag);

            if (string.IsNullOrWhiteSpace(recognizedText))
            {
                StatusText.Text = "No readable text was detected. Try a tighter selection with larger, sharper text.";
                return;
            }

            var dataPackage = new DataPackage();
            dataPackage.SetText(recognizedText);
            Clipboard.SetContent(dataPackage);
            Clipboard.Flush();

            PreviewText.Text = recognizedText;
            var wordCount = recognizedText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
            StatusText.Text = $"Copied {wordCount:N0} words to the clipboard.";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Could not extract text: {ex.Message}";
        }
        finally
        {
            _captureInProgress = false;
            CaptureButton.IsEnabled = true;
        }
    }

    private void OpenLanguageSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:regionlanguage")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Could not open Windows Settings: {ex.Message}";
        }
    }
}
