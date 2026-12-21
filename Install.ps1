$ErrorActionPreference = "Stop"

$installLogPath = $env:COPYTEXTPIC_INSTALL_LOG
if ([string]::IsNullOrWhiteSpace($installLogPath)) {
    $installLogPath = Join-Path $env:TEMP ("CopyTextFromPictures-Install-{0}.log" -f [guid]::NewGuid().ToString("N"))
    $env:COPYTEXTPIC_INSTALL_LOG = $installLogPath
}

function Add-InstallLog {
    param([Parameter(Mandatory = $true)][string]$Message)
    Add-Content -LiteralPath $installLogPath -Value ("[{0:yyyy-MM-dd HH:mm:ss}] {1}" -f (Get-Date), $Message)
}

try {
    $packageFiles = @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter "*.msix" -File)
    if ($packageFiles.Count -eq 0) {
        throw "No .msix package was found beside Install.ps1."
    }

    # Reused extraction folders can contain MSIX files from older releases.
    # Select the highest version instead of whichever file the filesystem returns first.
    $packageCandidates = foreach ($file in $packageFiles) {
        $version = [version]"0.0.0.0"
        if ($file.BaseName -match "_(\d+\.\d+\.\d+\.\d+)_x64$") {
            $version = [version]$Matches[1]
        }

        [pscustomobject]@{
            File = $file
            Version = $version
        }
    }

    $packageCandidate = $packageCandidates |
        Sort-Object -Property Version -Descending |
        Select-Object -First 1
    $package = $packageCandidate.File
    Write-Host "Selected package: $($package.Name)"
    Add-InstallLog "Selected package: $($package.FullName) (version $($packageCandidate.Version))."

    $certificatePath = Join-Path $PSScriptRoot "CopyTextFromPictures.cer"
    if (-not (Test-Path -LiteralPath $certificatePath)) {
        throw "CopyTextFromPictures.cer is missing. Keep it beside the MSIX package and Install.ps1."
    }

    # Verify that the bundled public certificate is exactly the certificate that
    # signed this MSIX. Never trust a certificate merely because it sits beside it.
    $certificate = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($certificatePath)
    $signature = Get-AuthenticodeSignature -FilePath $package.FullName

    if (-not $signature.SignerCertificate) {
        throw "The selected MSIX package has no readable digital signature. Do not install this package."
    }

    if ($signature.SignerCertificate.Thumbprint -ne $certificate.Thumbprint) {
        throw "The bundled certificate does not match the selected MSIX package signer. Extract the complete installer ZIP into a new, empty folder and try again."
    }

    # AppX deployment checks the Local Computer certificate stores, not just
    # CurrentUser\TrustedPeople. Request UAC elevation and rerun this same script.
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = [Security.Principal.WindowsPrincipal]::new($identity)
    $isAdministrator = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

    if (-not $isAdministrator) {
        Write-Host "Administrator approval is required to trust the MSIX signing certificate."
        Write-Host "The certificate will be added to Local Computer\Trusted People (not Trusted Root)."
        try {
            $env:COPYTEXTPIC_INSTALL_LOG = $installLogPath
            $arguments = '-NoProfile -ExecutionPolicy Bypass -File "' + $PSCommandPath + '"'
            $process = Start-Process -FilePath "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -Verb RunAs -ArgumentList $arguments -Wait -PassThru
        }
        catch {
            throw "Installation was not elevated. Approve the Windows UAC prompt and run Install.ps1 again. Details: $($_.Exception.Message)"
        }

        if ($process.ExitCode -ne 0) {
            $details = ""
            if (Test-Path -LiteralPath $installLogPath) {
                $details = Get-Content -LiteralPath $installLogPath -Raw
            }

            throw ("The elevated installer failed with exit code {0}. Detailed installer log: {1}{2}{3}" -f $process.ExitCode, $installLogPath, [Environment]::NewLine, $details)
        }

        Write-Host "Installation completed successfully."
        exit 0
    }

    # Microsoft recommends trusting a test package signer in the machine-wide
    # Trusted People store. Avoid adding a temporary development certificate to
    # the much broader Trusted Root Certification Authorities store.
    $store = [System.Security.Cryptography.X509Certificates.X509Store]::new(
        [System.Security.Cryptography.X509Certificates.StoreName]::TrustedPeople,
        [System.Security.Cryptography.X509Certificates.StoreLocation]::LocalMachine
    )

    try {
        $store.Open([System.Security.Cryptography.X509Certificates.OpenFlags]::ReadWrite)
        $existing = $store.Certificates.Find(
            [System.Security.Cryptography.X509Certificates.X509FindType]::FindByThumbprint,
            $certificate.Thumbprint,
            $false
        )

        if ($existing.Count -eq 0) {
            $store.Add($certificate)
            Write-Host "Trusted the matching package certificate in Local Computer\Trusted People."
            Add-InstallLog "Added the matching signer certificate to LocalMachine\TrustedPeople."
        }
        else {
            Write-Host "The matching package certificate is already trusted."
            Add-InstallLog "The matching signer certificate was already present in LocalMachine\TrustedPeople."
        }
    }
    finally {
        $store.Close()
    }

    # ForceApplicationShutdown asks AppX deployment to close this package's
    # running app processes before replacing files used by the installed version.
    Write-Host "Installing $($package.Name)..."
    Add-InstallLog "Starting Add-AppxPackage with ForceApplicationShutdown."
    Add-AppxPackage -Path $package.FullName -ForceApplicationShutdown -ErrorAction Stop
    Add-InstallLog "Add-AppxPackage completed successfully."
    Write-Host "Copy Text from Pictures was installed. Launch it from the Start menu."
}
catch {
    $details = $_ | Format-List * -Force | Out-String
    try {
        Add-InstallLog ("INSTALLATION FAILED:" + [Environment]::NewLine + $details)
    }
    catch {
        # Preserve the original installation exception if logging itself fails.
    }

    Write-Host ""
    Write-Host "Installation failed. Details:" -ForegroundColor Red
    Write-Host $details
    Write-Host "Installer log: $installLogPath"
    throw
}
