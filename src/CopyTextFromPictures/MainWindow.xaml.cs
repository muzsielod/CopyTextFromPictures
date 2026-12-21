using Microsoft.UI;
using Microsoft.UI.Windowing;
using Windows.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.Diagnostics;
using Windows.ApplicationModel.DataTransfer;
using Windows.Media.Ocr;
using Windows.Storage;
using WinRT.Interop;

namespace CopyTextFromPictures;

public sealed partial class MainWindow : Window
{
    private const string OcrLanguageSettingKey = "OcrLanguage";
    private const string ThemeSettingKey = "Theme";
    private readonly GlobalHotkeyService? _hotkeyService;
    private string _hotkeyInitializationError = string.Empty;
    private readonly IntPtr _windowHandle;
    private readonly List<(string DisplayName, string LanguageTag)> _availableLanguages = new();
    private bool _captureInProgress;
    private bool _isDarkTheme = true;
    private string _selectedLanguageTag = string.Empty;
    private string _lastRecognizedText = string.Empty;
    private string _availableLanguagesSummary = "Installed OCR languages could not be listed.";

    public MainWindow()
    {
        InitializeComponent();
        LoadSavedTheme();
        ApplyTheme();
        Title = "Copy Text from Pictures";

        _windowHandle = WindowNative.GetWindowHandle(this);
        var windowId = Win32Interop.GetWindowIdFromWindow(_windowHandle);

        // Window sizing is cosmetic. A platform-specific failure must not stop
        // the application from opening.
        try
        {
            AppWindow.GetFromWindowId(windowId).Resize(new SizeInt32(680, 720));
        }
        catch (Exception ex)
        {
            StartupDiagnostics.Write("Initial window resize failed.", ex);
        }

        LoadAvailableLanguages();
        LoadSavedLanguage();

        // Global shortcut registration is optional. The New capture button
        // must remain usable even when Windows refuses to create/register it.
        GlobalHotkeyService? hotkeyService = null;
        try
        {
            hotkeyService = new GlobalHotkeyService();
            hotkeyService.HotkeyPressed += OnHotkeyPressed;
        }
        catch (Exception ex)
        {
            _hotkeyInitializationError = ex.Message;
            StartupDiagnostics.Write("Global shortcut initialization failed.", ex);
        }

        _hotkeyService = hotkeyService;

        if (_hotkeyService?.IsRegistered != true)
        {
            StatusText.Text = _hotkeyService is null
                ? $"Ctrl + Shift + X could not be initialized: {_hotkeyInitializationError}. Use New capture instead."
                : $"Ctrl + Shift + X is unavailable (Windows error {_hotkeyService.RegistrationError}: {_hotkeyService.RegistrationErrorMessage}). Another application may already own this shortcut.";
        }

        Closed += (_, _) => _hotkeyService?.Dispose();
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

    private void LoadSavedTheme()
    {
        // Dark is the first-launch default. Honor a saved Light selection.
        try
        {
            if (ApplicationData.Current.LocalSettings.Values.TryGetValue(ThemeSettingKey, out var savedValue))
                _isDarkTheme = !string.Equals(savedValue?.ToString(), "Light", StringComparison.OrdinalIgnoreCase);
            else
                _isDarkTheme = true;
        }
        catch
        {
            _isDarkTheme = true;
        }
    }

    private void ApplyTheme()
    {
        // Do not resolve the root Grid background from its own XAML resources.
        // That lookup can occur before Grid.Resources has been loaded.
        RootGrid.Background = new SolidColorBrush(_isDarkTheme
            ? ColorHelper.FromArgb(255, 17, 21, 28)
            : ColorHelper.FromArgb(255, 243, 246, 250));

        try
        {
            RootGrid.RequestedTheme = _isDarkTheme ? ElementTheme.Dark : ElementTheme.Light;
        }
        catch (Exception ex)
        {
            StartupDiagnostics.Write("Requested theme could not be applied; falling back to Light.", ex);
            _isDarkTheme = false;
            RootGrid.Background = new SolidColorBrush(ColorHelper.FromArgb(255, 243, 246, 250));
            try
            {
                RootGrid.RequestedTheme = ElementTheme.Light;
            }
            catch (Exception fallbackException)
            {
                StartupDiagnostics.Write("Light theme fallback also failed.", fallbackException);
            }
        }
    }

    private SolidColorBrush CreateSettingsSecondaryBrush() =>
        new(ColorHelper.FromArgb(255,
            _isDarkTheme ? (byte)177 : (byte)100,
            _isDarkTheme ? (byte)189 : (byte)116,
            _isDarkTheme ? (byte)204 : (byte)138));

    private SolidColorBrush CreateSettingsSeparatorBrush() =>
        new(ColorHelper.FromArgb(255,
            _isDarkTheme ? (byte)48 : (byte)226,
            _isDarkTheme ? (byte)59 : (byte)232,
            _isDarkTheme ? (byte)73 : (byte)240));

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
            MinWidth = 360,
            RequestedTheme = _isDarkTheme ? ElementTheme.Dark : ElementTheme.Light
        };

