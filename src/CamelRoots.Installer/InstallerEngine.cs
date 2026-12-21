using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Xml;
using Microsoft.Win32;

namespace CamelRoots.Installer;

/// <summary>
/// All installer mechanics, free of any UI dependency (unit- and
/// scratch-compile-testable). Installs the Autodesk application bundle to the
/// per-user ApplicationPlugins folder — no admin rights involved anywhere.
/// Same engine as the Navisworks exporter's installer, rebranded for Revit —
/// so every BIMCamel desktop plug-in installs and uninstalls identically.
/// </summary>
public static class InstallerEngine
{
    private const string BundleFolderName = "CamelRoots.bundle";
    private const string PayloadResource = "CamelRoots.Installer.payload.zip";
    private const string UninstallKeyPath =
        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\BIMCamelCamelRoots";

    // NOTE: the Navisworks exporter's engine also cleans up a pre-0.6 Inno Setup
    // uninstall key. This plug-in has never shipped an Inno installer, so that
    // path is deliberately NOT carried over — copying it would leave dead code
    // deleting a registry key that cannot exist.

    /// <summary>Reports installer progress: 0-100 plus a status line.</summary>
    public delegate void ProgressHandler(int percent, string status);

    // Where this exe actually lives right now. A running exe cannot be
    // deleted but CAN be renamed/moved, so before touching the bundle folder
    // we evacuate ourselves to %TEMP% if we run from inside it (the copy that
    // Add/Remove Programs launches does). Assembly.Location is cached by the
    // CLR, hence tracking the path here.
    private static string _selfPath = Assembly.GetExecutingAssembly().Location;

    /// <summary>The per-user bundle install directory.</summary>
    public static string BundleDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Autodesk", "ApplicationPlugins", BundleFolderName);

    /// <summary>Whether a BIMCamel bundle is currently installed.</summary>
    public static bool IsInstalled =>
        File.Exists(Path.Combine(BundleDir, "PackageContents.xml"));

    /// <summary>The installed bundle version ("1.2.3.0"), or null.</summary>
    public static string? InstalledVersion() => BundleVersionIn(BundleDir);

    /// <summary>
    /// The version declared by the PackageContents.xml of the bundle folder at
    /// <paramref name="bundleDir"/>, or null when it is absent or unreadable.
    /// </summary>
    /// <param name="bundleDir">A *.bundle folder, installed or staged.</param>
    public static string? BundleVersionIn(string bundleDir)
    {
        var manifest = Path.Combine(bundleDir, "PackageContents.xml");
        if (!File.Exists(manifest))
        {
            return null;
        }

        try
        {
            var doc = new XmlDocument();
            doc.Load(manifest);
            var version = doc.DocumentElement?.GetAttribute("Version");
            return string.IsNullOrWhiteSpace(version) ? null : version;
        }
        catch (Exception ex) when (ex is XmlException || ex is IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether the installed bundle is strictly newer than the one in the
    /// payload — see <see cref="BundleVersion.IsNewer"/> for the exact rule.
    /// </summary>
    /// <param name="installed">Version string found in ApplicationPlugins.</param>
    /// <param name="staged">Version string of the bundle in the payload.</param>
    public static bool IsNewer(string? installed, string? staged) =>
        BundleVersion.IsNewer(installed, staged);

    /// <summary>This installer's own version, e.g. "0.6.0".</summary>
    public static string SetupVersion()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        return version == null ? "dev" : $"{version.Major}.{version.Minor}.{version.Build}";
    }

    /// <summary>
    /// The Revit releases this bundle ships add-ins for.
    ///
    /// Must stay in step with the matrix in build.yml / release.yml and the
    /// Components blocks in PackageContents.xml. A year missing here installs
    /// fine and is simply never reported as detected; a year missing from the
    /// other two ships no binary for it at all.
    /// </summary>
    public static readonly string[] SupportedYears = { "2020", "2021", "2022", "2023", "2024", "2025", "2026", "2027" };

    /// <summary>
    /// Detects which supported Revit releases are installed by probing the
    /// standard install folders for Revit.exe. The bundle ships every year and
    /// Revit loads the matching one via PackageContents.xml, so this is used to
    /// inform the user (and warn when no supported release is present).
    ///
    /// Simpler than the Navisworks equivalent, which has to probe two product
    /// flavours (Manage and Simulate) per year. Revit has one.
    /// </summary>
    public static string[] DetectRevitYears()
    {
        var found = new System.Collections.Generic.List<string>();
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        };
        foreach (var year in SupportedYears)
        {
            foreach (var root in roots)
            {
                if (string.IsNullOrEmpty(root))
                {
                    continue;
                }

                if (File.Exists(Path.Combine(root, "Autodesk", "Revit " + year, "Revit.exe")))
                {
                    found.Add(year);
                    break;
                }
            }
        }

        return found.ToArray();
    }

