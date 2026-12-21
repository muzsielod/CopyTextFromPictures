param(
    [switch]$RemoveCertificateOnly,
    [string]$Thumbprint
)

$ErrorActionPreference = "Stop"
$packageName = "MuzsiElod.CopyTextFromPictures"

function Remove-TrustedSignerCertificate {
    param([Parameter(Mandatory = $true)][string]$CertificateThumbprint)

    $store = [System.Security.Cryptography.X509Certificates.X509Store]::new(
        [System.Security.Cryptography.X509Certificates.StoreName]::TrustedPeople,
        [System.Security.Cryptography.X509Certificates.StoreLocation]::LocalMachine
    )

    try {
        $store.Open([System.Security.Cryptography.X509Certificates.OpenFlags]::ReadWrite)
        $matchingCertificates = $store.Certificates.Find(
            [System.Security.Cryptography.X509Certificates.X509FindType]::FindByThumbprint,
            $CertificateThumbprint,
            $false
        )

        foreach ($matchingCertificate in $matchingCertificates) {
            $store.Remove($matchingCertificate)
        }

        if ($matchingCertificates.Count -gt 0) {
            Write-Host "Removed this build's certificate from Local Computer\Trusted People."
        }
        else {
            Write-Host "This build's certificate was not present in Local Computer\Trusted People."
        }
    }
    finally {
        $store.Close()
    }
}

if ($RemoveCertificateOnly) {
    if ([string]::IsNullOrWhiteSpace($Thumbprint)) {
        throw "A certificate thumbprint is required for certificate cleanup."
    }

    Remove-TrustedSignerCertificate -CertificateThumbprint $Thumbprint
    exit 0
}

Write-Host "This removes Copy Text from Pictures for the current Windows user."
$package = Get-AppxPackage -Name $packageName -ErrorAction SilentlyContinue

if ($package) {
    Remove-AppxPackage -Package $package.PackageFullName -Confirm:$false
    Write-Host "Copy Text from Pictures was uninstalled for the current Windows user."
}
else {
    Write-Host "Copy Text from Pictures is not installed for the current Windows user."
}

$certificatePath = Join-Path $PSScriptRoot "CopyTextFromPictures.cer"
if (-not (Test-Path -LiteralPath $certificatePath)) {
    Write-Host "The bundled certificate file was not found. No certificate cleanup was attempted."
    exit 0
}

$certificate = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($certificatePath)
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]::new($identity)
$isAdministrator = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if ($isAdministrator) {
    Remove-TrustedSignerCertificate -CertificateThumbprint $certificate.Thumbprint
}
else {
    Write-Host "The app is uninstalled. Administrator approval is needed only to remove its signing certificate."
    try {
        $arguments = '-NoProfile -ExecutionPolicy Bypass -File "' + $PSCommandPath + '" -RemoveCertificateOnly -Thumbprint "' + $certificate.Thumbprint + '"'
        $process = Start-Process -FilePath "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -Verb RunAs -ArgumentList $arguments -Wait -PassThru

        if ($process.ExitCode -ne 0) {
            Write-Warning "The app was uninstalled, but certificate cleanup returned exit code $($process.ExitCode)."
        }
    }
    catch {
        Write-Warning "The app was uninstalled, but the certificate remains trusted because administrator approval was not granted. You can remove only this certificate later from Local Computer\Trusted People. Details: $($_.Exception.Message)"
    }
}

Write-Host "Uninstall operation completed."
