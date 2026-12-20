# Signs dist\DiskPilot.exe with YOUR code-signing certificate, so Windows shows your name as the publisher.
#
# A certificate that Windows trusts must be bought from a certificate authority (DigiCert, Sectigo, SSL.com,
# Certum ...). A self-made certificate does NOT remove the SmartScreen warning on other people's computers.
#
# Usage - certificate in a .pfx file (you are asked for its password; it is never stored):
#     .\tools\sign.ps1 -PfxPath C:\path\to\certificate.pfx
# Usage - certificate already installed in Windows (for example on a USB token):
#     .\tools\sign.ps1 -Thumbprint 0123456789ABCDEF...
param(
    [string]$PfxPath,
    [string]$Thumbprint,
    [string]$File = "$PSScriptRoot\..\dist\DiskPilot.exe",
    [string]$TimestampUrl = "http://timestamp.digicert.com"
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $File)) { throw "File not found: $File  (build first: dotnet build DiskPilot.csproj -c Release -o dist)" }

if ($PfxPath) {
    $password = Read-Host "Password of $([IO.Path]::GetFileName($PfxPath))" -AsSecureString
    $cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($PfxPath, $password)
}
elseif ($Thumbprint) {
    $clean = $Thumbprint -replace '\s', ''
    $cert = Get-ChildItem Cert:\CurrentUser\My, Cert:\LocalMachine\My | Where-Object { $_.Thumbprint -eq $clean } | Select-Object -First 1
    if (-not $cert) { throw "No certificate with thumbprint $clean in the Windows certificate store." }
}
else { throw "Pass -PfxPath or -Thumbprint. Open this script in a text editor for details." }

if (-not ($cert.EnhancedKeyUsageList | Where-Object { $_.ObjectId -eq '1.3.6.1.5.5.7.3.3' })) {
    throw "This certificate is not a code-signing certificate."
}

# The timestamp keeps the signature valid after the certificate itself expires.
$result = Set-AuthenticodeSignature -FilePath $File -Certificate $cert -TimestampServer $TimestampUrl -HashAlgorithm SHA256
$check = Get-AuthenticodeSignature $File
"Signed by : $($check.SignerCertificate.Subject)"
"Status    : $($check.Status)  ($($check.StatusMessage))"
if ($check.Status -ne 'Valid') { Write-Warning "The signature is not trusted on this computer. On other computers it is trusted only if the certificate comes from a recognised authority." }
