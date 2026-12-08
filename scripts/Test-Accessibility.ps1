# Copyright (c) 2026 Carlo Cunanan.
# SPDX-License-Identifier: Apache-2.0

<#
.SYNOPSIS
    Checks the running app for screen-reader names, keyboard reach and narrow-window clipping, on every page.

.DESCRIPTION
    Starts the Release build with an isolated, temporary data folder, opens the synthetic demo tenant and visits each
    page: Connection, Devices, the action preview, Categories, Tasks, Activity, Settings and About. Nothing signs in and no network
    connection is made.

    On each page it:
      - lists interactive controls that have no accessible name (what Narrator would read as just "button");
      - presses Tab repeatedly and records where focus goes, flagging focus that stops moving or leaves the app;
      - takes a screenshot, plus one at a narrow width, and lists controls cut off at the right edge.

    Results go to a Markdown report and PNG files in -OutputDirectory (git-ignored artifacts folder by default).
    The script does not change Windows settings: turn on high contrast or change display scaling first, and pass
    -Label to keep each run's files apart.

    Needs an interactive desktop and a Release build: dotnet build GraphPilot.slnx -c Release

.EXAMPLE
    ./scripts/Test-Accessibility.ps1 -Label 125pct
#>
[CmdletBinding()]
param(
    [string]$Label = 'default',
    [ValidateSet('System', 'Light', 'Dark')]
    [string[]]$Theme = @('Light', 'Dark'),
    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts\accessibility'),
    # Window size in physical pixels, and the narrow width checked afterwards.
    [int]$Width = 1600,
    [int]$Height = 1000,
    [int]$NarrowWidth = 640,
    # How many Tab presses to try on each page before giving up on finding the start again.
    [int]$MaxTabs = 90
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
public static class A11yNative
{
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out RECT value, int size);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    public static void MakeDpiAware() { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
    public static void Resize(IntPtr hWnd, int width, int height) { SetWindowPos(hWnd, IntPtr.Zero, 40, 40, width, height, 0x0004 | 0x0010); }
    public static void Front(IntPtr hWnd) { keybd_event(0x12, 0, 0, UIntPtr.Zero); SetForegroundWindow(hWnd); keybd_event(0x12, 0, 2, UIntPtr.Zero); }

    public static void Press(byte vk, bool shift)
    {
        if (shift) keybd_event(0x10, 0, 0, UIntPtr.Zero);
        keybd_event(vk, 0, 0, UIntPtr.Zero);
        keybd_event(vk, 0, 2, UIntPtr.Zero);
        if (shift) keybd_event(0x10, 0, 2, UIntPtr.Zero);
    }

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
[A11yNative]::MakeDpiAware()

$A = [System.Windows.Automation.AutomationElement]
$CT = [System.Windows.Automation.ControlType]
$interactive = @($CT::Button, $CT::CheckBox, $CT::ComboBox, $CT::Edit, $CT::Hyperlink, $CT::ListItem, $CT::MenuItem,
    $CT::RadioButton, $CT::Slider, $CT::SplitButton, $CT::TabItem, $CT::TreeItem, $CT::DataItem)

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

function Describe($element) {
    $c = $element.Current
    $type = $c.ControlType.ProgrammaticName -replace '^ControlType\.', ''
    $name = if ($c.Name) { '"' + $c.Name + '"' } else { '(no name)' }
    $id = if ($c.AutomationId) { " #$($c.AutomationId)" } else { '' }
    "$type $name$id"
}

# Interactive, on-screen controls with no accessible name.
function Get-Unnamed($window) {
    $all = $window.FindAll('Descendants', [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($e in $all) {
        $c = $e.Current
        if ($c.IsOffscreen -or $c.Name) { continue }
        if (($interactive -contains $c.ControlType) -or $c.IsKeyboardFocusable) { Describe $e }
    }
}

# Interactive controls whose right edge is past the window's right edge.
function Get-Clipped($window) {
    $right = $window.Current.BoundingRectangle.Right
    $all = $window.FindAll('Descendants', [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($e in $all) {
        $c = $e.Current
        if ($c.IsOffscreen -or -not ($interactive -contains $c.ControlType)) { continue }
        $r = $c.BoundingRectangle
        if (-not $r.IsEmpty -and $r.Width -gt 0 -and $r.Right -gt $right + 2) { "$(Describe $e) (right edge $([int]$r.Right) > window $([int]$right))" }
    }
}

# Presses Tab until focus comes back to where it started, and records each stop.
function Get-TabStops($session) {
    $hwnd = [IntPtr]$session.Window.Current.NativeWindowHandle
    [A11yNative]::Front($hwnd)
    Start-Sleep -Milliseconds 400
    $stops = New-Object System.Collections.Generic.List[string]
    $problems = New-Object System.Collections.Generic.List[string]
    $first = $null; $previous = $null; $stuck = 0
    for ($i = 0; $i -lt $MaxTabs; $i++) {
        [A11yNative]::Press(0x09, $false)
        Start-Sleep -Milliseconds 160
        $focused = $A::FocusedElement
        if (-not $focused) { continue }
        if ($focused.Current.ProcessId -ne $session.Process.Id) { $problems.Add("Focus left the app after $($i + 1) Tab presses: $(Describe $focused)"); break }
        $text = Describe $focused
        $key = ($focused.GetRuntimeId() -join '.')
        if ($key -eq $previous) { $stuck++; if ($stuck -ge 3) { $problems.Add("Focus stopped moving at: $text"); break } ; continue }
        $stuck = 0; $previous = $key
        if ($key -eq $first) { break }
        if (-not $first) { $first = $key }
        $stops.Add($text)
        if (-not $focused.Current.Name -and -not $problems.Contains("Tab stop without a name: $text")) { $problems.Add("Tab stop without a name: $text") }
    }
    if ($stops.Count -ge $MaxTabs - 1) { $problems.Add("Focus did not come back to the start within $MaxTabs Tab presses (long list or a loop).") }
    [pscustomobject]@{ Stops = $stops; Problems = $problems }
}

function Save-Window($session, [string]$name) {
    Start-Sleep -Milliseconds 700
    $path = Join-Path $runDirectory "$name.png"
    [A11yNative]::Capture([IntPtr]$session.Window.Current.NativeWindowHandle, $path)
    Split-Path -Leaf $path
}

function Start-App([string]$dataDirectory, [string]$appTheme) {
    $rid = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'win-arm64' } else { 'win-x64' }
    $exe = Get-ChildItem (Join-Path $root 'src\GraphPilot.App\bin\Release') -Recurse -Filter 'GraphPilot.exe' -ErrorAction SilentlyContinue |
        Where-Object { $_.DirectoryName -like "*\$rid" } | Select-Object -First 1
    if (-not $exe) { throw 'Build first: dotnet build GraphPilot.slnx -c Release' }
    New-Item -ItemType Directory -Force -Path $dataDirectory | Out-Null
    @{ Theme = $appTheme } | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $dataDirectory 'settings.json')

    $info = New-Object System.Diagnostics.ProcessStartInfo($exe.FullName)
    $info.UseShellExecute = $false
    $info.WorkingDirectory = $exe.DirectoryName
    $info.EnvironmentVariables['GRAPHPILOT_DATA_DIR'] = $dataDirectory
    $process = [System.Diagnostics.Process]::Start($info)

    $condition = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $process.Id)),
        (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, $CT::Window)))
    $deadline = (Get-Date).AddSeconds(45)
    do {
        Start-Sleep -Milliseconds 250
        $window = $A::RootElement.FindFirst('Children', $condition)
    } while (-not ($window -and $window.Current.Name -eq 'GraphPilot') -and (Get-Date) -lt $deadline)
    if (-not $window) { $process.Kill(); throw 'The main window did not appear.' }

    [A11yNative]::Resize([IntPtr]$window.Current.NativeWindowHandle, $Width, $Height)
    Start-Sleep -Seconds 1
    [pscustomobject]@{ Process = $process; Window = $window }
}

