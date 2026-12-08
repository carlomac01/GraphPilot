// Copyright (c) 2026 Carlo Cunanan.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace GraphPilot.Installer;

/// <summary>
/// Builds GraphPilot's .msi from a published app folder.
/// Usage: MsiBuilder --source &lt;folder&gt; --output &lt;file.msi&gt; --version 1.2.3 --icon &lt;file.ico&gt; --platform x64|arm64
/// </summary>
/// <remarks>
/// The package installs per user by default (no administrator rights; %LOCALAPPDATA%\Programs\GraphPilot), and per
/// machine when run with ALLUSERS=1 MSIINSTALLPERUSER="" (for example from Intune). It adds a Start menu shortcut,
/// appears in Settings > Apps, replaces older versions (and the other architecture's build of the same version), and
/// refuses to downgrade. Settings, the sign-in cache and logs in %LOCALAPPDATA%\GraphPilot are never touched.
/// </remarks>
internal static class Program
{
    private const string ProductName = "GraphPilot";
    private const string Manufacturer = "Carlo Cunanan";
    private const string ProjectUrl = "https://github.com/carlomac01/GraphPilot";

    /// <summary>Shared by every GraphPilot package, for ever: this is how a new version finds the old one.</summary>
    private static readonly Guid UpgradeCode = new("A549390E-AFD4-4E2B-BDCE-762089AF1DFE");

    /// <summary>Namespace for the name-based product and component codes.</summary>
    private static readonly Guid IdNamespace = new("e261fd7e-850c-4251-b961-f8303f576942");

    private static int Main(string[] args)
    {
        try
        {
            if (args.Length > 0 && args[0].Equals("bundle", StringComparison.OrdinalIgnoreCase))
            {
                // MsiBuilder bundle --setup <GraphPilot-Setup.exe> --msi <file.msi> --output <Setup.exe>
                var bundle = ParseArguments(args[1..], "--setup", "--msi", "--output");
                Payload.Append(bundle["--setup"], bundle["--msi"], bundle["--output"]);
                Console.WriteLine($"Wrote {bundle["--output"]}.");
                return 0;
            }

            var options = ParseArguments(args, "--source", "--output", "--version", "--icon", "--platform");
            Build(options["--source"], options["--output"], options["--version"], options["--icon"], options["--platform"]);
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException or KeyNotFoundException)
        {
            Console.Error.WriteLine($"MsiBuilder: {ex.Message}");
            return 1;
        }
    }

    private static Dictionary<string, string> ParseArguments(string[] args, params string[] required)
    {
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i + 1 < args.Length; i += 2)
        {
            options[args[i]] = args[i + 1];
        }

        foreach (var name in required)
        {
            if (!options.ContainsKey(name))
            {
                throw new ArgumentException($"Missing {name}. Usage: MsiBuilder --source <folder> --output <file.msi> --version 1.2.3 --icon <file.ico> --platform x64|arm64, or MsiBuilder bundle --setup <exe> --msi <file.msi> --output <exe>");
            }
        }

