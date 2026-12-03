// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

// The AppDocument / DocumentViewModel design is adapted from CombPilot (same author, Apache-2.0).

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GraphPilot.Core;
using GraphPilot.Presentation.Services;

namespace GraphPilot.Presentation.ViewModels;

/// <summary>A document that ships with GraphPilot and can be read inside the app.</summary>
public sealed record AppDocument(string FileName, string Title, bool IsMarkdown)
{
    public static readonly AppDocument Licence = new("LICENSE", "Licence", false);
    public static readonly AppDocument ThirdPartyNotices = new("THIRD-PARTY-NOTICES.md", "Third-party notices", true);
    public static readonly AppDocument Privacy = new("PRIVACY.md", "Privacy statement", true);
    public static readonly AppDocument Dependencies = new("DEPENDENCIES.md", "Dependencies", true);

    public static IReadOnlyList<AppDocument> All { get; } = [Licence, ThirdPartyNotices, Privacy, Dependencies];

    /// <summary>Maps a relative link inside a document (for example "PRIVACY.md#stored") to a shipped document.</summary>
    public static AppDocument? FromLink(string? link)
    {
        if (string.IsNullOrWhiteSpace(link) || link.Contains("://", StringComparison.Ordinal))
        {
            return null;
        }

        var path = link.Split('#')[0].Replace('\\', '/');
        if (path.StartsWith("./", StringComparison.Ordinal))
        {
            path = path[2..];
        }

        if (path.StartsWith("docs/", StringComparison.OrdinalIgnoreCase))
        {
            path = path[5..];
        }

        return All.FirstOrDefault(d => string.Equals(d.FileName, path, StringComparison.OrdinalIgnoreCase));
    }

    public string FullPath(string baseDirectory) => Path.Combine(baseDirectory, FileName);
}

/// <summary>Information for the About page.</summary>
public sealed partial class AboutViewModel(INavigationService navigation) : ObservableObject
{
    public static string Version => AppInfo.Version;

    public static string ProductName => AppInfo.ProductName;

    /// <summary>True once the owner has added a LICENSE file to the build.</summary>
    public static bool HasLicence => File.Exists(AppDocument.Licence.FullPath(AppContext.BaseDirectory));

    public static string LicenceText => HasLicence
        ? "GraphPilot is open-source software. It includes third-party components under their own licences, listed in the third-party notices."
        : "GraphPilot's licence hasn't been chosen yet, so no licence is granted for this pre-release build. It includes third-party components under their own licences, listed in the third-party notices.";

    [RelayCommand]
    private void OpenLicence() => navigation.ShowDocument(AppDocument.Licence);

    [RelayCommand]
    private void OpenNotices() => navigation.ShowDocument(AppDocument.ThirdPartyNotices);

    [RelayCommand]
    private void OpenDependencies() => navigation.ShowDocument(AppDocument.Dependencies);

    [RelayCommand]
    private void OpenPrivacy() => navigation.ShowDocument(AppDocument.Privacy);
}

/// <summary>Loads a shipped document for the in-app viewer.</summary>
public sealed partial class DocumentViewModel(INavigationService navigation, IShellService shell) : ObservableObject
{
    private const long MaxDocumentBytes = 2 * 1024 * 1024;

    /// <summary>Folder the documents are read from (the application folder by default).</summary>
    public string BaseDirectory { get; init; } = AppContext.BaseDirectory;

    [ObservableProperty]
    public partial AppDocument? Document { get; private set; }

    [ObservableProperty]
    public partial string Text { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError), nameof(ErrorText))]
    public partial string? Error { get; private set; }

    public bool HasError => Error is not null;

    public string ErrorText => Error ?? string.Empty;

    public string Title => Document?.Title ?? string.Empty;

    public bool IsMarkdown => Document?.IsMarkdown == true;

    partial void OnDocumentChanged(AppDocument? value)
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(IsMarkdown));
    }

    public void Load(AppDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Document = document;
        Error = null;
        Text = string.Empty;
        var path = document.FullPath(BaseDirectory);
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                Error = document == AppDocument.Licence
                    ? "No licence file is included: GraphPilot's licence hasn't been chosen yet."
                    : $"{document.FileName} was not found in the application folder.";
                return;
            }

            if (info.Length > MaxDocumentBytes)
            {
                Error = $"{document.FileName} is too large to display.";
                return;
            }

            Text = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error = $"{document.FileName} could not be read: {ex.Message}";
        }
    }

    /// <summary>Handles a link clicked in the document: shipped documents open here, allow-listed https links in the browser.</summary>
    public void OpenLink(string link)
    {
        var target = AppDocument.FromLink(link);
        if (target is not null)
        {
            navigation.ShowDocument(target);
            return;
        }

        if (Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
        {
            shell.OpenUri(uri);
        }
    }

    /// <summary>True when a link can be followed (avoids rendering dead links as clickable).</summary>
    public static bool CanOpenLink(string? link) =>
        AppDocument.FromLink(link) is not null
        || (Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps);

    [RelayCommand]
    private void ShowInFolder()
    {
        if (Document is not null)
        {
            shell.RevealFile(Document.FullPath(BaseDirectory));
        }
    }

    [RelayCommand]
    private void GoBack() => navigation.GoBack();
}
