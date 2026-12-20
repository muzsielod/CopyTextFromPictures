$ErrorActionPreference = "Stop"

$package = Get-ChildItem -LiteralPath $PSScriptRoot -Filter "*.msix" -File | Select-Object -First 1
$certificatePath = Join-Path $PSScriptRoot "CopyTextFromPictures.cer"

if (-not $package) {
    throw "No .msix package was found beside Install.ps1."
}

if (-not (Test-Path -LiteralPath $certificatePath)) {
    throw "CopyTextFromPictures.cer is missing. Keep it beside the MSIX package and Install.ps1."
}

# Verify that the bundled public certificate is exactly the certificate that
# signed this MSIX. Never trust a certificate merely because it sits beside it.
$certificate = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($certificatePath)
$signature = Get-AuthenticodeSignature -FilePath $package.FullName

if (-not $signature.SignerCertificate) {
    throw "The MSIX package has no readable digital signature. Do not install this package."
}

if ($signature.SignerCertificate.Thumbprint -ne $certificate.Thumbprint) {
    throw "The bundled certificate does not match the MSIX package signer. Do not install this package."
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
        $arguments = '-NoProfile -ExecutionPolicy Bypass -File "' + $PSCommandPath + '"'
        $process = Start-Process -FilePath "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -Verb RunAs -ArgumentList $arguments -Wait -PassThru
    }
    catch {
        throw "Installation was not elevated. Approve the Windows UAC prompt and run Install.ps1 again. Details: $($_.Exception.Message)"
    }

    if ($process.ExitCode -ne 0) {
        throw "The elevated installer failed with exit code $($process.ExitCode)."
    }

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
    }
    else {
        Write-Host "The matching package certificate is already trusted."
    }
}
finally {
    $store.Close()
}

Add-AppxPackage -Path $package.FullName
Write-Host "Copy Text from Pictures was installed. Launch it from the Start menu."
