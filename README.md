# Copy Text from Pictures

A lightweight Windows snipping tool that extracts text from any visible part of the screen and copies it to the clipboard automatically.

## How it works

1. Launch **Copy Text from Pictures**.
2. Press **Ctrl + Shift + X** from any app, or click **New capture**. The app window hides while you select the area and returns after the image has been captured.
3. Drag a rectangle around the text. Press **Esc** to cancel.
4. The selected area is captured, read by Windows OCR, and the recognized text is copied to the clipboard. No confirmation dialog is needed.

The latest result is also shown in the app window. The selection overlay covers the full virtual desktop, including multiple monitors and monitors positioned to the left of the primary display.

## Appearance

- Dark mode is enabled by default on first launch.
- Switch between **Dark** and **Light** in **Settings > Appearance**. Your choice is saved locally and restored on the next launch.

## OCR and privacy

- Uses the Windows OCR engine and language packs installed on the PC.
- OCR is performed locally. Screenshots and recognized text are not uploaded or sent to an external service.
- Choose **Automatic** to use your preferred Windows languages, or select an installed OCR language in the app.
- If a language is missing, open **Windows language settings**, add the language and its OCR/basic typing feature, then restart the app.
- The app only retains the last recognized text in its window and clipboard. The screenshot is held in memory for the OCR operation.

Windows restricts its built-in OCR API to desktop apps with package identity, so this project is distributed as an MSIX app rather than an unpackaged portable executable.

## Install from a GitHub Actions build

1. Open the repository's **Actions** tab and download the latest **CopyTextFromPictures-Windows** artifact.
2. Extract the ZIP.
3. Run Install.ps1 from PowerShell in the extracted folder. Windows will ask for administrator approval because AppX deployment checks the Local Computer certificate store. The script verifies that the included public certificate matches the MSIX signature, adds that certificate to Local Computer > Trusted People (not Trusted Root), then installs the package.
4. Launch **Copy Text from Pictures** from the Start menu.

The CI package is signed with a temporary self-signed certificate. The included certificate is only for that build; a later build has a different certificate and must be installed with its matching Install.ps1. New packages use a higher MSIX version so Windows can upgrade an existing installation instead of rejecting a different package with the same version.

## Uninstall

- From the app, open **Settings > Uninstall > Open Windows installed apps**, find **Copy Text from Pictures**, and choose **Uninstall**.
- Or close the app, open the extracted install ZIP folder, and run `Uninstall.ps1`. It removes the app for the current Windows user, then asks for administrator approval only if needed to remove this build's matching certificate from Local Computer > Trusted People. It never removes unrelated certificates.

## Build locally

Requirements:

- Windows 10 version 2004 (build 19041) or later.
- .NET 10 SDK.
- Visual Studio 2026 with the Windows App SDK / WinUI tooling and Windows 10/11 SDK.

Open the project file under src/CopyTextFromPictures in Visual Studio and build for **x64**. The project creates an MSIX package. For local command-line builds:

~~~powershell
dotnet restore src/CopyTextFromPictures/CopyTextFromPictures.csproj
dotnet build src/CopyTextFromPictures/CopyTextFromPictures.csproj -c Release -p:Platform=x64
~~~

## Shortcut

| Action | Shortcut |
| --- | --- |
| Start screen selection | Ctrl + Shift + X |
| Cancel selection | Esc |

The app registers Ctrl + Shift + X with Windows using a hidden native window. Settings reports the Windows error code and message if another application already owns the shortcut; the capture button remains available.

## License

MIT. See LICENSE.


### Startup diagnostics

If Windows cannot activate the app, the startup failure dialog records the exception and the log is written to `%LOCALAPPDATA%\\CopyTextFromPictures\\Logs\\startup.log`. Shortcut registration and initial window sizing are optional and cannot prevent the main window from opening.
