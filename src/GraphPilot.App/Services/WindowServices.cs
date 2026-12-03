// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

// Structure adapted from CombPilot (same author, Apache-2.0): WindowContext, DialogService, ShellService, ThemeService.

using System.Diagnostics;
using GraphPilot.Core.Actions;
using GraphPilot.Core.Models;
using GraphPilot.Core.Settings;
using GraphPilot.Presentation.Services;
using GraphPilot.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel.DataTransfer;

namespace GraphPilot.App.Services;

/// <summary>Gives UI services access to the main window once it exists.</summary>
public sealed class WindowContext
{
    private MainWindow? _window;

    public MainWindow Window => _window ?? throw new InvalidOperationException("The main window has not been created.");

    public void Attach(MainWindow window) => _window = window;

    public XamlRoot XamlRoot => Window.Content.XamlRoot;

    public ElementTheme ActualTheme => ((FrameworkElement)Window.Content).ActualTheme;

    public void ShowFatalError(Exception exception)
    {
        if (_window is null)
        {
            return;
        }

        _window.DispatcherQueue.TryEnqueue(async () =>
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Something went wrong",
                Content = "GraphPilot hit an unexpected problem. Details were written to the Activity page and the log file. " +
                          "You can keep working, but consider restarting the app.\n\n" + exception.Message,
                CloseButtonText = "OK",
                DefaultButton = ContentDialogButton.Close,
                RequestedTheme = ActualTheme,
            };
            try
            {
                await dialog.ShowAsync();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                // Another dialog is already open; the log still has the details.
            }
        });
    }
}

public sealed class DialogService(WindowContext context) : IDialogService
{
    public async Task<string?> PickSaveLocationAsync(string suggestedName, string fileTypeLabel, string extension)
    {
        var picker = new FileSavePicker(context.Window.AppWindow.Id)
        {
            SuggestedFileName = Path.GetFileNameWithoutExtension(suggestedName),
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            DefaultFileExtension = extension,
        };
        picker.FileTypeChoices.Add(fileTypeLabel, [extension]);
        var result = await picker.PickSaveFileAsync();
        return result?.Path;
    }

    public async Task<bool> ConfirmAsync(string title, string message, string primaryButton, string closeButton = "Cancel")
    {
        var dialog = new ContentDialog
        {
            XamlRoot = context.XamlRoot,
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = primaryButton,
            CloseButtonText = closeButton,
            DefaultButton = ContentDialogButton.Close,
            RequestedTheme = context.ActualTheme,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    public async Task<IReadOnlyList<string>?> PromptAsync(TextPrompt prompt)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var panel = new StackPanel { Spacing = 12, MinWidth = 360 };
        if (!string.IsNullOrWhiteSpace(prompt.Message))
        {
            panel.Children.Add(new TextBlock { Text = prompt.Message, TextWrapping = TextWrapping.Wrap });
        }

        var boxes = prompt.Fields.Select(field =>
        {
            var box = new TextBox
            {
                Header = field.Label,
                Text = field.Value,
                PlaceholderText = field.Placeholder,
                MaxLength = field.MaxLength,
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, field.Label);
            panel.Children.Add(box);
            return box;
        }).ToList();

        var error = new TextBlock { Visibility = Visibility.Collapsed };
        if (Application.Current.Resources.TryGetValue("ErrorTextStyle", out var style) && style is Style errorStyle)
        {
            error.Style = errorStyle;
        }

        Microsoft.UI.Xaml.Automation.AutomationProperties.SetLiveSetting(error, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Assertive);
        panel.Children.Add(error);

        var dialog = new ContentDialog
        {
            XamlRoot = context.XamlRoot,
            Title = prompt.Title,
            Content = panel,
            PrimaryButtonText = prompt.PrimaryButton,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            RequestedTheme = context.ActualTheme,
        };

        IReadOnlyList<string> Values() => boxes.Select(b => b.Text).ToList();
        void UpdatePrimary() => dialog.IsPrimaryButtonEnabled = prompt.Fields
            .Select((field, i) => !field.Required || !string.IsNullOrWhiteSpace(boxes[i].Text))
            .All(ok => ok);

        foreach (var box in boxes)
        {
            box.TextChanged += (_, _) =>
            {
                error.Visibility = Visibility.Collapsed;
                UpdatePrimary();
            };
        }

        UpdatePrimary();
        dialog.PrimaryButtonClick += (_, args) =>
        {
            // Keep the dialog open and explain the problem instead of failing after it closes.
            if (prompt.Validate?.Invoke(Values()) is { } problem)
            {
                error.Text = problem;
                error.Visibility = Visibility.Visible;
                args.Cancel = true;
            }
        };
        dialog.Opened += (_, _) => boxes.FirstOrDefault()?.Focus(FocusState.Programmatic);

        return await dialog.ShowAsync() == ContentDialogResult.Primary ? Values() : null;
    }
}

public sealed class ShellService : IShellService
{
    /// <summary>Only Microsoft admin and documentation sites are opened from the app.</summary>
    private static readonly string[] AllowedHosts =
        ["intune.microsoft.com", "entra.microsoft.com", "learn.microsoft.com", "portal.azure.com", "status.cloud.microsoft", "github.com"];

    public bool OpenUri(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || !AllowedHosts.Any(h => uri.Host.Equals(h, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        return true;
    }

    public void OpenFolder(string path)
    {
        if (Directory.Exists(path))
        {
            var info = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
            info.ArgumentList.Add(path);
            Start(info);
        }
    }

    public void RevealFile(string path)
    {
        if (!File.Exists(path))
        {
            OpenFolder(Path.GetDirectoryName(path) ?? path);
            return;
        }

        // File names cannot contain quotation marks, so this argument cannot be broken out of.
        Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = false });
    }

    private static void Start(ProcessStartInfo info)
    {
        try
        {
            using var _ = Process.Start(info);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // No associated app, or the user cancelled.
        }
    }
}

public sealed class ClipboardService : IClipboardService
{
    public void SetText(string text)
    {
        var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
        package.SetText(text);
        Clipboard.SetContent(package);
        Clipboard.Flush();
    }
}

public sealed class ThemeService(WindowContext context) : IThemeService
{
    public void Apply(AppTheme theme)
    {
        if (context.Window.Content is FrameworkElement root)
        {
            root.RequestedTheme = theme switch
            {
                AppTheme.Light => ElementTheme.Light,
                AppTheme.Dark => ElementTheme.Dark,
                _ => ElementTheme.Default,
            };
            context.Window.UpdateTitleBarColors();
        }
    }
}

public sealed class NavigationService(WindowContext context) : INavigationService
{
    public void ShowAction(BulkActionKind kind, IReadOnlyList<ManagedDeviceInfo> devices) => context.Window.ShowAction(new ActionRequest(kind, devices));

    public void ShowDevices() => context.Window.ShowDevices();

    public void ShowDocument(AppDocument document) => context.Window.ShowDocument(document);

    public void ShowTask(ActionViewModel task) => context.Window.ShowTask(task);

    public void GoBack() => context.Window.GoBack();
}

/// <summary>Navigation parameter for the action page.</summary>
public sealed record ActionRequest(BulkActionKind Kind, IReadOnlyList<ManagedDeviceInfo> Devices);
