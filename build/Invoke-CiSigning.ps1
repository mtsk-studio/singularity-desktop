[CmdletBinding()]
param([Parameter(Mandatory)][string]$ISCC)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_EVENT_NAME -ne 'workflow_dispatch' -or
    $env:GITHUB_REPOSITORY -ne 'mtsk-studio/singularity-desktop' -or
    $env:GITHUB_REF -ne 'refs/heads/main') { throw 'Signing requires a manual main build.' }
foreach ($name in 'SM_API_KEY','SM_CLIENT_CERT_FILE_B64','SM_CLIENT_CERT_PASSWORD','RUNNER_TEMP') {
    if (![Environment]::GetEnvironmentVariable($name)) { throw "Missing $name" }
}
if ($env:PUBLISHER_THUMBPRINT -notmatch '^[0-9a-f]{40}$' -or
    $env:KEYLOCKER_MSI_SHA256 -notmatch '^[0-9a-f]{64}$') { throw 'Signing pins missing or malformed' }

$tool = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin\*\x64\signtool.exe' |
    Sort-Object FullName -Descending | Select-Object -First 1
if (!$tool) { throw 'Windows SDK SignTool missing' }
$msi = Join-Path $env:RUNNER_TEMP 'Keylockertools-windows-x64.msi'
$uri = 'https://one.digicert.com/signingmanager/api-ui/v1/releases/Keylockertools-windows-x64.msi/download'
Invoke-WebRequest -Uri $uri -Headers @{ 'x-api-key' = $env:SM_API_KEY } -MaximumRedirection 0 -OutFile $msi
if ((Get-FileHash -LiteralPath $msi).Hash -ne $env:KEYLOCKER_MSI_SHA256 -or
    (Get-AuthenticodeSignature -LiteralPath $msi).Status -ne 'Valid') {
    throw 'Untrusted KeyLocker client installer'
}
$install = Start-Process msiexec.exe -ArgumentList "/i ""$msi"" /qn /norestart" -WindowStyle Hidden -Wait -PassThru
if ($install.ExitCode) { throw "KeyLocker installation failed: $($install.ExitCode)" }

$env:SM_HOST = 'https://clientauth.one.digicert.com'
$env:SM_CLIENT_CERT_FILE = Join-Path $env:RUNNER_TEMP ("auth-" + [guid]::NewGuid() + '.p12')
try {
    [IO.File]::WriteAllBytes($env:SM_CLIENT_CERT_FILE, [Convert]::FromBase64String($env:SM_CLIENT_CERT_FILE_B64))
    $env:SM_CLIENT_CERT_FILE_B64 = $null
    & 'C:\Program Files\DigiCert\DigiCert Keylocker Tools\smctl.exe' windows certsync
    if ($LASTEXITCODE) { throw 'KeyLocker certificate sync failed' }
    & "$PSScriptRoot/Build-SignedCandidate.ps1" -ISCC $ISCC -SignTool $tool.FullName -CertificateThumbprint $env:PUBLISHER_THUMBPRINT
    $version = ([xml](Get-Content SingularityDesktop/SingularityDesktop.csproj -Raw)).Project.PropertyGroup.Version
    if (!(Test-Path publish/LICENSE)) { throw 'MIT license missing' }
    if ((Get-Item dist/Singularity-Setup.exe).VersionInfo.ProductVersion.Trim() -ne $version) { throw 'Installer version mismatch' }
    if ((Get-FileHash dist/Singularity-Setup.exe).Hash -ne (Get-Content dist/SHA256SUMS.txt).Split(' ')[0]) { throw 'Checksum mismatch' }
} finally {
    if (Test-Path -LiteralPath $env:SM_CLIENT_CERT_FILE) {
        Remove-Item -LiteralPath $env:SM_CLIENT_CERT_FILE -Force
    }
}
