// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using GraphPilot.Core;
using GraphPilot.Core.Actions;
using GraphPilot.Core.Auth;
using GraphPilot.Core.Models;
using GraphPilot.Core.Settings;
using GraphPilot.Presentation.Services;
using GraphPilot.Presentation.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace GraphPilot.Core.Tests;

internal sealed class TempFolder : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "GraphPilotTests", Guid.NewGuid().ToString("N"));

    public TempFolder() => Directory.CreateDirectory(Path);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Best effort.
        }
    }
}

internal sealed class MemorySettings(AppSettings? initial = null) : ISettingsStore
{
    public AppSettings Current { get; private set; } = initial ?? new AppSettings();

    public int Saves { get; private set; }

    public bool Save(AppSettings settings)
    {
        Current = settings.Sanitised();
        Saves++;
        return true;
    }
}

internal sealed class FakeUi : IDialogService, IShellService, IClipboardService, IThemeService, INavigationService
{
    public bool ConfirmResult { get; set; } = true;

    public string? SavePath { get; set; }

    public List<string> Calls { get; } = [];

    public AppTheme? Theme { get; private set; }

    public string? Clipboard { get; private set; }

    public Task<string?> PickSaveLocationAsync(string suggestedName, string fileTypeLabel, string extension) => Task.FromResult(SavePath);

    public Task<bool> ConfirmAsync(string title, string message, string primaryButton, string closeButton = "Cancel")
    {
        Calls.Add($"confirm:{title}");
        return Task.FromResult(ConfirmResult);
    }

    /// <summary>Answers for the next prompts, in order; null cancels. Validation runs like the real dialog.</summary>
    public Queue<IReadOnlyList<string>?> PromptAnswers { get; } = new();

    public List<string> PromptErrors { get; } = [];

    public Task<IReadOnlyList<string>?> PromptAsync(TextPrompt prompt)
    {
        Calls.Add($"prompt:{prompt.Title}");
        var answer = PromptAnswers.Count > 0 ? PromptAnswers.Dequeue() : null;
        if (answer is not null && prompt.Validate?.Invoke(answer) is { } problem)
        {
            PromptErrors.Add(problem);
            return Task.FromResult<IReadOnlyList<string>?>(null);
        }

        return Task.FromResult(answer);
    }

    public bool OpenUri(Uri uri)
    {
        Calls.Add($"uri:{uri}");
        return true;
    }

    public void OpenFolder(string path) => Calls.Add($"folder:{path}");

    public void RevealFile(string path) => Calls.Add($"reveal:{path}");

    public void SetText(string text) => Clipboard = text;

    public void Apply(AppTheme theme) => Theme = theme;

    public void ShowAction(BulkActionKind kind, IReadOnlyList<ManagedDeviceInfo> devices) => Calls.Add($"action:{kind}:{devices.Count}");

    public void ShowDevices() => Calls.Add("devices");

    public void ShowDocument(AppDocument document) => Calls.Add($"doc:{document.FileName}");

    public void ShowTask(ActionViewModel task) => Calls.Add($"task:{task.Kind}");

    public void GoBack() => Calls.Add("back");
}