    /// <summary>Whether Revit is currently running.</summary>
    public static bool IsRevitRunning()
    {
        try
        {
            return Process.GetProcessesByName("Revit").Length > 0;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Installs the bundle: extracts the payload into a temp folder, swaps it
    /// into ApplicationPlugins, copies this exe in for uninstall and registers
    /// the per-user Add/Remove Programs entry. Throws with a user-readable
    /// message on failure.
    /// </summary>
    public static void Install(ProgressHandler progress)
    {
        progress(0, "Preparing…");
        var parent = Directory.GetParent(BundleDir)!.FullName;
        Directory.CreateDirectory(parent);

        var temp = Path.Combine(parent, BundleFolderName + ".installing-" + Guid.NewGuid().ToString("N"));
        try
        {
            using (var payload = OpenPayload(out var payloadSource))
            {
                progress(5, payloadSource);
                ExtractPayload(payload, temp, progress);
            }

            if (!File.Exists(Path.Combine(temp, BundleFolderName, "PackageContents.xml")))
            {
                throw new InvalidDataException(
                    "The installer payload is missing PackageContents.xml — this download looks corrupted. " +
                    "Please re-download CamelRootsSetup.exe from bimcamel.com.");
            }

            // Installing an older release over a newer one is allowed (it is how somebody rolls
            // back a bad release) but never silent: the final status line says what happened.
            var installedVersion = InstalledVersion();
            var stagedVersion = BundleVersionIn(Path.Combine(temp, BundleFolderName));
            var downgrade = IsNewer(installedVersion, stagedVersion);

            progress(85, "Removing previous version…");
            EvacuateSelfFromBundle();
            DeleteBundleDir();
            progress(90, "Moving files into place…");
            Directory.Move(Path.Combine(temp, BundleFolderName), BundleDir);

            progress(95, "Registering uninstaller…");
            CopySelfIntoBundle();
            RegisterUninstall();
            progress(100, downgrade
                ? "Done — replaced version " + installedVersion + " with the older " + stagedVersion + "."
                : "Done.");
        }
        finally
        {
            TryDeleteDirectory(temp);
        }
    }

    /// <summary>
    /// Removes the bundle and the Add/Remove Programs entry. When this exe
    /// runs from inside the bundle folder it first moves itself to %TEMP%
    /// (a running exe can be renamed, not deleted), so the folder always
    /// goes away completely.
    /// </summary>
    public static void Uninstall()
    {
        using (var key = Registry.CurrentUser.OpenSubKey(
                   Path.GetDirectoryName(UninstallKeyPath)!, writable: true))
        {
            key?.DeleteSubKeyTree("BIMCamelCamelRoots", throwOnMissingSubKey: false);
        }

        if (!Directory.Exists(BundleDir))
        {
            return;
        }

        EvacuateSelfFromBundle();
        DeleteBundleDir();
    }

    // ------------------------------------------------------------- payload

    private static Stream OpenPayload(out string source)
    {
        var embedded = Assembly.GetExecutingAssembly().GetManifestResourceStream(PayloadResource);
        if (embedded != null)
        {
            source = "Unpacking…";
            return embedded;
        }

        // Fallback for the zip-style distribution: a CamelRoots.bundle folder
        // sitting next to the exe is zipped into memory and installed the
        // same way (keeps a single code path with the same validations).
        var sibling = Path.Combine(
            Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!, BundleFolderName);
        if (Directory.Exists(sibling))
        {
            source = "Copying bundle…";
            var buffer = new MemoryStream();
            using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var file in Directory.GetFiles(sibling, "*", SearchOption.AllDirectories))
                {
                    var relative = BundleFolderName + "/" +
                        file.Substring(sibling.Length + 1).Replace('\\', '/');
                    zip.CreateEntryFromFile(file, relative);
                }
            }

            buffer.Position = 0;
            return buffer;
        }

        throw new FileNotFoundException(
            "This CamelRootsSetup.exe carries no bundle payload and no CamelRoots.bundle " +
            "folder sits next to it. Download the full installer from bimcamel.com.");
    }