        return options;
    }

    private static void Build(string source, string output, string version, string icon, string platform)
    {
        source = Path.GetFullPath(source);
        output = Path.GetFullPath(output);
        if (!File.Exists(Path.Combine(source, "GraphPilot.exe")))
        {
            throw new ArgumentException($"{source} has no GraphPilot.exe; publish the app first.");
        }

        if (!StableIds.IsValidProductVersion(version))
        {
            throw new ArgumentException($"'{version}' is not a valid Windows Installer version (major.minor.build, at most 255.255.65535).");
        }

        var template = platform.ToLowerInvariant() switch
        {
            "x64" => "x64;1033",
            "arm64" => "Arm64;1033",
            _ => throw new ArgumentException($"Unknown platform '{platform}'; use x64 or arm64."),
        };
        platform = platform.ToLowerInvariant();

        var work = Path.Combine(Path.GetTempPath(), "GraphPilot-msi-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        try
        {
            var layout = Layout.Read(source);
            var cabinet = CreateCabinet(layout, work);
            if (File.Exists(output))
            {
                File.Delete(output);
            }

            using (var db = new MsiDatabase(output))
            {
                CreateTables(db);
                AddProperties(db, version, platform);
                AddDirectoriesFilesAndComponents(db, layout, platform, version);
                AddShortcutAndIcon(db, layout, icon);
                AddUpgradeAndConditions(db, version);
                AddSequences(db);
                db.Insert("Media", ["DiskId", "LastSequence", "Cabinet"], 1, layout.Files.Count, "#product.cab");
                db.Insert("_Streams", ["Name", "Data"], "product.cab", new StreamFromFile(cabinet));
                db.SetSummary(new Dictionary<uint, object>
                {
                    [2] = "Installation Database",
                    [3] = $"{ProductName} {version}",
                    [4] = Manufacturer,
                    [5] = "Installer, Intune, Microsoft Graph",
                    [6] = $"Installs {ProductName} {version}, an open-source app for Intune administrators.",
                    [7] = template,
                    [9] = StableIds.Braced(Guid.NewGuid()), // package code: unique for every build
                    [12] = DateTime.UtcNow,
                    [13] = DateTime.UtcNow,
                    [14] = 500, // Windows Installer 5.0 schema
                    [15] = 2 | 8, // compressed files; no elevation needed for a per-user install
                    [18] = "GraphPilot MsiBuilder",
                    [19] = 2, // read-only recommended
                });
                db.Commit();
            }

            Console.WriteLine($"Wrote {output} ({layout.Files.Count} files, {new FileInfo(output).Length / 1024 / 1024} MB).");
        }
        finally
        {
            Directory.Delete(work, recursive: true);
        }
    }

    private static void CreateTables(MsiDatabase db)
    {
        string[] tables =
        [
            "CREATE TABLE `Property` (`Property` CHAR(72) NOT NULL, `Value` LONGCHAR NOT NULL LOCALIZABLE PRIMARY KEY `Property`)",
            "CREATE TABLE `Directory` (`Directory` CHAR(72) NOT NULL, `Directory_Parent` CHAR(72), `DefaultDir` CHAR(255) NOT NULL LOCALIZABLE PRIMARY KEY `Directory`)",
            "CREATE TABLE `Component` (`Component` CHAR(72) NOT NULL, `ComponentId` CHAR(38), `Directory_` CHAR(72) NOT NULL, `Attributes` SHORT NOT NULL, `Condition` CHAR(255), `KeyPath` CHAR(72) PRIMARY KEY `Component`)",
            "CREATE TABLE `Feature` (`Feature` CHAR(38) NOT NULL, `Feature_Parent` CHAR(38), `Title` CHAR(64) LOCALIZABLE, `Description` CHAR(255) LOCALIZABLE, `Display` SHORT, `Level` SHORT NOT NULL, `Directory_` CHAR(72), `Attributes` SHORT NOT NULL PRIMARY KEY `Feature`)",
            "CREATE TABLE `FeatureComponents` (`Feature_` CHAR(38) NOT NULL, `Component_` CHAR(72) NOT NULL PRIMARY KEY `Feature_`, `Component_`)",
            "CREATE TABLE `File` (`File` CHAR(72) NOT NULL, `Component_` CHAR(72) NOT NULL, `FileName` CHAR(255) NOT NULL LOCALIZABLE, `FileSize` LONG NOT NULL, `Version` CHAR(72), `Language` CHAR(20), `Attributes` SHORT, `Sequence` LONG NOT NULL PRIMARY KEY `File`)",
            "CREATE TABLE `Media` (`DiskId` SHORT NOT NULL, `LastSequence` LONG NOT NULL, `DiskPrompt` CHAR(64) LOCALIZABLE, `Cabinet` CHAR(255), `VolumeLabel` CHAR(32), `Source` CHAR(72) PRIMARY KEY `DiskId`)",
            "CREATE TABLE `Shortcut` (`Shortcut` CHAR(72) NOT NULL, `Directory_` CHAR(72) NOT NULL, `Name` CHAR(128) NOT NULL LOCALIZABLE, `Component_` CHAR(72) NOT NULL, `Target` CHAR(72) NOT NULL, `Arguments` CHAR(255), `Description` CHAR(255) LOCALIZABLE, `Hotkey` SHORT, `Icon_` CHAR(72), `IconIndex` SHORT, `ShowCmd` SHORT, `WkDir` CHAR(72) PRIMARY KEY `Shortcut`)",
            "CREATE TABLE `Icon` (`Name` CHAR(72) NOT NULL, `Data` OBJECT NOT NULL PRIMARY KEY `Name`)",
            "CREATE TABLE `Upgrade` (`UpgradeCode` CHAR(38) NOT NULL, `VersionMin` CHAR(20), `VersionMax` CHAR(20), `Language` CHAR(255), `Attributes` LONG NOT NULL, `Remove` CHAR(255), `ActionProperty` CHAR(72) NOT NULL PRIMARY KEY `UpgradeCode`, `VersionMin`, `VersionMax`, `Language`, `Attributes`)",
            "CREATE TABLE `LaunchCondition` (`Condition` CHAR(255) NOT NULL, `Description` CHAR(255) NOT NULL LOCALIZABLE PRIMARY KEY `Condition`)",
            "CREATE TABLE `CustomAction` (`Action` CHAR(72) NOT NULL, `Type` SHORT NOT NULL, `Source` CHAR(72), `Target` CHAR(255) PRIMARY KEY `Action`)",
            "CREATE TABLE `InstallExecuteSequence` (`Action` CHAR(72) NOT NULL, `Condition` CHAR(255), `Sequence` SHORT PRIMARY KEY `Action`)",
            "CREATE TABLE `InstallUISequence` (`Action` CHAR(72) NOT NULL, `Condition` CHAR(255), `Sequence` SHORT PRIMARY KEY `Action`)",
        ];
        foreach (var sql in tables)
        {
            db.Execute(sql);
        }
    }

    private static void AddProperties(MsiDatabase db, string version, string platform)
    {
        var properties = new (string Name, string Value)[]
        {
            ("ProductCode", StableIds.Braced(StableIds.NameBased(IdNamespace, $"product:{platform}:{version}"))),
            ("UpgradeCode", StableIds.Braced(UpgradeCode)),
            ("ProductName", ProductName),
            ("ProductVersion", version),
            ("Manufacturer", Manufacturer),
            ("ProductLanguage", "1033"),
            // Per user by default; ALLUSERS=1 MSIINSTALLPERUSER="" on the command line installs for all users.
            ("ALLUSERS", "2"),
            ("MSIINSTALLPERUSER", "1"),
            ("ARPPRODUCTICON", "GraphPilot.ico"),
            ("ARPURLINFOABOUT", ProjectUrl),
            ("ARPHELPLINK", ProjectUrl + "/issues"),
            ("ARPNOMODIFY", "1"),
            ("DISABLEADVTSHORTCUTS", "1"),
            // Always copy every file. Windows Installer decides which files to copy before it removes the old version;
            // without this it skips files whose version did not change, and an upgrade then leaves them missing.
            // Safe here: the package only installs GraphPilot's own folder.
            ("REINSTALLMODE", "amus"),
            ("SecureCustomProperties", "OLDERVERSIONFOUND;NEWERVERSIONFOUND"),
        };
        foreach (var (name, value) in properties)
        {
            db.Insert("Property", ["Property", "Value"], name, value);
        }
    }

    private static void AddDirectoriesFilesAndComponents(MsiDatabase db, Layout layout, string platform, string version)
    {
        string[] directoryColumns = ["Directory", "Directory_Parent", "DefaultDir"];
        db.Insert("Directory", directoryColumns, "TARGETDIR", null, "SourceDir");
        db.Insert("Directory", directoryColumns, "ProgramFiles64Folder", "TARGETDIR", ".");
        db.Insert("Directory", directoryColumns, "ProgramMenuFolder", "TARGETDIR", ".");
        db.Insert("Directory", directoryColumns, "INSTALLFOLDER", "ProgramFiles64Folder", "GPILOT|GraphPilot");
        for (var i = 0; i < layout.Folders.Count; i++)
        {
            var folder = layout.Folders[i];
            db.Insert("Directory", directoryColumns, folder.Key, folder.ParentKey, StableIds.ShortLong('D', i, folder.Name));
        }

        db.Insert("Feature", ["Feature", "Title", "Description", "Display", "Level", "Attributes"],
            "Main", ProductName, "The GraphPilot app.", 0, 1, 0);

        for (var i = 0; i < layout.Files.Count; i++)
        {
            var file = layout.Files[i];
            var component = "c" + file.Key;
            // Component codes are stable for a version and differ between versions. An upgrade removes the old version
            // completely before installing (RemoveExistingProducts before InstallInitialize); if the codes were shared,
            // Windows Installer would skip files whose version had not changed and then remove them with the old version.
            var componentId = StableIds.Braced(StableIds.NameBased(IdNamespace, $"component:{platform}:{version}:{file.RelativePath.ToLowerInvariant()}"));
            // 256: 64-bit component. The file is the component's key path.
            db.Insert("Component", ["Component", "ComponentId", "Directory_", "Attributes", "KeyPath"],
                component, componentId, file.FolderKey, 256, file.Key);
            db.Insert("FeatureComponents", ["Feature_", "Component_"], "Main", component);
            db.Insert("File", ["File", "Component_", "FileName", "FileSize", "Version", "Attributes", "Sequence"],
                file.Key, component, StableIds.ShortLong('F', i, file.Name), (int)file.Size, file.Version, 0, i + 1);
        }
    }

    private static void AddShortcutAndIcon(MsiDatabase db, Layout layout, string icon)
    {
        var exe = layout.Files.Single(f => f.RelativePath.Equals("GraphPilot.exe", StringComparison.OrdinalIgnoreCase));
        db.Insert("Shortcut", ["Shortcut", "Directory_", "Name", "Component_", "Target", "Description", "WkDir"],
            "StartMenuShortcut", "ProgramMenuFolder", "GPILOT|GraphPilot", "c" + exe.Key, $"[#{exe.Key}]",
            "Query Intune devices and run bulk actions, previewed first", "INSTALLFOLDER");
        db.Insert("Icon", ["Name", "Data"], "GraphPilot.ico", new StreamFromFile(Path.GetFullPath(icon)));
    }

    private static void AddUpgradeAndConditions(MsiDatabase db, string version)
    {
        string[] columns = ["UpgradeCode", "VersionMin", "VersionMax", "Attributes", "ActionProperty"];
        var code = StableIds.Braced(UpgradeCode);
        // Older versions, and this version's other-architecture build: removed first (1 = migrate features,
        // 512 = maximum version inclusive).
        db.Insert("Upgrade", columns, code, null, version, 1 | 512, "OLDERVERSIONFOUND");
        // Newer versions: only detected (2), so the launch condition below can refuse a downgrade.
        db.Insert("Upgrade", columns, code, version, null, 2, "NEWERVERSIONFOUND");

        db.Insert("LaunchCondition", ["Condition", "Description"], "NOT NEWERVERSIONFOUND",
            "A newer version of GraphPilot is already installed. Uninstall it first if you want this version.");
        db.Insert("LaunchCondition", ["Condition", "Description"], "VersionNT64",
            "GraphPilot needs 64-bit Windows 10 or Windows 11.");

        // Records the install folder in Settings > Apps (type 51: set a property).
        db.Insert("CustomAction", ["Action", "Type", "Source", "Target"], "SetInstallLocation", 51, "ARPINSTALLLOCATION", "[INSTALLFOLDER]");
    }

    private static void AddSequences(MsiDatabase db)
    {
        (string Action, string? Condition, int Sequence)[] ui =
        [
            ("FindRelatedProducts", null, 25),
            ("LaunchConditions", null, 100),
            ("CostInitialize", null, 800),
            ("FileCost", null, 900),
            ("CostFinalize", null, 1000),
            ("MigrateFeatureStates", null, 1200),
            ("ExecuteAction", null, 1300),
        ];
        (string Action, string? Condition, int Sequence)[] execute =
        [
            ("FindRelatedProducts", null, 25),
            ("LaunchConditions", null, 100),
            ("ValidateProductID", null, 700),
            ("CostInitialize", null, 800),
            ("FileCost", null, 900),
            ("CostFinalize", null, 1000),
            ("SetInstallLocation", null, 1001),
            ("MigrateFeatureStates", null, 1200),
            ("InstallValidate", null, 1400),
            // Remove the old version completely before installing: simple and reliable for a self-contained app.
            ("RemoveExistingProducts", null, 1410),
            ("InstallInitialize", null, 1500),
            ("ProcessComponents", null, 1600),
            ("UnpublishFeatures", null, 1800),
            ("RemoveShortcuts", null, 3200),
            ("RemoveFiles", null, 3500),
            ("RemoveFolders", null, 3600),
            ("CreateFolders", null, 3700),
            ("InstallFiles", null, 4000),
            ("CreateShortcuts", null, 4500),
            ("RegisterUser", null, 6000),
            ("RegisterProduct", null, 6100),
            ("PublishFeatures", null, 6300),
            ("PublishProduct", null, 6400),
            ("InstallFinalize", null, 6600),
        ];
        foreach (var step in ui)
        {
            db.Insert("InstallUISequence", ["Action", "Condition", "Sequence"], step.Action, step.Condition, step.Sequence);
        }

        foreach (var step in execute)
        {
            db.Insert("InstallExecuteSequence", ["Action", "Condition", "Sequence"], step.Action, step.Condition, step.Sequence);
        }
    }

    /// <summary>Compresses every file into one cabinet, in File-table order, with makecab (part of Windows).</summary>
    private static string CreateCabinet(Layout layout, string work)
    {
        var ddf = new StringBuilder();
        ddf.AppendLine(".OPTION EXPLICIT");
        ddf.AppendLine(".Set CabinetNameTemplate=product.cab");
        ddf.AppendLine(CultureInfo.InvariantCulture, $".Set DiskDirectoryTemplate=\"{work}\"");
        ddf.AppendLine(".Set Cabinet=on");
        ddf.AppendLine(".Set Compress=on");
        ddf.AppendLine(".Set CompressionType=LZX");
        ddf.AppendLine(".Set CompressionMemory=21");
        ddf.AppendLine(".Set MaxDiskSize=0");
        ddf.AppendLine(".Set CabinetFileCountThreshold=0");
        ddf.AppendLine(".Set FolderFileCountThreshold=0");
        ddf.AppendLine(".Set FolderSizeThreshold=0");
        ddf.AppendLine(".Set MaxCabinetSize=0");
        ddf.AppendLine(".Set UniqueFiles=on");
        ddf.AppendLine(CultureInfo.InvariantCulture, $".Set InfFileName=\"{Path.Combine(work, "cab.inf")}\"");
        ddf.AppendLine(CultureInfo.InvariantCulture, $".Set RptFileName=\"{Path.Combine(work, "cab.rpt")}\"");
        foreach (var file in layout.Files)
        {
            ddf.AppendLine(CultureInfo.InvariantCulture, $"\"{file.FullPath}\" {file.Key}");
        }

        var ddfPath = Path.Combine(work, "product.ddf");
        File.WriteAllText(ddfPath, ddf.ToString(), Encoding.Default);

        var makecab = Path.Combine(Environment.SystemDirectory, "makecab.exe");
        var start = new ProcessStartInfo(makecab)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            WorkingDirectory = work,
        };
        start.ArgumentList.Add("/F");
        start.ArgumentList.Add(ddfPath);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("makecab did not start.");
        var log = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        var cabinet = Path.Combine(work, "product.cab");
        if (process.ExitCode != 0 || !File.Exists(cabinet))
        {
            throw new InvalidOperationException($"makecab failed (exit code {process.ExitCode}):{Environment.NewLine}{log}");
        }

        return cabinet;
    }
}

