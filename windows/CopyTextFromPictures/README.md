# Copy Text From Pictures for Windows

A lightweight Windows screen-text snipper. Press the global shortcut, drag around text anywhere on the desktop, and the recognized text is copied to the clipboard automatically.

## How to use

1. Install the **.NET 8 SDK** on Windows 10 (version 2004 / build 19041 or newer) or Windows 11.
2. Open a terminal in the repository folder.
3. Run:

   dotnet run --project windows/CopyTextFromPictures/CopyTextFromPictures.csproj

4. The app appears in the system tray.
5. Press **Ctrl+Shift+X**, drag a rectangle around the text, and release the mouse.
6. Paste the result with **Ctrl+V**.

Right-click the tray icon to start a capture or exit. Press **Esc** while selecting to cancel.

## OCR and privacy

- Uses the built-in Windows.Media.Ocr engine and the OCR languages configured in your Windows user profile.
- OCR runs locally on the PC. Screenshots and recognized text are not uploaded or saved by this app.
- If Windows reports that no OCR engine is available, install the relevant language's OCR capability from **Settings → Time & language → Language & region → Language options**.
- Recognition quality depends on screenshot clarity, text size, contrast, and installed OCR language packs.

## Current implementation

- Global Ctrl+Shift+X hotkey.
- Full virtual-desktop selection overlay, including multi-monitor layouts.
- Escape-to-cancel.
- Windows OCR, automatic clipboard copy, and tray notifications.
- No account, telemetry, cloud service, or persistent screenshot storage.

## Build

   dotnet build windows/CopyTextFromPictures/CopyTextFromPictures.csproj -c Release

The app is currently a source-build project; a packaged installer and configurable shortcut can be added as follow-up work.