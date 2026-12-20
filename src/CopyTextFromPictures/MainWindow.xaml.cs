using Microsoft.UI;
using Microsoft.UI.Windowing;
using Windows.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Diagnostics;
using Windows.ApplicationModel.DataTransfer;
using Windows.Media.Ocr;
using Windows.Storage;
using WinRT.Interop;

namespace CopyTextFromPictures;

public sealed partial class MainWindow : Window
{
    private const string OcrLanguageSettingKey = "OcrLanguage";
    private readonly GlobalHotkeyService _hotkeyService;
    private readonly List<(string DisplayName, string LanguageTag)> _availableLanguages = new();
    private bool _captureInProgress;
    private string _selectedLanguageTag = string.Empty;
    private string _lastRecognizedText = string.Empty;
    private string _availableLanguagesSummary = "Installed OCR languages could not be listed.";

    public MainWindow()
    {
        InitializeComponent();
        Title = "Copy Text from Pictures";

        var windowHandle = WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(windowHandle);
        AppWindow.GetFromWindowId(windowId).Resize(new SizeInt32(680, 720));

        LoadAvailableLanguages();
        LoadSavedLanguage();

        _hotkeyService = new GlobalHotkeyService();
        _hotkeyService.HotkeyPressed += OnHotkeyPressed;

        Closed += (_, _) => _hotkeyService.Dispose();
    }

    private void LoadAvailableLanguages()
    {
        _availableLanguages.Clear();

        try
        {
            _availableLanguages.AddRange(
                OcrEngine.AvailableRecognizerLanguages
                    .OrderBy(language => language.DisplayName)
                    .Select(language => (language.DisplayName, language.LanguageTag)));

            _availableLanguagesSummary = _availableLanguages.Count == 0
                ? "No OCR language packs were found. Add a language in Windows Settings, then reopen this app."
                : $"Installed OCR languages: {string.Join(", ", _availableLanguages.Select(language => language.LanguageTag))}";
        }
        catch (Exception ex)
        {
            _availableLanguagesSummary = $"Could not list Windows OCR languages: {ex.Message}";
        }
    }

    private void LoadSavedLanguage()
    {
        try
        {
            if (ApplicationData.Current.LocalSettings.Values.TryGetValue(OcrLanguageSettingKey, out var savedValue))
                _selectedLanguageTag = savedValue?.ToString() ?? string.Empty;
        }
        catch
        {
            _selectedLanguageTag = string.Empty;
        }

        if (_selectedLanguageTag.Length > 0 &&
            !_availableLanguages.Any(language => language.LanguageTag.Equals(_selectedLanguageTag, StringComparison.OrdinalIgnoreCase)))
        {
            _selectedLanguageTag = string.Empty;
        }
    }

    private void OnHotkeyPressed()
    {
        DispatcherQueue.TryEnqueue(async () => await StartCaptureAsync());
    }

    private async void CaptureButton_Click(object sender, RoutedEventArgs e)
    {
        await StartCaptureAsync();
    }

    private async void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        var settingsContent = new StackPanel
        {
            Spacing = 10,
            MinWidth = 360
        };

        settingsContent.Children.Add(new TextBlock
        {
            Text = "Text recognition",
            FontSize = 15,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });

        settingsContent.Children.Add(new TextBlock
        {
            Text = "Choose which installed Windows OCR language to use. Automatic follows your preferred Windows languages.",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13,
            Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(ColorHelper.FromArgb(255, 100, 116, 139))
        });