/// <summary>The published app folder, as Windows Installer folders and files.</summary>
internal sealed class Layout
{
    public sealed record Folder(string Key, string ParentKey, string Name);

    public sealed record FileEntry(string Key, string FolderKey, string Name, string RelativePath, string FullPath, long Size, string? Version);

    public List<Folder> Folders { get; } = [];

    public List<FileEntry> Files { get; } = [];

    public static Layout Read(string root)
    {
        var layout = new Layout();
        layout.AddFolder(root, root, "INSTALLFOLDER");
        return layout;
    }

    private void AddFolder(string root, string path, string key)
    {
        foreach (var file in Directory.GetFiles(path).Order(StringComparer.OrdinalIgnoreCase))
        {
            var info = new FileInfo(file);
            if (info.Length > int.MaxValue)
            {
                throw new InvalidOperationException($"{file} is too large for a Windows Installer package.");
            }

            Files.Add(new FileEntry(
                "f" + (Files.Count + 1).ToString("D5", CultureInfo.InvariantCulture),
                key,
                info.Name,
                Path.GetRelativePath(root, file),
                info.FullName,
                info.Length,
                FileVersionOf(info)));
        }

        foreach (var folder in Directory.GetDirectories(path).Order(StringComparer.OrdinalIgnoreCase))
        {
            var folderKey = "d" + (Folders.Count + 1).ToString("D5", CultureInfo.InvariantCulture);
            Folders.Add(new Folder(folderKey, key, Path.GetFileName(folder)));
            AddFolder(root, folder, folderKey);
        }
    }

    /// <summary>The four-part file version of a .dll or .exe, or null for files without one.</summary>
    private static string? FileVersionOf(FileInfo file)
    {
        if (!file.Extension.Equals(".dll", StringComparison.OrdinalIgnoreCase) && !file.Extension.Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var info = FileVersionInfo.GetVersionInfo(file.FullName);
        return info.FileMajorPart + info.FileMinorPart + info.FileBuildPart + info.FilePrivatePart == 0
            ? null
            : string.Create(CultureInfo.InvariantCulture, $"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}.{info.FilePrivatePart}");
    }
}
