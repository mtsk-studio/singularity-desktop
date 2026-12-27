# Run only on disposable Windows VMs in the manual installed-app workflow.
# Never shipped or used by setup, the app, release builds or local tests.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:ISOLATION -ne 'github-hosted' -or
    $env:RUNNER_OS -ne 'Windows' -or $env:GITHUB_EVENT_NAME -ne 'workflow_dispatch' -or
    $env:GITHUB_REF -ne 'refs/heads/main' -or $env:GITHUB_JOB -ne 'lifecycle' -or
    $env:BUILD_SHA -notmatch '^[a-f0-9]{40}$' -or $env:BASELINE -notin 'clean','1.2.1') {
    throw 'Audio preparation requires the hosted Windows lifecycle test.'
}

foreach ($name in 'AudioEndpointBuilder','Audiosrv') {
    $service = Get-Service $name
    Write-Host "$name initial state $($service.Status) ($($service.StartType))"
    if ($service.StartType -eq 'Disabled') { Set-Service $name -StartupType Manual }
    if ($service.Status -ne 'Running') { Start-Service $name }
}
Start-Sleep -Seconds 2
if ([DesktopProbe]::waveOutGetNumDevs()) {
    Write-Host 'Using existing Windows audio output'
    return
}
Write-Host 'No Windows output device. Preparing a virtual render endpoint for WinMM.'

# Fetch only the test device from upstream, never bundle or cache it.
$rev = '37463e50a1ac3cda3baff8445a6070a37bf495e4'
$source = "https://raw.githubusercontent.com/fxsound2/fxsound-app/$rev/Installer/Drivers/Version14/win10/x64"
$hashes = @{
    'fxvad.inf' = 'B7049BFCE3BD60EDE027518785D3087C48F546E0FF082AF634EB9D819C81D273'
    'fxvad.sys' = '425629B6309000013E8CD1A9B827BEE365D21C9F743873AADD0C3BC96A999D2A'
    'fxvadntamd64.cat' = '25C8DAE186155D20F74FEEDEFB4F84161E4215925B8FD0C898F68F3E50EBCD7D'
}
$folder = (New-Item -ItemType Directory -Path "$env:RUNNER_TEMP\test-speakers").FullName
foreach ($file in $hashes.Keys) {
    $path = Join-Path $folder $file
    Invoke-WebRequest "$source/$file" -OutFile $path -UseBasicParsing -MaximumRedirection 0 -TimeoutSec 30
    if ((Get-FileHash $path).Hash -ne $hashes[$file]) { throw "Unexpected $file" }
}
# The Git text blob uses LF. Restore the exact bytes signed in the Windows catalog.
$inf = "$folder\fxvad.inf"
[IO.File]::WriteAllText($inf, [IO.File]::ReadAllText($inf).Replace("`n", "`r`n"))
if ((Get-FileHash $inf).Hash -ne 'BA175CFDDD91B87BDDA3F1DF2A70249E1742E846B843381EB0438B70F91A110A') {
    throw 'Unexpected Windows INF'
}
$catalog = "$folder\fxvadntamd64.cat"
foreach ($path in $catalog, "$folder\fxvad.sys") {
    $signature = Get-AuthenticodeSignature $path
    if ($signature.Status -ne 'Valid' -or
        $signature.SignerCertificate.Thumbprint -ne '984E03B613E8C2AE9C692F0DB2C031BF3EE3A0FA') {
        throw 'Expected the pinned Microsoft Windows Hardware Compatibility Publisher signature'
    }
}
$kits = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows Kits\Installed Roots').KitsRoot10
$tool = Get-ChildItem "$kits\bin\10.*\x64\signtool.exe" | Sort-Object FullName -Descending | Select-Object -First 1
if (!$tool) { throw 'Windows SDK SignTool required' }
& $tool.FullName verify /kp /c $catalog $inf "$folder\fxvad.sys"
if ($LASTEXITCODE) { throw 'Kernel driver catalog verification failed' }

# PnPUtil stages the verified package. A root device has no physical bus
# to enumerate it, so register the one matching hardware ID with SetupAPI.
pnputil.exe /add-driver $inf
if ($LASTEXITCODE) { throw 'Windows did not accept the virtual audio package' }
Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

public static class HostedAudio {
    [StructLayout(LayoutKind.Sequential)]
    struct Device {
        public int Size;
        public Guid Class;
        public uint Instance;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", SetLastError=true)]
    static extern IntPtr SetupDiCreateDeviceInfoList(ref Guid id, IntPtr owner);
    [DllImport("setupapi.dll", SetLastError=true, CharSet=CharSet.Unicode)]
    static extern bool SetupDiCreateDeviceInfo(IntPtr set, string name, ref Guid id,
        string description, IntPtr owner, uint flags, ref Device device);
    [DllImport("setupapi.dll", SetLastError=true, CharSet=CharSet.Unicode)]
    static extern bool SetupDiSetDeviceRegistryProperty(IntPtr set, ref Device device,
        uint property, byte[] value, int size);
    [DllImport("setupapi.dll", SetLastError=true)]
    static extern bool SetupDiCallClassInstaller(uint action, IntPtr set, ref Device device);
    [DllImport("setupapi.dll")]
    static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    public static void Register() {
        var media = new Guid("4D36E96C-E325-11CE-BFC1-08002BE10318");
        var device = new Device { Size = Marshal.SizeOf(typeof(Device)) };
        var ids = System.Text.Encoding.Unicode.GetBytes("ROOT\\FXVAD\0\0");
        const uint GenerateId = 1, HardwareId = 1, RegisterDevice = 0x19;
        var set = SetupDiCreateDeviceInfoList(ref media, IntPtr.Zero);
        if (set == new IntPtr(-1)) throw new Win32Exception();
        try {
            if (!SetupDiCreateDeviceInfo(set, "MEDIA", ref media, null, IntPtr.Zero, GenerateId, ref device) ||
                !SetupDiSetDeviceRegistryProperty(set, ref device, HardwareId, ids, ids.Length) ||
                !SetupDiCallClassInstaller(RegisterDevice, set, ref device))
                throw new Win32Exception();
        } finally { SetupDiDestroyDeviceInfoList(set); }
    }
}
'@
[HostedAudio]::Register()
pnputil.exe /add-driver $inf /install
if ($LASTEXITCODE) { throw 'Virtual audio device installation failed' }
for ($i = 0; $i -lt 30; $i++) {
    if ([DesktopProbe]::waveOutGetNumDevs()) {
        Write-Host 'Windows virtual audio output available'
        return
    }
    Start-Sleep -Milliseconds 500
}
Get-PnpDevice -PresentOnly -Class Media,AudioEndpoint -ErrorAction SilentlyContinue |
    Format-Table Status,Class,FriendlyName
throw 'WinMM did not enumerate an audio endpoint'
