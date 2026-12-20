$ErrorActionPreference = "Stop"

$package = Get-ChildItem -LiteralPath $PSScriptRoot -Filter "*.msix" -File | Select-Object -First 1
$certificatePath = Join-Path $PSScriptRoot "CopyTextFromPictures.cer"

if (-not $package) {
    throw "No .msix package was found beside Install.ps1."
}

if (-not (Test-Path -LiteralPath $certificatePath)) {
    throw "CopyTextFromPictures.cer is missing. Keep it beside the MSIX package and Install.ps1."
}

$certificate = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($certificatePath)
$store = [System.Security.Cryptography.X509Certificates.X509Store]::new(
    [System.Security.Cryptography.X509Certificates.StoreName]::TrustedPeople,
    [System.Security.Cryptography.X509Certificates.StoreLocation]::CurrentUser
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
    }
}
finally {
    $store.Close()
}

Add-AppxPackage -Path $package.FullName
Write-Host "Copy Text from Pictures was installed. Launch it from the Start menu."
