// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using GraphPilot.Installer;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace GraphPilot.Setup;

/// <summary>
/// Installs the GraphPilot .msi this program carries, for the current Windows account (no administrator rights).
/// Interactive: asks once, shows Windows Installer's progress bar, then offers to start GraphPilot.
/// "/silent" (or "/quiet"): no windows at all; the exit code is Windows Installer's (0 or 3010 mean success).
/// </summary>
internal static partial class Program
{
    private const string Caption = "GraphPilot Setup";
    private const int UserCancelled = 1602;
    private const int FatalError = 1603;

    private const uint MbOk = 0x0;
    private const uint MbOkCancel = 0x1;
    private const uint MbYesNo = 0x4;
    private const uint MbRetryCancel = 0x5;
    private const uint MbIconError = 0x10;
    private const uint MbIconQuestion = 0x20;
    private const uint MbIconInformation = 0x40;
    private const uint MbSetForeground = 0x10000;
    private const int IdOk = 1;
    private const int IdRetry = 4;
    private const int IdYes = 6;

    [STAThread]
    private static int Main(string[] args)
    {
        var silent = args.Any(a => a.TrimStart('/', '-').ToLowerInvariant() is "silent" or "quiet" or "qn" or "s");
        var version = VersionText();
        var installFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "GraphPilot");

        if (!silent)
        {
            var question =
                $"Install GraphPilot {version} for your Windows account?\n\n" +
                $"It will be installed to:\n{installFolder}\n\n" +
                "No administrator rights are needed. If GraphPilot is already installed, it is upgraded and your settings and sign-in are kept.\n\n" +
                "GraphPilot is free, open-source software under the Apache License 2.0. It is provided \"as is\", without warranty.";
            if (Show(question, MbOkCancel | MbIconInformation) != IdOk)
            {
                return UserCancelled;
            }

            while (IsGraphPilotRunning())
            {
                if (Show("GraphPilot is running. Close it, then select Retry.", MbRetryCancel | MbIconInformation) != IdRetry)
                {
                    return UserCancelled;
                }
            }
        }

        var work = Path.Combine(Path.GetTempPath(), "GraphPilot-Setup-" + Guid.NewGuid().ToString("N"));
        var log = Path.Combine(Path.GetTempPath(), "GraphPilot-Setup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".log");
        int code;
        try
        {
            Directory.CreateDirectory(work);
            var msi = Path.Combine(work, $"GraphPilot-{version}.msi");
            Payload.Extract(Environment.ProcessPath ?? throw new InvalidDataException("Setup cannot find its own file."), msi);
            code = RunWindowsInstaller(msi, log, silent);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or Win32Exception)
        {
            if (!silent)
            {
                Show($"Setup could not start the installation.\n\n{ex.Message}", MbOk | MbIconError);
            }

            return FatalError;
        }
        finally
        {
            TryDeleteFolder(work);
        }

        if (silent || code == UserCancelled)
        {
            return code;
        }

        if (code is 0 or 3010)
        {
            var restart = code == 3010 ? "\n\nRestart Windows to finish the installation." : string.Empty;
            var exe = Path.Combine(installFolder, "GraphPilot.exe");
            if (File.Exists(exe) && Show($"GraphPilot {version} is installed. You can find it in the Start menu.{restart}\n\nStart GraphPilot now?", MbYesNo | MbIconQuestion) == IdYes)
            {
                StartGraphPilot(exe, installFolder);
            }
            else if (!File.Exists(exe))
            {
                Show($"GraphPilot {version} is installed.{restart}", MbOk | MbIconInformation);
            }
        }
        else
        {
            Show($"GraphPilot was not installed (Windows Installer error {code.ToString(CultureInfo.InvariantCulture)}).\n\nThe details are in this log file:\n{log}", MbOk | MbIconError);
        }

        return code;
    }

    private static int RunWindowsInstaller(string msi, string log, bool silent)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe")) { UseShellExecute = false };
        start.ArgumentList.Add("/i");
        start.ArgumentList.Add(msi);
        // /qb-! : a progress bar only, with no Cancel button and no closing message (this program shows its own).
        start.ArgumentList.Add(silent ? "/qn" : "/qb-!");
        start.ArgumentList.Add("/norestart");
        start.ArgumentList.Add("/l*v");
        start.ArgumentList.Add(log);
        using var process = Process.Start(start) ?? throw new Win32Exception("Windows Installer did not start.");
        process.WaitForExit();
        return process.ExitCode;
    }

    private static bool IsGraphPilotRunning()
    {
        var processes = Process.GetProcessesByName("GraphPilot");
        foreach (var process in processes)
        {
            process.Dispose();
        }

        return processes.Length > 0;
    }

    private static void StartGraphPilot(string exe, string folder)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = folder });
        }
        catch (Win32Exception ex)
        {
            Show($"GraphPilot is installed but did not start: {ex.Message}\n\nStart it from the Start menu.", MbOk | MbIconInformation);
        }
    }

    private static void TryDeleteFolder(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A leftover copy of the package in %TEMP% is harmless; Windows' storage clean-up removes it.
        }
    }

    private static string VersionText()
    {
        var version = typeof(Program).Assembly.GetName().Version ?? new Version(0, 0, 0);
        return string.Create(CultureInfo.InvariantCulture, $"{version.Major}.{version.Minor}.{version.Build}");
    }

    private static int Show(string text, uint type) => MessageBox(0, text, Caption, type | MbSetForeground);

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint owner, string text, string caption, uint type);
}
