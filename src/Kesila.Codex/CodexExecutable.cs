using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Kesila.Codex;

public sealed record CodexCandidate(string Path, string Source);

public static class CodexExecutable
{
    private const string DesktopPackageFamily = "OpenAI.Codex_2p2nqsd0c76g0";
    private const int InsufficientBuffer = 122;

    public static IEnumerable<CodexCandidate> Find(string? selected = null)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in Candidates(selected))
        {
            if (CanUse(candidate.Path) && seen.Add(candidate.Path)) yield return candidate;
        }
    }

    public static bool CanUse(string? path) => !string.IsNullOrWhiteSpace(path) &&
        Path.IsPathFullyQualified(path) && string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase) &&
        File.Exists(path);

    private static IEnumerable<CodexCandidate> Candidates(string? selected)
    {
        if (!string.IsNullOrEmpty(selected)) yield return new(selected, "selected");
        if (Environment.GetEnvironmentVariable("CODEX_MONITOR_CLI") is { } configured)
            yield return new(configured.Trim().Trim('"'), "environment");

        if (OperatingSystem.IsWindows())
        {
            foreach (var location in RegisteredPackageLocations())
                foreach (var candidate in DesktopBinaries(location))
                    yield return new(candidate, "desktop_package");

            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var roots = new[] { Path.Combine(local, "Programs", "Codex"), Path.Combine(local, "OpenAI", "Codex"),
                Path.Combine(programFiles, "Codex"), Path.Combine(programFiles, "OpenAI", "Codex") };
            foreach (var root in roots)
                foreach (var candidate in DesktopBinaries(root))
                    yield return new(candidate, "desktop_install");

            foreach (var registered in AppPaths())
                yield return new(registered, "app_paths");

            foreach (var running in RunningDesktop())
                yield return new(running, "running_desktop");
        }

        var arm = RuntimeInformation.OSArchitecture == Architecture.Arm64;
        var package = arm ? "codex-win32-arm64" : "codex-win32-x64";
        var target = arm ? "aarch64-pc-windows-msvc" : "x86_64-pc-windows-msvc";
        foreach (var item in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            var directory = item.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(directory)) continue;
            var npm = Path.Combine(directory, "node_modules", "@openai", "codex");
            yield return new(Path.Combine(directory, "codex.exe"), "path");
            yield return new(Path.Combine(npm, "vendor", target, "codex", "codex.exe"), "npm");
            yield return new(Path.Combine(npm, "node_modules", "@openai", package, "vendor", target, "codex", "codex.exe"), "npm");
            yield return new(Path.Combine(directory, "node_modules", "@openai", package, "vendor", target, "codex", "codex.exe"), "npm");
        }
    }

    private static IEnumerable<string> DesktopBinaries(string root)
    {
        yield return Path.Combine(root, "app", "resources", "codex.exe");
        yield return Path.Combine(root, "resources", "codex.exe");
        yield return Path.Combine(root, "app", "resources", "bin", "codex.exe");
        yield return Path.Combine(root, "resources", "bin", "codex.exe");
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static IEnumerable<string> AppPaths()
    {
        const string subKey = @"Software\Microsoft\Windows\CurrentVersion\App Paths\codex.exe";
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            string? path;
            try
            {
                using var key = hive.OpenSubKey(subKey);
                path = (key?.GetValue(null) as string)?.Trim().Trim('"');
            }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { continue; }
            if (!CanUse(path)) continue;
            var bundled = DesktopBinaries(Path.GetDirectoryName(path!)!).FirstOrDefault(File.Exists);
            yield return bundled ?? path!;
        }
    }

    private static IReadOnlyList<string> RunningDesktop()
    {
        var paths = new List<string>();
        foreach (var process in Process.GetProcessesByName("Codex"))
        {
            using (process)
            {
                try
                {
                    if (process.MainModule?.FileName is not { } module) continue;
                    var directory = Path.GetDirectoryName(module)!;
                    var parent = Path.GetFileName(directory);
                    if (parent.Equals("resources", StringComparison.OrdinalIgnoreCase))
                        paths.Add(module);
                    else
                        paths.AddRange(DesktopBinaries(directory));
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or NotSupportedException) { }
            }
        }
        return paths;
    }

    private static IReadOnlyList<string> RegisteredPackageLocations()
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            uint count = 0, chars = 0;
            if (GetPackagesByPackageFamily(DesktopPackageFamily, ref count, null, ref chars, 0) != InsufficientBuffer ||
                count == 0 || chars == 0) return [];

            var names = new nint[count];
            var buffer = Marshal.AllocHGlobal(checked((int)chars * sizeof(char)));
            try
            {
                var result = GetPackagesByPackageFamily(DesktopPackageFamily, ref count, names, ref chars, buffer);
                if (result == InsufficientBuffer) continue;
                if (result != 0) return [];

                return names.Take((int)count)
                    .Select(pointer => Marshal.PtrToStringUni(pointer))
                    .OfType<string>()
                    .OrderByDescending(name => Version.TryParse(name.Split('_').ElementAtOrDefault(1), out var version) ? version : null)
                    .Select(RegisteredPackageLocation)
                    .OfType<string>()
                    .ToArray();
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        return [];
    }

    private static string? RegisteredPackageLocation(string fullName)
    {
        uint chars = 0;
        if (GetPackagePathByFullName(fullName, ref chars, null) != InsufficientBuffer || chars == 0) return null;
        var path = new StringBuilder((int)chars);
        return GetPackagePathByFullName(fullName, ref chars, path) == 0 ? path.ToString() : null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetPackagesByPackageFamily(string family, ref uint count, [Out] nint[]? names,
        ref uint chars, nint buffer);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetPackagePathByFullName(string fullName, ref uint chars, [Out] StringBuilder? path);
}

