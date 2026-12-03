// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Core.Actions;
using GraphPilot.Core.Models;
using GraphPilot.Core.Settings;
using GraphPilot.Presentation.ViewModels;

namespace GraphPilot.Presentation.Services;

/// <summary>File pickers and dialogs, implemented by the UI layer.</summary>
public interface IDialogService
{
    /// <summary>Asks where to save a file; returns the chosen path, or null when cancelled.</summary>
    Task<string?> PickSaveLocationAsync(string suggestedName, string fileTypeLabel, string extension);

    /// <summary>Asks a question and returns true when the user chooses <paramref name="primaryButton"/>.</summary>
    Task<bool> ConfirmAsync(string title, string message, string primaryButton, string closeButton = "Cancel");

    /// <summary>Asks for one or more text values. Returns them in field order, or null when cancelled.</summary>
    Task<IReadOnlyList<string>?> PromptAsync(TextPrompt prompt);
}

/// <summary>One text box in a <see cref="TextPrompt"/>.</summary>
public sealed record PromptField(string Label, string Value = "", string Placeholder = "", int MaxLength = 0, bool Required = false);

/// <summary>
/// A dialog with text boxes. <paramref name="Validate"/> receives the values and returns a problem to show
/// (keeping the dialog open), or null to accept them.
/// </summary>
public sealed record TextPrompt(
    string Title,
    string Message,
    string PrimaryButton,
    IReadOnlyList<PromptField> Fields,
    Func<IReadOnlyList<string>, string?>? Validate = null);

/// <summary>Opens folders, files and web links using the Windows shell.</summary>
public interface IShellService
{
    /// <summary>Opens an HTTPS link on an allow-listed Microsoft host in the default browser. Returns false if refused.</summary>
    bool OpenUri(Uri uri);

    void OpenFolder(string path);

    void RevealFile(string path);
}

/// <summary>In-app navigation that view models can request.</summary>
public interface INavigationService
{
    void ShowAction(BulkActionKind kind, IReadOnlyList<ManagedDeviceInfo> devices);

    void ShowDevices();

    /// <summary>Shows a shipped document (notices, dependencies, privacy) in the in-app viewer.</summary>
    void ShowDocument(AppDocument document);

    /// <summary>Reopens a task from the Tasks page, with its results and status checks as they are now.</summary>
    void ShowTask(ActionViewModel task);

    void GoBack();
}

public interface IClipboardService
{
    void SetText(string text);
}

public interface IThemeService
{
    void Apply(AppTheme theme);
}

public enum StatusSeverity
{
    Informational,
    Success,
    Warning,
    Error,
}

/// <summary>A message shown in an InfoBar.</summary>
public sealed record StatusMessage(StatusSeverity Severity, string Title, string Message);

/// <summary>Writes exported text files (UTF-8 with BOM so Excel and Windows PowerShell 5.1 read them correctly).</summary>
public static class ExportWriter
{
    private static readonly System.Text.UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);

    public static async Task<string?> SaveAsync(IDialogService dialogs, string suggestedName, string label, string extension, string content)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        var path = await dialogs.PickSaveLocationAsync(suggestedName, label, extension).ConfigureAwait(true);
        if (path is null)
        {
            return null;
        }

        await File.WriteAllTextAsync(path, content, Utf8WithBom).ConfigureAwait(true);
        return path;
    }
}