        var secondaryTextBlocks = new List<TextBlock>();
        var separatorBorders = new List<Border>();
        ContentDialog? dialog = null;

        TextBlock CreateSecondaryText(string text, double fontSize, Thickness? margin = null)
        {
            var block = new TextBlock
            {
                Text = text,
                FontSize = fontSize,
                TextWrapping = TextWrapping.Wrap,
                Foreground = CreateSettingsSecondaryBrush()
            };

            if (margin.HasValue)
                block.Margin = margin.Value;

            secondaryTextBlocks.Add(block);
            return block;
        }

        Border CreateSeparator()
        {
            var border = new Border
            {
                Height = 1,
                Background = CreateSettingsSeparatorBrush(),
                Margin = new Thickness(0, 8, 0, 4)
            };
            separatorBorders.Add(border);
            return border;
        }

        settingsContent.Children.Add(new TextBlock
        {
            Text = "Appearance",
            FontSize = 15,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });

        settingsContent.Children.Add(CreateSecondaryText(
            "Choose how Copy Text from Pictures looks. Dark mode is the default.",
            13));

        var themeComboBox = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MinWidth = 320
        };
        themeComboBox.Items.Add(new ComboBoxItem { Content = "Dark", Tag = "Dark" });
        themeComboBox.Items.Add(new ComboBoxItem { Content = "Light", Tag = "Light" });
        themeComboBox.SelectedIndex = _isDarkTheme ? 0 : 1;
        themeComboBox.SelectionChanged += (_, _) =>
        {
            var selectedTheme = (themeComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            _isDarkTheme = !string.Equals(selectedTheme, "Light", StringComparison.OrdinalIgnoreCase);

            ApplyTheme();
            settingsContent.RequestedTheme = _isDarkTheme ? ElementTheme.Dark : ElementTheme.Light;
            if (dialog is not null)
                dialog.RequestedTheme = _isDarkTheme ? ElementTheme.Dark : ElementTheme.Light;

            foreach (var textBlock in secondaryTextBlocks)
                textBlock.Foreground = CreateSettingsSecondaryBrush();

            foreach (var border in separatorBorders)
                border.Background = CreateSettingsSeparatorBrush();

            try
            {
                ApplicationData.Current.LocalSettings.Values[ThemeSettingKey] = _isDarkTheme ? "Dark" : "Light";
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Could not save appearance setting: {ex.Message}";
            }
        };
        settingsContent.Children.Add(themeComboBox);

        settingsContent.Children.Add(CreateSeparator());

        settingsContent.Children.Add(new TextBlock
        {
            Text = "Text recognition",
            FontSize = 15,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });

        settingsContent.Children.Add(CreateSecondaryText(
            "Choose which installed Windows OCR language to use. Automatic follows your preferred Windows languages.",
            13));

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
        settingsContent.Children.Add(CreateSecondaryText(_availableLanguagesSummary, 12));

        var languageSettingsButton = new Button
        {
            Content = "Open Windows language settings",
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(12, 8, 12, 8)
        };
        languageSettingsButton.Click += (_, _) => OpenLanguageSettings();
        settingsContent.Children.Add(languageSettingsButton);

        settingsContent.Children.Add(CreateSeparator());

        settingsContent.Children.Add(new TextBlock
        {
            Text = "Keyboard shortcut",
            FontSize = 15,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });

        settingsContent.Children.Add(CreateSecondaryText(
            _hotkeyService?.IsRegistered == true
                ? "Ctrl + Shift + X is registered with Windows and starts a capture from any app."
                : _hotkeyService is null
                    ? $"The global shortcut could not be initialized: {_hotkeyInitializationError}. The New capture button remains available."
                    : $"Windows could not register Ctrl + Shift + X (error {_hotkeyService.RegistrationError}: {_hotkeyService.RegistrationErrorMessage}). Another app may already own this shortcut. The New capture button remains available.",
            13));

        settingsContent.Children.Add(new TextBlock
        {
            Text = "Privacy",
            FontSize = 15,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Margin = new Thickness(0, 8, 0, 0)
        });

        settingsContent.Children.Add(CreateSecondaryText(
            "Screen captures and OCR processing stay on this PC. Nothing is uploaded.",
            13));

        settingsContent.Children.Add(CreateSeparator());

        settingsContent.Children.Add(new TextBlock
        {
            Text = "Uninstall",
            FontSize = 15,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });

        settingsContent.Children.Add(CreateSecondaryText(
            "Remove Copy Text from Pictures from this PC using Windows Installed apps.",
            13));

        var uninstallButton = new Button
        {
            Content = "Open Windows installed apps",
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(12, 8, 12, 8)
        };
        uninstallButton.Click += (_, _) => OpenInstalledAppsSettings();
        settingsContent.Children.Add(uninstallButton);

        dialog = new ContentDialog
        {
            Title = "Settings",
            Content = settingsContent,
            CloseButtonText = "Done",
            DefaultButton = ContentDialogButton.None,
            XamlRoot = RootGrid.XamlRoot,
            RequestedTheme = _isDarkTheme ? ElementTheme.Dark : ElementTheme.Light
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
        var mainWindowHidden = false;

        try
        {
            StartupDiagnostics.Write("Capture requested.");
            StatusText.Text = "Preparing screen selection…";

            // Hide the app before the selection overlay is shown so it cannot
            // obscure or become part of the selected desktop image.
            NativeMethods.ShowWindow(_windowHandle, NativeMethods.SwHide);
            mainWindowHidden = true;
            await Task.Delay(250);
            StartupDiagnostics.Write("Main window hidden; opening the independent selection overlay.");

            var selectedRegion = await RegionSelectionOverlay.SelectAsync();

            if (selectedRegion is null)
            {
                StartupDiagnostics.Write("Screen selection cancelled.");
                StatusText.Text = "Capture cancelled.";
                return;
            }

            StartupDiagnostics.Write(
                $"Screen region selected: X={selectedRegion.Value.X}, Y={selectedRegion.Value.Y}, " +
                $"Width={selectedRegion.Value.Width}, Height={selectedRegion.Value.Height}.");

            // Capture the desktop while the app is still hidden. Restore the
            // main window only after the selected pixels have been copied.
            var png = ScreenCaptureService.CapturePng(selectedRegion.Value);
            StartupDiagnostics.Write($"Screen region captured ({png.Length:N0} PNG bytes).");
            NativeMethods.ShowWindow(_windowHandle, NativeMethods.SwRestore);
            NativeMethods.SetForegroundWindow(_windowHandle);
            mainWindowHidden = false;

            StatusText.Text = "Reading text…";
            StartupDiagnostics.Write("Starting local Windows OCR.");
            var recognizedText = await OcrService.RecognizePngAsync(png, _selectedLanguageTag);

            if (string.IsNullOrWhiteSpace(recognizedText))
            {
                StartupDiagnostics.Write("OCR completed without recognizable text.");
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
            StartupDiagnostics.Write($"OCR completed successfully ({wordCount:N0} words copied).");
        }
        catch (Exception ex)
        {
            StartupDiagnostics.Write("Screen capture or OCR failed.", ex);
            StatusText.Text = $"Could not extract text: {ex.Message}";
        }
        finally
        {
            if (mainWindowHidden)
            {
                NativeMethods.ShowWindow(_windowHandle, NativeMethods.SwRestore);
                NativeMethods.SetForegroundWindow(_windowHandle);
            }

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
