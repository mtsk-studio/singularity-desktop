# Exercise both views with free placement, then check the incompatible layout.
function Test-GridCapture($view, [scriptblock]$bothViews) {
    if ($env:ISOLATION -ne 'github-hosted' -or $env:GITHUB_ACTIONS -ne 'true' -or
        $env:BASELINE -notin 'clean','1.2.1' -or $env:GITHUB_EVENT_NAME -ne 'workflow_dispatch' -or
        $env:RUNNER_OS -ne 'Windows' -or $env:BUILD_SHA -notmatch '^[a-f0-9]{40}$') {
        throw 'Grid comparison requires an isolated hosted lifecycle test.'
    }
    if (!('ExplorerGrid' -as [type])) {
    Add-Type -ReferencedAssemblies System.Core, Microsoft.CSharp -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class ExplorerGrid {
    const uint SnapToGrid = 4;

    [ComImport, Guid("6d5140c1-7436-11ce-8034-00aa006009fa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IServiceProvider {
        void QueryService(ref Guid service, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellBrowser browser);
    }

    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellBrowser {
        void GetWindow(); void ContextSensitiveHelp(); void InsertMenusSB(); void SetMenuSB();
        void RemoveMenusSB(); void SetStatusTextSB(); void EnableModelessSB(); void TranslateAcceleratorSB();
        void BrowseObject(); void GetViewStateStream(); void GetControlWindow(); void SendControlMsg();
        void QueryActiveShellView([MarshalAs(UnmanagedType.Interface)] out object view);
    }

    [ComImport, Guid("1af3a467-214f-4298-908e-06b03e0b39f9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFolderView2 {
        void GetCurrentViewMode(); void SetCurrentViewMode(); void GetFolder(); void Item(); void ItemCount();
        void Items(); void GetSelectionMarkedItem(); void GetFocusedItem(); void GetItemPosition();
        void GetSpacing(); void GetDefaultSpacing(); void GetAutoArrange(); void SelectItem();
        void SelectAndPositionItems(); void SetGroupBy(); void GetGroupBy(); void SetViewProperty();
        void GetViewProperty(); void SetTileViewProperties(); void SetExtendedTileViewProperties(); void SetText();
        void SetCurrentFolderFlags(uint mask, uint flags);
        void GetCurrentFolderFlags(out uint flags);
    }

    public static bool Alignment(bool? requested) {
        if (Environment.GetEnvironmentVariable("ISOLATION") != "github-hosted" ||
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
            throw new InvalidOperationException("Hosted VM required");
        dynamic windows = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")));
        object location = 0, root = Type.Missing;
        int hwnd;
        object desktop = windows.FindWindowSW(ref location, ref root, 8, out hwnd, 1);
        var service = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
        var iid = typeof(IShellBrowser).GUID;
        IShellBrowser browser;
        ((IServiceProvider)desktop).QueryService(ref service, ref iid, out browser);
        object shellView;
        browser.QueryActiveShellView(out shellView);
        var view = (IFolderView2)shellView;
        uint flags;
        if (requested.HasValue)
            view.SetCurrentFolderFlags(SnapToGrid, requested.Value ? SnapToGrid : 0);
        view.GetCurrentFolderFlags(out flags);
        return (flags & SnapToGrid) != 0;
    }
}
'@
    }
    $original = [ExplorerGrid]::Alignment($null)
    Write-Host "Explorer grid alignment default $original"
    try {
        if ([ExplorerGrid]::Alignment($false)) { throw 'Free placement unavailable' }
        Start-Sleep -Seconds 1
        Write-Host 'Explorer grid alignment disabled for both views'
        & $bothViews
        # Only the candidate implements the explicit guard. Require actual
        # ejection with free placement before testing the refusal separately.
        $revision = (Get-Item "$dir\SingularityDesktop.dll").VersionInfo.ProductVersion
        if ($revision -notlike "*$env:BUILD_SHA*") { return }
        if (![ExplorerGrid]::Alignment($true)) { throw 'Grid comparison unavailable' }
        Start-Sleep -Seconds 1
        Write-Host 'Explorer grid alignment enabled for refusal check'
        Test-ExplorerCapture $view -ExpectGridRefusal
    } finally {
        if ([ExplorerGrid]::Alignment($original) -ne $original) { throw 'Alignment restore failed' }
        Write-Host "Explorer grid alignment restored $original"
    }
}