        var languageComboBox = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MinWidth = 320
        };

        languageComboBox.Items.Add(new ComboBoxItem
        {
            Content = "Automatic (Windows preferred languages)",
            Tag = string.Empty
        });

        foreach (var language in _availableLanguages)
        {
            languageComboBox.Items.Add(new ComboBoxItem
            {
                Content = $"{language.DisplayName} ({language.LanguageTag})",
                Tag = language.LanguageTag
            });
        }

        var selectedIndex = 0;
        for (var index = 0; index < languageComboBox.Items.Count; index++)
        {
            if (languageComboBox.Items[index] is ComboBoxItem item &&
                string.Equals(item.Tag?.ToString(), _selectedLanguageTag, StringComparison.OrdinalIgnoreCase))
            {
                selectedIndex = index;
                break;
            }
        }

        languageComboBox.SelectedIndex = selectedIndex;
        languageComboBox.SelectionChanged += (_, _) =>
        {
            _selectedLanguageTag = (languageComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? string.Empty;
            try
            {
                ApplicationData.Current.LocalSettings.Values[OcrLanguageSettingKey] = _selectedLanguageTag;
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Could not save OCR language setting: {ex.Message}";
            }
        };

        settingsContent.Children.Add(languageComboBox);
        settingsContent.Children.Add(new TextBlock
        {
            Text = _availableLanguagesSummary,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(ColorHelper.FromArgb(255, 113, 128, 150))
        });

        var languageSettingsButton = new Button
        {
            Content = "Open Windows language settings",
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(12, 8, 12, 8)
        };
        languageSettingsButton.Click += (_, _) => OpenLanguageSettings();
        settingsContent.Children.Add(languageSettingsButton);

        settingsContent.Children.Add(new Border
        {
            Height = 1,
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(ColorHelper.FromArgb(255, 226, 232, 240)),
            Margin = new Thickness(0, 8, 0, 4)
        });

        settingsContent.Children.Add(new TextBlock
        {
            Text = "Keyboard shortcut",
            FontSize = 15,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });

        settingsContent.Children.Add(new TextBlock
        {
            Text = _hotkeyService.IsRegistered
                ? "Ctrl + Shift + X is active. You can start a capture from any app."
                : "Ctrl + Shift + X could not be registered because another app may be using it. The New capture button remains available.",
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(ColorHelper.FromArgb(255, 100, 116, 139))
        });

        settingsContent.Children.Add(new TextBlock
        {
            Text = "Privacy",
            FontSize = 15,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Margin = new Thickness(0, 8, 0, 0)
        });

        settingsContent.Children.Add(new TextBlock
        {
            Text = "Screen captures and OCR processing stay on this PC. Nothing is uploaded.",
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(ColorHelper.FromArgb(255, 100, 116, 139))
        });

        settingsContent.Children.Add(new Border
        {
            Height = 1,
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(ColorHelper.FromArgb(255, 226, 232, 240)),
            Margin = new Thickness(0, 8, 0, 4)
        });

        settingsContent.Children.Add(new TextBlock
        {
            Text = "Uninstall",
            FontSize = 15,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });

        settingsContent.Children.Add(new TextBlock
        {
            Text = "Remove Copy Text from Pictures from this PC using Windows Installed apps.",
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(ColorHelper.FromArgb(255, 100, 116, 139))
        });

        var uninstallButton = new Button
        {
            Content = "Open Windows installed apps",
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(12, 8, 12, 8)
        };
        uninstallButton.Click += (_, _) => OpenInstalledAppsSettings();
        settingsContent.Children.Add(uninstallButton);

        var dialog = new ContentDialog
        {
            Title = "Settings",
            Content = settingsContent,
            CloseButtonText = "Done",
            DefaultButton = ContentDialogButton.None,
            XamlRoot = RootGrid.XamlRoot
        };

        await dialog.ShowAsync();
    }

    private void OpenInstalledAppsSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:appsfeatures")
            {
                UseShellExecute = true
            });
            StatusText.Text = "Find Copy Text from Pictures in Installed apps, then choose Uninstall.";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Could not open Windows Installed apps: {ex.Message}";
        }
    }

    private void OpenLanguageSettings()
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
            var recognizedText = await OcrService.RecognizePngAsync(png, _selectedLanguageTag);

            if (string.IsNullOrWhiteSpace(recognizedText))
            {
                StatusText.Text = "No readable text was detected. Try a tighter selection with larger, sharper text.";
                return;
            }

            _lastRecognizedText = recognizedText;
            var dataPackage = new DataPackage();
            dataPackage.SetText(recognizedText);
            Clipboard.SetContent(dataPackage);
            Clipboard.Flush();

            PreviewText.Text = recognizedText;
            CopyTextButton.IsEnabled = true;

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

    private void CopyTextButton_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_lastRecognizedText))
            return;

        var dataPackage = new DataPackage();
        dataPackage.SetText(_lastRecognizedText);
        Clipboard.SetContent(dataPackage);
        Clipboard.Flush();
        StatusText.Text = "Text copied to the clipboard again.";
    }
}
