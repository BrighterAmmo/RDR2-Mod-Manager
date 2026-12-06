using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using Rdr2ModManager.Models;

namespace Rdr2ModManager.Services;

public sealed class DeploymentManifest
{
    public string? GameDir { get; set; }
    public List<DeployedFile> Files { get; set; } = new();
}

public sealed class DeployedFile
{
    public string Target { get; set; } = "";
    public string Source { get; set; } = "";
    public string? Backup { get; set; }
    public bool KeepOnRollback { get; set; }
    public long SourceTicks { get; set; }
    public long SourceSize { get; set; }
    public string Container { get; set; } = "";
    public string Component { get; set; } = "";
}

public sealed class DeployedLmlModule
{
    public required string Folder { get; init; }
    public required string Name { get; init; }
    public bool IsEnabled { get; init; }
    public int OrderIndex { get; init; }
}

public sealed class DeployResult
{
    public List<string> Errors { get; } = new();
    public List<string> Warnings { get; } = new();
    public List<DeployedLmlModule> LmlModules { get; } = new();
    public int Copied { get; set; }
    public int Removed { get; set; }
    public int Kept { get; set; }
    public bool Ran { get; set; }
}

public sealed class DeploymentService
{
    private sealed record DesiredFile(string Source, string Container, string Component);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly HashSet<string> SkippedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".pdf", ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp",
        ".url", ".html", ".htm", ".lnk", ".rtf", ".doc", ".docx"
    };

    private DeploymentManifest _manifest = new();
    private readonly HashSet<string> _deployedFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _deployedDirectories = new(StringComparer.OrdinalIgnoreCase);

    public static string ManifestPath => Path.Combine(AppContext.BaseDirectory, "deploy_manifest.json");
    public string GameDir { get; private set; } = "";

    public void LoadManifest(string gameDir)
    {
        GameDir = NormalizeDir(gameDir);
        _manifest = new DeploymentManifest { GameDir = GameDir };

        try
        {
            if (File.Exists(ManifestPath))
            {
                var loaded = JsonSerializer.Deserialize<DeploymentManifest>(
                    File.ReadAllText(ManifestPath), JsonOptions);
                if (loaded != null &&
                    !string.IsNullOrWhiteSpace(loaded.GameDir) &&
                    string.Equals(NormalizeDir(loaded.GameDir), GameDir, StringComparison.OrdinalIgnoreCase))
                {
                    _manifest = loaded;
                }
            }
        }
        catch
        {
            _manifest = new DeploymentManifest { GameDir = GameDir };
        }

        RebuildIndexes();
    }

    private void RebuildIndexes()
    {
        _deployedFiles.Clear();
        _deployedDirectories.Clear();

        foreach (var file in _manifest.Files)
        {
            if (string.IsNullOrWhiteSpace(file.Target)) continue;
            var full = TargetToFull(file.Target);
            if (full == null) continue;
            _deployedFiles.Add(full);

            var dir = Path.GetDirectoryName(full);
            while (!string.IsNullOrEmpty(dir) &&
                   IsUnder(dir, GameDir, allowSelf: false))
            {
                _deployedDirectories.Add(dir);
                dir = Path.GetDirectoryName(dir);
            }
        }
    }

    public bool IsDeployedTarget(string fullPath)
        => _deployedFiles.Contains(NormalizeDir(fullPath));

    public bool IsDeployedDirectory(string fullPath)
        => _deployedDirectories.Contains(NormalizeDir(fullPath));

    public DeployResult Apply(string gameDir, string modsDir, string customRoot, IEnumerable<ModItem> mods)
    {
        LoadManifest(gameDir);
        var result = new DeployResult { Ran = true };

        if (!Directory.Exists(GameDir))
        {
            result.Errors.Add("游戏目录不存在，无法部署。");
            return result;
        }

        var modList = mods.ToList();
        var customRootFull = NormalizeDir(customRoot);
        var desired = new Dictionary<string, DesiredFile>(StringComparer.OrdinalIgnoreCase);
        var lmlModules = new List<DeployedLmlModule>();

        var lmlEntries = modList
            .Where(m => m.Kind == ModKind.Lml && IsUnder(m.FullPath, customRootFull, allowSelf: false))
            .ToList();

        foreach (var entry in lmlEntries.Where(m => m.IsEnabled))
        {
            var folder = entry.Folder;
            if (folder.Equals("lml", StringComparison.OrdinalIgnoreCase))
                folder = Path.GetFileName(Path.GetDirectoryName(entry.FullPath) ?? "") ?? folder;

            var moduleTargets = new Dictionary<string, DesiredFile>(StringComparer.OrdinalIgnoreCase);
            AddTree(moduleTargets, entry.FullPath, "lml/" + folder, entry.ContainerPath, entry,
                "lml:" + folder, result, skipInstallXml: false);
            foreach (var (target, file) in moduleTargets)
            {
                if (desired.TryGetValue(target, out var existing) &&
                    !string.Equals(existing.Source, file.Source, StringComparison.OrdinalIgnoreCase))
                {
                    result.Warnings.Add(Loc.F("文件冲突：{0} 同时来自 {1} 与其他模组，已保留先部署的副本。", target, entry.Name));
                    continue;
                }
                desired[target] = file;
            }

            lmlModules.Add(new DeployedLmlModule
            {
                Folder = folder,
                Name = entry.Name,
                IsEnabled = true,
                OrderIndex = entry.OrderIndex
            });
        }

        var modulePaths = lmlEntries.Select(m => NormalizeDir(m.FullPath))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var enabledLmlDirs = lmlEntries.Where(m => m.IsEnabled)
            .Select(m => NormalizeDir(m.LmlDirectory))
            .Where(d => Directory.Exists(d))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var lmlRoot in enabledLmlDirs)
        {
            // The lml folder itself is the module (install.xml at its root); its
            // files are deployed as a module and must not also land at lml root.
            if (modulePaths.Contains(NormalizeDir(lmlRoot))) continue;

            var parent = Path.GetDirectoryName(lmlRoot);
            var isModContainerLml =
                Path.GetFileName(lmlRoot).Equals("lml", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrEmpty(parent) &&
                IsUnder(parent, customRootFull, allowSelf: false) &&
                !string.Equals(parent, customRootFull, StringComparison.OrdinalIgnoreCase);
            if (!isModContainerLml) continue;

            var extras = new Dictionary<string, DesiredFile>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in EnumerateTopFiles(lmlRoot))
            {
                var name = Path.GetFileName(file);
                if (name.Equals("mods.xml", StringComparison.OrdinalIgnoreCase)) continue;
                if (IsSkippedFile(name, rootLevel: true)) continue;
                AddFile(extras, file, "lml/" + name, "", null, "lml-extra");
            }

            foreach (var dir in EnumerateTopDirectories(lmlRoot))
            {
                var normalized = NormalizeDir(dir);
                if (modulePaths.Contains(normalized)) continue;
                // 包装目录下的模块已按模块部署，不能再把整个包装目录当松散文件复制。
                if (modulePaths.Any(p => IsUnder(p, normalized, allowSelf: false))) continue;
                AddTree(extras, dir, "lml/" + Path.GetFileName(dir), "", null, "lml-extra", result,
                    skipInstallXml: false);
            }

            foreach (var (target, file) in extras)
            {
                if (!desired.ContainsKey(target))
                    desired[target] = file;
            }
        }

        foreach (var container in BuildContainerPlans(modList, modsDir, customRootFull))
        {
            var local = new Dictionary<string, DesiredFile>(StringComparer.OrdinalIgnoreCase);
            BuildContainerPayload(container, local, result);

            foreach (var (target, file) in local)
            {
                if (desired.TryGetValue(target, out var existing) &&
                    !string.Equals(existing.Source, file.Source, StringComparison.OrdinalIgnoreCase))
                {
                    result.Warnings.Add(Loc.F("文件冲突：{0} 同时来自 {1} 与其他模组，已保留先部署的副本。", target, container.Owner.Name));
                    continue;
                }
                desired[target] = file;
            }
        }

        result.LmlModules.AddRange(lmlModules
            .GroupBy(m => m.Folder, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(m => m.OrderIndex));

        var next = new List<DeployedFile>();
        var removedDirs = new List<string>();

        foreach (var old in _manifest.Files)
        {
            if (string.IsNullOrWhiteSpace(old.Target)) continue;

            if (desired.TryGetValue(old.Target, out var want) && IsUnchanged(old, want))
            {
                var full = TargetToFull(old.Target);
                if (full != null && File.Exists(full))
                {
                    next.Add(old);
                    result.Kept++;
                    desired.Remove(old.Target);
                    continue;
                }
            }

            if (RollbackFile(old, result, removedDirs))
                result.Removed++;
        }

        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");

        foreach (var (target, want) in desired.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
        {
            var entry = DeployFile(target, want, stamp, result);
            if (entry != null) next.Add(entry);
        }

        foreach (var dir in removedDirs.Distinct(StringComparer.OrdinalIgnoreCase))
            TryRemoveEmptyDirectories(dir);

        _manifest = new DeploymentManifest
        {
            GameDir = GameDir,
            Files = next.OrderBy(f => f.Target, StringComparer.OrdinalIgnoreCase).ToList()
        };
        RebuildIndexes();
        SaveManifest();
        PruneBackups();

        return result;
    }

    public int RollbackForMods(IEnumerable<ModItem> mods, List<string>? errors = null)
    {
        var roots = mods
            .SelectMany(m => new[]
            {
                m.ContainerPath,
                m.FullPath,
                string.IsNullOrEmpty(m.AsiDirectory) ? "" : Path.Combine(m.AsiDirectory, m.FileName)
            })
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(NormalizeDir)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (roots.Count == 0) return 0;

        bool Matches(DeployedFile f)
        {
            var source = NormalizeDir(f.Source);
            if (source.Length == 0) return false;
            return roots.Any(root =>
                string.Equals(source, root, StringComparison.OrdinalIgnoreCase) ||
                IsUnder(source, root, allowSelf: false));
        }

        var toRemove = _manifest.Files.Where(Matches).ToList();
        if (toRemove.Count == 0) return 0;

        var removedDirs = new List<string>();
        var result = new DeployResult();
        var removed = 0;
        foreach (var file in toRemove)
            if (RollbackFile(file, result, removedDirs)) removed++;

        foreach (var dir in removedDirs.Distinct(StringComparer.OrdinalIgnoreCase))
            TryRemoveEmptyDirectories(dir);

        _manifest.Files.RemoveAll(Matches);
        RebuildIndexes();
        SaveManifest();

        if (errors != null) errors.AddRange(result.Errors);
        return removed;
    }

    private List<ContainerPlan> BuildContainerPlans(List<ModItem> mods, string modsDir, string customRoot)
    {
        var plans = new List<ContainerPlan>();

        foreach (var group in mods
                     .Where(m => !string.IsNullOrEmpty(m.ContainerPath))
                     .GroupBy(m => m.ContainerPath, StringComparer.OrdinalIgnoreCase))
        {
            var container = group.Key;
            if (!IsUnder(container, customRoot, allowSelf: false)) continue;

            var owner = group.FirstOrDefault(m => m.Kind == ModKind.Lml && m.IsMixed)
                        ?? group.FirstOrDefault(m => m.Kind == ModKind.Lml)
                        ?? group.OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase).First();

            plans.Add(new ContainerPlan(container, owner, group.ToList()));
        }

        plans.Sort((a, b) =>
        {
            var ao = a.Owner.Kind == ModKind.Lml ? a.Owner.OrderIndex : int.MaxValue;
            var bo = b.Owner.Kind == ModKind.Lml ? b.Owner.OrderIndex : int.MaxValue;
            var cmp = ao.CompareTo(bo);
            return cmp != 0 ? cmp : string.Compare(a.Owner.Name, b.Owner.Name, StringComparison.CurrentCultureIgnoreCase);
        });

        // Standalone ASI scripts that sit directly in the mod root.
        foreach (var mod in mods.Where(m =>
                     m.Kind == ModKind.Asi &&
                     string.IsNullOrEmpty(m.ContainerPath) &&
                     (string.Equals(NormalizeDir(m.AsiDirectory), NormalizeDir(modsDir), StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(NormalizeDir(m.AsiDirectory), customRoot, StringComparison.OrdinalIgnoreCase))))
        {
            plans.Add(new ContainerPlan("", mod, new List<ModItem> { mod }));
        }

        return plans;
    }

    private void BuildContainerPayload(ContainerPlan plan,
        Dictionary<string, DesiredFile> desired, DeployResult result)
    {
        var owner = plan.Owner;
        var entries = plan.Mods;

        // Standalone ASI at the mod root: deploy only its own file and same-named ini.
        if (plan.Container.Length == 0)
        {
            if (!owner.IsEnabled || owner.Kind != ModKind.Asi) return;

            var asiPath = ResolveAsiPath(owner);
            if (asiPath == null) return;

            AddFile(desired, asiPath, Path.GetFileName(asiPath), "", owner, "asi");
            var ini = Path.Combine(Path.GetDirectoryName(asiPath)!, owner.Folder + ".ini");
            if (File.Exists(ini)) AddFile(desired, ini, Path.GetFileName(ini), "", owner, "asi");
            return;
        }

        if (!Directory.Exists(plan.Container)) return;

        var anyEnabled = entries.Any(m => m.IsEnabled);
        var anyAsiEnabled = entries.Any(m => m.HasAsiPart && m.IsEnabled);
        if (!anyEnabled) return;

        if (anyAsiEnabled)
        {
            foreach (var file in EnumerateTopFiles(plan.Container))
            {
                var name = Path.GetFileName(file);
                if (IsSkippedFile(name, rootLevel: true)) continue;
                AddFile(desired, file, name, plan.Container, owner, "root");
            }

            foreach (var dir in EnumerateTopDirectories(plan.Container))
            {
                var name = Path.GetFileName(dir);
                if (name.Equals("lml", StringComparison.OrdinalIgnoreCase)) continue;
                if (IsOptionalName(name)) continue;
                AddTree(desired, dir, name, plan.Container, owner, "root", result, skipInstallXml: true);
            }
        }

        foreach (var optional in owner.OptionalParts.Where(o => o.IsEnabled))
        {
            if (!Directory.Exists(optional.SourcePath)) continue;
            AddTree(desired, optional.SourcePath, "", plan.Container, owner,
                "optional:" + optional.Name, result, skipInstallXml: true);
        }
    }

    private static void AddTree(Dictionary<string, DesiredFile> desired, string sourceDir,
        string targetPrefix, string container, ModItem? owner, string component, DeployResult result,
        bool skipInstallXml)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
            {
                var name = Path.GetFileName(file);
                if (skipInstallXml && name.Equals("install.xml", StringComparison.OrdinalIgnoreCase)) continue;
                if (name.Equals("mods.xml", StringComparison.OrdinalIgnoreCase)) continue;
                if (IsSkippedFile(name, rootLevel: false)) continue;

                var relative = Path.GetRelativePath(sourceDir, file).Replace('\\', '/');
                var target = string.IsNullOrEmpty(targetPrefix) ? relative : targetPrefix + "/" + relative;
                AddFile(desired, file, target, container, owner, component);
            }
        }
        catch (Exception ex)
        {
            var label = owner?.Name ?? Path.GetFileName(sourceDir);
            result.Warnings.Add(Loc.F("{0}：读取目录 {1} 失败（{2}）", label, Path.GetFileName(sourceDir), ex.Message));
        }
    }

    private static void AddFile(Dictionary<string, DesiredFile> desired, string source,
        string target, string container, ModItem? owner, string component)
    {
        var normalized = target.Replace('\\', '/').TrimStart('/');
        if (normalized.Length == 0) return;
        desired[normalized] = new DesiredFile(source, container, component);
    }

    private DeployedFile? DeployFile(string target, DesiredFile want, string stamp, DeployResult result)
    {
        var full = TargetToFull(target);
        if (full == null) return null;

        try
        {
            var sourceInfo = new FileInfo(want.Source);
            if (!sourceInfo.Exists) return null;

            var entry = new DeployedFile
            {
                Target = target,
                Source = NormalizeDir(want.Source),
                Container = want.Container,
                Component = want.Component,
                SourceTicks = sourceInfo.LastWriteTimeUtc.Ticks,
                SourceSize = sourceInfo.Length
            };

            EnsureTargetDirectory(full);

            if (File.Exists(full))
            {
                var targetInfo = new FileInfo(full);
                if (targetInfo.Length == sourceInfo.Length &&
                    targetInfo.LastWriteTimeUtc.Ticks == sourceInfo.LastWriteTimeUtc.Ticks)
                {
                    entry.KeepOnRollback = true;
                    return entry;
                }

                var backup = BackupTarget(full, target, stamp);
                entry.Backup = backup;
            }

            File.Copy(want.Source, full, overwrite: true);
            result.Copied++;
            return entry;
        }
        catch (Exception ex)
        {
            result.Errors.Add(Loc.F("部署 {0} 失败：{1}", target, ex.Message));
            return null;
        }
    }

    private bool RollbackFile(DeployedFile file, DeployResult result, List<string> removedDirs)
    {
        var full = TargetToFull(file.Target);
        if (full == null) return false;

        try
        {
            var dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) removedDirs.Add(dir);

            if (!string.IsNullOrWhiteSpace(file.Backup) && File.Exists(file.Backup))
            {
                EnsureTargetDirectory(full);
                File.Copy(file.Backup, full, overwrite: true);
                try { File.Delete(file.Backup); } catch { }
                return true;
            }

            if (file.KeepOnRollback) return false;

            if (File.Exists(full))
            {
                File.Delete(full);
                return true;
            }

            return false;
        }
        catch (Exception ex)
        {
            result.Errors.Add(Loc.F("回滚 {0} 失败：{1}", file.Target, ex.Message));
            return false;
        }
    }

    private static bool IsUnchanged(DeployedFile old, DesiredFile want)
    {
        try
        {
            var info = new FileInfo(want.Source);
            if (!info.Exists) return false;
            return info.Length == old.SourceSize && info.LastWriteTimeUtc.Ticks == old.SourceTicks;
        }
        catch
        {
            return false;
        }
    }

    private string BackupTarget(string fullPath, string target, string stamp)
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "backups", "deploy", stamp);
        Directory.CreateDirectory(dir);

        var name = target.Replace('/', '_').Replace('\\', '_');
        var backup = Path.Combine(dir, name);
        var counter = 1;
        while (File.Exists(backup))
            backup = Path.Combine(dir, $"{name}.{counter++}");
        File.Copy(fullPath, backup, overwrite: false);
        return backup;
    }

    private void EnsureTargetDirectory(string fullPath)
    {
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
    }

    private void TryRemoveEmptyDirectories(string directory)
    {
        try
        {
            var current = directory;
            while (!string.IsNullOrEmpty(current) &&
                   IsUnder(current, GameDir, allowSelf: false) &&
                   Directory.Exists(current))
            {
                if (Directory.EnumerateFileSystemEntries(current).Any()) return;
                Directory.Delete(current);
                current = Path.GetDirectoryName(current);
            }
        }
        catch
        {
        }
    }

    private void SaveManifest()
    {
        try
        {
            var json = JsonSerializer.Serialize(_manifest, JsonOptions);
            var temp = ManifestPath + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, ManifestPath, true);
        }
        catch
        {
        }
    }

    private static void PruneBackups()
    {
        try
        {
            var root = Path.Combine(AppContext.BaseDirectory, "backups", "deploy");
            if (!Directory.Exists(root)) return;
            var old = new DirectoryInfo(root).GetDirectories()
                .OrderByDescending(d => d.CreationTimeUtc)
                .Skip(30);
            foreach (var dir in old)
            {
                try { dir.Delete(true); } catch { }
            }
        }
        catch
        {
        }
    }

    private string? TargetToFull(string target)
    {
        if (string.IsNullOrWhiteSpace(target)) return null;
        var normalized = target.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        if (normalized.Contains("..", StringComparison.Ordinal)) return null;
        return NormalizeDir(Path.Combine(GameDir, normalized));
    }

    private static string? ResolveAsiPath(ModItem mod)
    {
        var dir = string.IsNullOrEmpty(mod.AsiDirectory)
            ? Path.GetDirectoryName(mod.FullPath) ?? ""
            : mod.AsiDirectory;
        var current = Path.Combine(dir, mod.FileName);
        return File.Exists(current) ? current : null;
    }

    private static IEnumerable<string> EnumerateTopFiles(string dir)
    {
        try { return Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly).ToList(); }
        catch { return Array.Empty<string>(); }
    }

    private static IEnumerable<string> EnumerateTopDirectories(string dir)
    {
        try { return Directory.EnumerateDirectories(dir, "*", SearchOption.TopDirectoryOnly).ToList(); }
        catch { return Array.Empty<string>(); }
    }

    private static bool IsSkippedFile(string name, bool rootLevel)
    {
        if (name.EndsWith(".asi.disabled", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("thumbs.db", StringComparison.OrdinalIgnoreCase)) return true;
        if (rootLevel && name.Equals("install.xml", StringComparison.OrdinalIgnoreCase)) return true;

        var ext = Path.GetExtension(name);
        return ext.Length > 0 && SkippedExtensions.Contains(ext);
    }

    private static bool IsOptionalName(string name)
        => name.Contains("optional", StringComparison.OrdinalIgnoreCase) ||
           name.Contains("可选", StringComparison.Ordinal);

    private static string NormalizeDir(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch
        {
            return path.Trim();
        }
    }

    private static bool IsUnder(string path, string ancestor, bool allowSelf)
    {
        var p = NormalizeDir(path);
        var a = NormalizeDir(ancestor);
        if (p.Length == 0 || a.Length == 0) return false;
        if (string.Equals(p, a, StringComparison.OrdinalIgnoreCase)) return allowSelf;
        return p.StartsWith(a + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record ContainerPlan(string Container, ModItem Owner, List<ModItem> Mods);
}