public class SettingsStoreTests
{
    [Fact]
    public void RoundTripsAndSanitisesValues()
    {
        using var temp = new TempFolder();
        var paths = new AppPaths(temp.Path);
        var store = new SettingsStore(paths);

        Assert.True(store.Save(new AppSettings { Theme = AppTheme.Dark, Concurrency = 99, TenantId = "contoso.onmicrosoft.com", ClientId = "not-a-guid" }));

        var reloaded = new SettingsStore(paths).Current;
        Assert.Equal(AppTheme.Dark, reloaded.Theme);
        Assert.Equal(AppSettings.MaxConcurrency, reloaded.Concurrency);
        Assert.Equal("contoso.onmicrosoft.com", reloaded.TenantId);
        Assert.Null(reloaded.ClientId);
        Assert.Null(reloaded.Connection);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{"Theme":"Purple","Concurrency":-5,"DefaultRoute":"Nowhere"}""")]
    public void CorruptOrHostileFileFallsBackToSafeDefaults(string content)
    {
        using var temp = new TempFolder();
        var paths = new AppPaths(temp.Path);
        File.WriteAllText(paths.SettingsFile, content);

        var settings = new SettingsStore(paths).Current;

        Assert.Equal(AppTheme.System, settings.Theme);
        Assert.InRange(settings.Concurrency, AppSettings.MinConcurrency, AppSettings.MaxConcurrency);
        Assert.Equal(ActionRoute.RunInApp, settings.DefaultRoute);
    }

    [Fact]
    public void MissingValuesKeepTheirDefaults()
    {
        using var temp = new TempFolder();
        var paths = new AppPaths(temp.Path);
        File.WriteAllText(paths.SettingsFile, """{"Theme":"Dark"}""");

        var settings = new SettingsStore(paths).Current;

        Assert.Equal(AppTheme.Dark, settings.Theme);
        Assert.Equal(new AppSettings().Concurrency, settings.Concurrency);
        Assert.Equal(ActionRoute.RunInApp, settings.DefaultRoute);
    }

    [Fact]
    public void OversizedFileIsIgnored()
    {
        using var temp = new TempFolder();
        var paths = new AppPaths(temp.Path);
        File.WriteAllText(paths.SettingsFile, new string(' ', 70 * 1024));
        Assert.Equal(new AppSettings(), new SettingsStore(paths).Current);
    }

    [Fact]
    public void DataDirectoryOverrideIsHonoured()
    {
        using var temp = new TempFolder();
        Assert.StartsWith(temp.Path, new AppPaths(temp.Path).SettingsFile, StringComparison.OrdinalIgnoreCase);
    }
}

public class ViewModelTests
{
    private static (Session Session, TempFolder Temp) DemoSession()
    {
        var temp = new TempFolder();
        var auth = new MsalAuthService(Path.Combine(temp.Path, "auth"), NullLogger<MsalAuthService>.Instance);
        return (new Session(auth, NullLoggerFactory.Instance), temp);
    }

    [Fact]
    public async Task ActionUsesSettingsForRouteAndConcurrencyAndSignalsDataChange()
    {
        var (session, temp) = DemoSession();
        using (temp)
        using (session)
        {
            await session.UseDemoAsync();
            var devices = (await session.Gateway!.ListManagedDevicesAsync(null, TestContext.Current.CancellationToken))
                .Where(d => d.Platform == DevicePlatform.Windows).Take(10).ToList();
            var settings = new MemorySettings(new AppSettings { DefaultRoute = ActionRoute.PowerShell, Concurrency = 2 });
            var ui = new FakeUi();
            var vm = new ActionViewModel(session, ui, ui, ui, ui, settings, new TaskHistory(), NullLogger<ActionViewModel>.Instance) { CheckAutomaticallyAfterRun = false };

            await vm.LoadAsync(BulkActionKind.Rename, devices);
            vm.TemplateText = "PC-{serial}";

            Assert.Equal(1, vm.RouteIndex);
            Assert.Equal(10, vm.Plan!.ChangeCount);
            Assert.Contains("setDeviceName", vm.ScriptText, StringComparison.Ordinal);
            Assert.Contains("2 request(s)", vm.ConcurrencyText, StringComparison.Ordinal);
            Assert.False(vm.RunCommand.CanExecute(null));

            vm.IsConfirmed = true;
            var before = session.DataVersion;
            await vm.RunCommand.ExecuteAsync(null);

            Assert.True(vm.HasRun);
            Assert.Equal(10, vm.ResultRows.Count(r => r.Result.Outcome == ItemOutcome.Succeeded));
            Assert.True(session.DataVersion > before);
            Assert.False(vm.CanEdit);
        }
    }

    [Fact]
    public async Task MappingModeAndCategoryIndexDriveThePlan()
    {
        var (session, temp) = DemoSession();
        using (temp)
        using (session)
        {
            await session.UseDemoAsync();
            var devices = (await session.Gateway!.ListManagedDevicesAsync(null, TestContext.Current.CancellationToken)).Take(3).ToList();
            var ui = new FakeUi();
            var vm = new ActionViewModel(session, ui, ui, ui, ui, new MemorySettings(), new TaskHistory(), NullLogger<ActionViewModel>.Instance);

            await vm.LoadAsync(BulkActionKind.Rename, devices);
            vm.RenameModeIndex = 1;
            vm.MappingText = $"{devices[0].SerialNumber},Spare-01";
            Assert.True(vm.UseMapping);
            Assert.Single(vm.PlanRows);

            var category = new ActionViewModel(session, ui, ui, ui, ui, new MemorySettings(), new TaskHistory(), NullLogger<ActionViewModel>.Instance);
            await category.LoadAsync(BulkActionKind.SetCategory, devices);
            Assert.True(category.Categories.Count > 0);
            Assert.Null(category.Plan);
            category.SelectedCategoryIndex = 0;
            Assert.NotNull(category.Plan);
            Assert.Equal(category.Categories[0], category.Plan!.TargetCategory);
        }
    }

    [Fact]
    public async Task SettingsChangesAreSavedAndApplied()
    {
        var (session, temp) = DemoSession();
        using (temp)
        using (session)
        {
            var settings = new MemorySettings(new AppSettings { TenantId = "contoso.onmicrosoft.com", ClientId = Guid.NewGuid().ToString() });
            var ui = new FakeUi();
            var connection = new ConnectionViewModel(session, settings, ui, ui, ui, NullLogger<ConnectionViewModel>.Instance);
            var vm = new SettingsViewModel(settings, ui, ui, ui, session, connection, new AppPaths(temp.Path));
            Assert.Equal(0, settings.Saves);

            vm.SelectedThemeIndex = (int)AppTheme.Dark;
            vm.ConcurrencyIndex = 0;
            vm.DefaultRouteIndex = (int)ActionRoute.AdminCenter;

            Assert.Equal(AppTheme.Dark, ui.Theme);
            Assert.Equal(AppTheme.Dark, settings.Current.Theme);
            Assert.Equal(1, settings.Current.Concurrency);
            Assert.Equal(ActionRoute.AdminCenter, settings.Current.DefaultRoute);

            await vm.ForgetTenantCommand.ExecuteAsync(null);
            Assert.Null(settings.Current.TenantId);
            Assert.Equal(string.Empty, connection.TenantId);
            Assert.False(vm.HasSavedTenant);
        }
    }

    [Fact]
    public async Task ForgetTenantDoesNothingWhenNotConfirmed()
    {
        var (session, temp) = DemoSession();
        using (temp)
        using (session)
        {
            var settings = new MemorySettings(new AppSettings { TenantId = "contoso.onmicrosoft.com" });
            var ui = new FakeUi { ConfirmResult = false };
            var connection = new ConnectionViewModel(session, settings, ui, ui, ui, NullLogger<ConnectionViewModel>.Instance);
            var vm = new SettingsViewModel(settings, ui, ui, ui, session, connection, new AppPaths(temp.Path));

            await vm.ForgetTenantCommand.ExecuteAsync(null);

            Assert.Equal("contoso.onmicrosoft.com", settings.Current.TenantId);
        }
    }

    [Fact]
    public async Task DevicesLoadFilterSelectAndOpenAction()
    {
        var (session, temp) = DemoSession();
        using (temp)
        using (session)
        {
            var ui = new FakeUi();
            var vm = new DevicesViewModel(session, ui, ui, NullLogger<DevicesViewModel>.Instance);
            Assert.Equal("Not connected", vm.CountText);

            await session.UseDemoAsync();
            await vm.RefreshAsync();
            Assert.Equal(277, vm.Rows.Count);

            vm.SearchText = "iPad";
            Assert.All(vm.Rows, r => Assert.Contains("iPad", r.Model, StringComparison.Ordinal));
            vm.SelectAllShownCommand.Execute(null);
            Assert.Equal(vm.Rows.Count, vm.CheckedCount);

            vm.SyncCommand.Execute(null);
            Assert.Contains($"action:Sync:{vm.Rows.Count}", ui.Calls);
        }
    }

    [Fact]
    public async Task ConnectionValidationErrorsNeverReachSignIn()
    {
        var (session, temp) = DemoSession();
        using (temp)
        using (session)
        {
            var ui = new FakeUi();
            var vm = new ConnectionViewModel(session, new MemorySettings(), ui, ui, ui, NullLogger<ConnectionViewModel>.Instance)
            {
                TenantId = "contoso.onmicrosoft.com",
                ClientId = "not-a-guid",
            };

            await vm.SignInCommand.ExecuteAsync(null);

            Assert.True(vm.HasError);
            Assert.Contains("client", vm.ErrorText, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(ConnectionState.Disconnected, session.State);
        }
    }
}

public class AppDocumentTests
{
    [Theory]
    [InlineData("PRIVACY.md", "PRIVACY.md")]
    [InlineData("./THIRD-PARTY-NOTICES.md#fonts", "THIRD-PARTY-NOTICES.md")]
    [InlineData("DEPENDENCIES.md", "DEPENDENCIES.md")]
    public void MapsShippedDocumentLinks(string link, string expected) => Assert.Equal(expected, AppDocument.FromLink(link)?.FileName);

    [Theory]
    [InlineData("https://example.com/PRIVACY.md")]
    [InlineData("../secret.txt")]
    [InlineData("")]
    public void IgnoresOtherLinks(string link) => Assert.Null(AppDocument.FromLink(link));
}