    private static void ExtractPayload(Stream payload, string targetDir, ProgressHandler progress)
    {
        using var zip = new ZipArchive(payload, ZipArchiveMode.Read);
        var entries = zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToList();
        if (entries.Count == 0)
        {
            throw new InvalidDataException("The installer payload is empty.");
        }

        var targetRoot = Path.GetFullPath(targetDir + Path.DirectorySeparatorChar);
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var destination = Path.GetFullPath(Path.Combine(targetDir, entry.FullName));
            if (!destination.StartsWith(targetRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    "The installer payload contains an unsafe path: " + entry.FullName);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: true);
            progress(5 + (int)(75.0 * (i + 1) / entries.Count), entry.Name);
        }
    }

    // ------------------------------------------------- uninstall bookkeeping

    private static void CopySelfIntoBundle()
    {
        var target = Path.Combine(BundleDir, "CamelRootsSetup.exe");
        if (!string.Equals(_selfPath, target, StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(_selfPath, target, overwrite: true);
        }
    }

    private static void RegisterUninstall()
    {
        var exe = Path.Combine(BundleDir, "CamelRootsSetup.exe");
        using var key = Registry.CurrentUser.CreateSubKey(UninstallKeyPath);
        key.SetValue("DisplayName", "BIMCamel CamelRoots");
        key.SetValue("DisplayVersion", InstalledVersion() ?? SetupVersion());
        key.SetValue("Publisher", "BIMCamel");
        key.SetValue("DisplayIcon", exe);
        key.SetValue("InstallLocation", BundleDir);
        key.SetValue("UninstallString", "\"" + exe + "\" /uninstall");
        key.SetValue("URLInfoAbout", "https://www.bimcamel.com/plugins");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    private static void EvacuateSelfFromBundle()
    {
        if (!_selfPath.StartsWith(BundleDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var temp = Path.Combine(
            Path.GetTempPath(), "CamelRootsSetup-" + Guid.NewGuid().ToString("N") + ".exe");
        try
        {
            File.Move(_selfPath, temp);
            _selfPath = temp;
        }
        catch (IOException)
        {
            // Cross-volume TEMP (exotic): fall back to a detached delayed
            // delete of the folder after this process exits.
            var script = "ping -n 4 127.0.0.1 > nul & rmdir /s /q \"" + BundleDir + "\"";
            Process.Start(new ProcessStartInfo("cmd.exe", "/c " + script)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            });
        }
    }

    private static void DeleteBundleDir()
    {
        // Retry a few times: Explorer / indexing can hold short-lived locks.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                if (Directory.Exists(BundleDir))
                {
                    Directory.Delete(BundleDir, recursive: true);
                }

                return;
            }
            catch (IOException) when (attempt < 4)
            {
                System.Threading.Thread.Sleep(250);
            }
            catch (UnauthorizedAccessException) when (attempt < 4)
            {
                System.Threading.Thread.Sleep(250);
            }
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            // Leftover temp folder is harmless; the next install cleans it up.
        }
    }
}
