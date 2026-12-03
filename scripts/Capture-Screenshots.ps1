# Copyright (c) 2026 Carlo Cunanan.
# SPDX-License-Identifier: Apache-2.0

<#
.SYNOPSIS
    Captures the README screenshots from the real app, using the built-in demo tenant.

.DESCRIPTION
    Starts the Release build of GraphPilot with an isolated, temporary data folder in Public Documents, opens the synthetic demo tenant
    (Northbridge Demo Co) and saves window screenshots to docs/images. Nothing signs in and no network connection is
    made. The temporary data folder is deleted afterwards.

    Needs an interactive desktop and a Release build: dotnet build GraphPilot.slnx -c Release

.EXAMPLE
    ./scripts/Capture-Screenshots.ps1
#>
[CmdletBinding()]
param(
    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'docs\images'),
    # Window size in physical pixels.
    [int]$Width = 1800,
    [int]$Height = 1125
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
public static class CaptureNative
{
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out RECT value, int size);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    public static void MakeDpiAware() { SetProcessDpiAwarenessContext(new IntPtr(-4)); }

    public static void Resize(IntPtr hWnd, int width, int height) { SetWindowPos(hWnd, IntPtr.Zero, 40, 40, width, height, 0x0004 | 0x0010); }

    // Captures the window without its invisible resize border (DWM extended frame bounds).
    public static void Capture(IntPtr hWnd, string path)
    {
        RECT frame;
        DwmGetWindowAttribute(hWnd, 9, out frame, Marshal.SizeOf(typeof(RECT)));
        RECT window;
        GetWindowRect(hWnd, out window);
        using (var full = new Bitmap(window.Right - window.Left, window.Bottom - window.Top))
        {
            using (var g = Graphics.FromImage(full))
            {
                var hdc = g.GetHdc();
                PrintWindow(hWnd, hdc, 2);
                g.ReleaseHdc(hdc);
            }
            var crop = new Rectangle(frame.Left - window.Left, frame.Top - window.Top, frame.Right - frame.Left, frame.Bottom - frame.Top);
            using (var cropped = full.Clone(crop, full.PixelFormat)) { cropped.Save(path, ImageFormat.Png); }
        }
    }
}
'@ -ReferencedAssemblies System.Drawing
[CaptureNative]::MakeDpiAware()

$A = [System.Windows.Automation.AutomationElement]

function Find-ById($window, [string]$id, [int]$timeoutSeconds = 15) {
    $condition = New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, $id)
    $deadline = (Get-Date).AddSeconds($timeoutSeconds)
    do {
        $element = $window.FindFirst('Descendants', $condition)
        if ($element) { return $element }
        Start-Sleep -Milliseconds 200
    } while ((Get-Date) -lt $deadline)
    throw "Element '$id' not found."
}

function Invoke-Element($window, [string]$id, [int]$timeoutSeconds = 15) {
    (Find-ById $window $id $timeoutSeconds).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Set-Navigation($window, [string]$id) {
    (Find-ById $window $id).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 1200
}

function Save-Window($session, [string]$name) {
    Start-Sleep -Milliseconds 900
    $path = Join-Path $OutputDirectory "$name.png"
    [CaptureNative]::Capture([IntPtr]$session.Window.Current.NativeWindowHandle, $path)
    Write-Host "  saved $path"
}

function Start-App([string]$dataDirectory, [string]$theme) {
    $rid = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'win-arm64' } else { 'win-x64' }
    $exe = Get-ChildItem (Join-Path $root "src\GraphPilot.App\bin\Release") -Recurse -Filter 'GraphPilot.exe' -ErrorAction SilentlyContinue |
        Where-Object { $_.DirectoryName -like "*\$rid" } | Select-Object -First 1
    if (-not $exe) { throw 'Build first: dotnet build GraphPilot.slnx -c Release' }
    New-Item -ItemType Directory -Force -Path $dataDirectory | Out-Null
    @{ Theme = $theme } | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $dataDirectory 'settings.json')

    $info = New-Object System.Diagnostics.ProcessStartInfo($exe.FullName)
    $info.UseShellExecute = $false
    $info.WorkingDirectory = $exe.DirectoryName
    $info.EnvironmentVariables['GRAPHPILOT_DATA_DIR'] = $dataDirectory
    $process = [System.Diagnostics.Process]::Start($info)

    $condition = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $process.Id)),
        (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)))
    $deadline = (Get-Date).AddSeconds(45)
    do {
        Start-Sleep -Milliseconds 250
        $window = $A::RootElement.FindFirst('Children', $condition)
    } while (-not ($window -and $window.Current.Name -eq 'GraphPilot') -and (Get-Date) -lt $deadline)
    if (-not $window) { $process.Kill(); throw 'The main window did not appear.' }

    [CaptureNative]::Resize([IntPtr]$window.Current.NativeWindowHandle, $Width, $Height)
    Start-Sleep -Seconds 1
    [pscustomobject]@{ Process = $process; Window = $window }
}

function Set-Sort($window, [string]$field) {
    $combo = Find-ById $window 'SortFieldCombo'
    $expand = $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    $expand.Expand()
    Start-Sleep -Milliseconds 700
    $condition = New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $field)
    $option = $combo.FindFirst('Descendants', $condition)
    if (-not $option) { throw "Sort field '$field' not found." }
    $option.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $expand.Collapse()
    Start-Sleep -Milliseconds 800
}

function Stop-App($session) {
    try { $session.Window.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch { }
    if (-not $session.Process.WaitForExit(10000)) { $session.Process.Kill() }
}

# The Settings page shows the data folder, so it lives in Public Documents: no user name appears in the screenshots.
$data = Join-Path ([Environment]::GetFolderPath('CommonDocuments')) 'GraphPilot'
if (Test-Path -LiteralPath $data) { throw "$data already exists; remove it first." }
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null

try {
    foreach ($theme in 'Light', 'Dark') {
        Write-Host "==> $theme theme"
        $session = Start-App $data $theme
        try {
            $suffix = $theme.ToLowerInvariant()
            Invoke-Element $session.Window 'OpenDemoButton'
            Find-ById $session.Window 'GoToDevicesButton' 60 | Out-Null
            if ($theme -eq 'Light') { Save-Window $session 'connection-light' }

            Set-Navigation $session.Window 'NavDevices'
            Find-ById $session.Window 'DeviceList' 30 | Out-Null
            Start-Sleep -Seconds 2
            # Sorted by device type, the first screen shows the different kinds of device and their symbols.
            Set-Sort $session.Window 'Device type'
            Invoke-Element $session.Window 'SelectAllShown'
            Save-Window $session "devices-$suffix"

            if ($theme -eq 'Light') {
                Invoke-Element $session.Window 'RenameButton'
                Find-ById $session.Window 'PlanList' 30 | Out-Null
                Start-Sleep -Seconds 1
                Save-Window $session 'action-light'
                Invoke-Element $session.Window 'ActionBackButton'
                Start-Sleep -Milliseconds 800

                Set-Navigation $session.Window 'NavCategories'; Save-Window $session 'categories-light'
                Set-Navigation $session.Window 'SettingsItem'; Save-Window $session 'settings-light'
                Set-Navigation $session.Window 'NavAbout'; Save-Window $session 'about-light'
            }
            else {
                [CaptureNative]::Resize([IntPtr]$session.Window.Current.NativeWindowHandle, 760, 1125)
                Start-Sleep -Seconds 1
                Save-Window $session 'narrow-dark'
            }
        }
        finally { Stop-App $session }
    }
}
finally {
    Remove-Item -LiteralPath $data -Recurse -Force -ErrorAction SilentlyContinue
}