function Stop-App($session) {
    try { $session.Window.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch { }
    if (-not $session.Process.WaitForExit(10000)) { $session.Process.Kill() }
}

$runDirectory = Join-Path $OutputDirectory $Label
New-Item -ItemType Directory -Force -Path $runDirectory | Out-Null
$data = Join-Path ([IO.Path]::GetTempPath()) ("GraphPilot-a11y-" + [guid]::NewGuid().ToString('N'))
$report = New-Object System.Collections.Generic.List[string]
$report.Add("# Accessibility check: $Label")
$report.Add('')
$report.Add("Run $(Get-Date -Format 'yyyy-MM-dd HH:mm'), window ${Width}x${Height} physical pixels, narrow width $NarrowWidth.")
$issueCount = 0

$pages = @(
    @{ Name = 'connection'; Go = { param($w) } },
    @{ Name = 'devices'; Go = { param($w) Set-Navigation $w 'NavDevices'; Find-ById $w 'DeviceList' 30 | Out-Null; Start-Sleep -Seconds 2 } },
    @{ Name = 'action'; Go = { param($w) Invoke-Element $w 'SelectAllShown'; Invoke-Element $w 'RenameButton'; Find-ById $w 'PlanList' 30 | Out-Null; Start-Sleep -Seconds 1 } },
    @{ Name = 'categories'; Go = { param($w) Invoke-Element $w 'ActionBackButton'; Start-Sleep -Milliseconds 800; Set-Navigation $w 'NavCategories' } },
    @{ Name = 'tasks'; Go = { param($w) Set-Navigation $w 'NavTasks' } },
    @{ Name = 'activity'; Go = { param($w) Set-Navigation $w 'NavActivity' } },
    @{ Name = 'settings'; Go = { param($w) Set-Navigation $w 'SettingsItem' } },
    @{ Name = 'about'; Go = { param($w) Set-Navigation $w 'NavAbout' } }
)

try {
    foreach ($appTheme in $Theme) {
        Write-Host "==> $Label, app theme $appTheme"
        $report.Add(''); $report.Add("## App theme: $appTheme")
        $session = Start-App $data $appTheme
        try {
            Invoke-Element $session.Window 'OpenDemoButton'
            Find-ById $session.Window 'GoToDevicesButton' 60 | Out-Null
            foreach ($page in $pages) {
                & $page.Go $session.Window
                $tag = "$($page.Name)-$($appTheme.ToLowerInvariant())"
                $shot = Save-Window $session $tag
                $unnamed = @(Get-Unnamed $session.Window | Sort-Object -Unique)
                $tabs = Get-TabStops $session
                $report.Add(''); $report.Add("### $($page.Name)  ($shot)")
                $report.Add("- Unnamed interactive controls: $($unnamed.Count)")
                $unnamed | ForEach-Object { $report.Add("  - $_") }
                $report.Add("- Tab stops: $($tabs.Stops.Count)")
                $tabs.Problems | ForEach-Object { $report.Add("  - PROBLEM: $_") }
                $report.Add("  - Order: " + (($tabs.Stops | Select-Object -First 40) -join ' > '))
                $issueCount += $unnamed.Count + $tabs.Problems.Count
                Write-Host ("  {0,-11} unnamed {1}, tab stops {2}, problems {3}" -f $page.Name, $unnamed.Count, $tabs.Stops.Count, $tabs.Problems.Count)
            }

            # Narrow window on the Devices page.
            Set-Navigation $session.Window 'NavDevices'
            [A11yNative]::Resize([IntPtr]$session.Window.Current.NativeWindowHandle, $NarrowWidth, $Height)
            Start-Sleep -Seconds 1
            $shot = Save-Window $session "devices-narrow-$($appTheme.ToLowerInvariant())"
            $clipped = @(Get-Clipped $session.Window | Sort-Object -Unique)
            $report.Add(''); $report.Add("### devices at $NarrowWidth px  ($shot)")
            $report.Add("- Controls cut off at the right edge: $($clipped.Count)")
            $clipped | ForEach-Object { $report.Add("  - $_") }
            $issueCount += $clipped.Count
            Write-Host "  narrow      clipped $($clipped.Count)"
        }
        finally { Stop-App $session }
    }
}
finally {
    Remove-Item -LiteralPath $data -Recurse -Force -ErrorAction SilentlyContinue
    $reportPath = Join-Path $runDirectory 'report.md'
    $report.Insert(2, "Issues found: $issueCount")
    $report | Set-Content -LiteralPath $reportPath -Encoding UTF8
    Write-Host "Report: $reportPath ($issueCount issues)"
}
