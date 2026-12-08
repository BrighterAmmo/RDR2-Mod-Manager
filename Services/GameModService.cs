using System.Diagnostics;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Rdr2ModManager.Models;

namespace Rdr2ModManager.Services;

public sealed class LoadResult
{
    public List<ModItem> Mods { get; } = new();
    public List<string> Warnings { get; } = new();
    public bool LmlExists { get; set; }
    public bool GameDetected { get; set; }
}

public sealed class SaveResult
{
    public List<string> Errors { get; } = new();
    public List<string> BackupPaths { get; } = new();
    public string? BackupPath { get; set; }
    public int AsiChanged { get; set; }
    public DeployResult? Deployment { get; set; }
    public bool Success => Errors.Count == 0;
}

public sealed class UninstallResult
{
    public List<string> Errors { get; } = new();
    public List<string> Moved { get; } = new();
    public HashSet<string> MovedIds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? TrashDirectory { get; set; }
    public int DeployedRolledBack { get; set; }
}

public sealed class GameModService
{
    private readonly Dictionary<string, XDocument> _existingDocuments = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, XElement>> _existingNodes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _scannedLmlCounts = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _lmlDirs = new();
    private readonly DeploymentService _deployment = new();
    private string _gameLmlDir = "";
    private string _customRoot = "";
    private bool _deploymentEnabled;

    public string GameDir { get; private set; } = "";
    public string ModsDir { get; private set; } = "";
    public string AsiDir { get; private set; } = "";
    public List<string> AsiDirs { get; } = new();
    public string ModsXmlPath => Path.Combine(ModsDir, "mods.xml");

    public LoadResult Load(string gameDir, string? customRoot = null)
    {
        GameDir = Path.GetFullPath(gameDir);
        _gameLmlDir = Path.Combine(GameDir, "lml");
        _customRoot = string.IsNullOrWhiteSpace(customRoot) ? "" : Path.GetFullPath(customRoot);
        _deploymentEnabled = _customRoot.Length > 0;
        if (_deploymentEnabled) _deployment.LoadManifest(GameDir);

        AsiDirs.Clear();
        _lmlDirs.Clear();
        _existingDocuments.Clear();
        _existingNodes.Clear();
        _scannedLmlCounts.Clear();

        if (string.IsNullOrWhiteSpace(customRoot))
        {
            ModsDir = _gameLmlDir;
            AsiDir = GameDir;
            AsiDirs.Add(GameDir);
            _lmlDirs.Add(ModsDir);
        }
        else
        {
            var root = Path.GetFullPath(customRoot);
            var lmlSub = Path.Combine(root, "lml");
            ModsDir = Directory.Exists(lmlSub) ? lmlSub : root;
            AsiDir = root;

            var nestedLmlDirs = new List<string>();
            var containerAsiDirs = new List<string>();
            CollectCustomTree(root, ModsDir, nestedLmlDirs, containerAsiDirs);

            AsiDirs.Add(root);
            foreach (var dir in containerAsiDirs)
                if (!AsiDirs.Contains(dir, StringComparer.OrdinalIgnoreCase)) AsiDirs.Add(dir);
            if (!string.Equals(root, GameDir, StringComparison.OrdinalIgnoreCase))
                AsiDirs.Add(GameDir);

            _lmlDirs.Add(ModsDir);
            foreach (var dir in nestedLmlDirs)
                if (!_lmlDirs.Contains(dir, StringComparer.OrdinalIgnoreCase)) _lmlDirs.Add(dir);
            if (!string.Equals(ModsDir, _gameLmlDir, StringComparison.OrdinalIgnoreCase) &&
                !_lmlDirs.Contains(_gameLmlDir, StringComparer.OrdinalIgnoreCase))
                _lmlDirs.Add(_gameLmlDir);
        }

        var result = new LoadResult
        {
            LmlExists = Directory.Exists(ModsDir),
            GameDetected = File.Exists(Path.Combine(GameDir, "RDR2.exe")) ||
                           Directory.Exists(Path.Combine(GameDir, "lml"))
        };

        var loadOrders = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in _lmlDirs)
        {
            var xmlPath = Path.Combine(dir, "mods.xml");
            if (!File.Exists(xmlPath)) continue;
            try
            {
                var doc = XDocument.Load(xmlPath);
                _existingDocuments[dir] = doc;

                var nodes = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
                var modsElement = doc.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "Mods");
                if (modsElement != null)
                {
                    foreach (var element in modsElement.Elements().Where(e => e.Name.LocalName == "Mod"))
                    {
                        var folder = (string?)element.Attribute("folder");
                        if (!string.IsNullOrWhiteSpace(folder))
                            nodes[folder.Trim()] = element;
                    }
                }
                _existingNodes[dir] = nodes;

                var order = new List<string>();
                var orderElement = doc.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "LoadOrder");
                if (orderElement != null)
                {
                    foreach (var element in orderElement.Elements().Where(e => e.Name.LocalName == "Mod"))
                    {
                        var value = element.Value.Trim();
                        if (value.Length > 0) order.Add(value);
                    }
                }
                loadOrders[dir] = order;
            }
            catch (Exception ex)
            {
                result.Warnings.Add(Loc.F("mods.xml 解析失败（{0}）：{1}", dir, ex.Message));
            }
        }

        var orderIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in _lmlDirs)
        {
            if (!loadOrders.TryGetValue(dir, out var order)) continue;
            foreach (var entry in order)
            {
                if (!orderIndex.ContainsKey(entry))
                    orderIndex[entry] = orderIndex.Count;
            }
        }

        var lmlMods = new List<ModItem>();
        var seenFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var mergesGameLml = !string.Equals(ModsDir, _gameLmlDir, StringComparison.OrdinalIgnoreCase);

        foreach (var dir in _lmlDirs)
        {
            if (!Directory.Exists(dir)) continue;
            _existingNodes.TryGetValue(dir, out var dirNodes);

            foreach (var directory in EnumerateModuleDirs(dir))
            {
                if (_deploymentEnabled && _deployment.IsDeployedDirectory(directory)) continue;

                var installXml = Path.Combine(directory, "install.xml");
                if (!File.Exists(installXml)) continue;

                var folder = Path.GetFileName(directory);
                if (!seenFolders.Add(folder))
                {
                    result.Warnings.Add(Loc.F("{0} 同时存在于多个 lml 目录，已使用 {1} 中的副本。",
                        Loc.F("LML 模组 {0}", folder), dir));
                    continue;
                }

                var meta = ReadInstallXml(installXml, result.Warnings);
                XElement? existingNode = null;
                if (dirNodes != null) dirNodes.TryGetValue(folder, out existingNode);

                var enabled = !string.Equals(
                    existingNode?.Elements().FirstOrDefault(e => e.Name.LocalName == "Enabled")?.Value.Trim(),
                    "false",
                    StringComparison.OrdinalIgnoreCase);

                var locationPrefix = "lml";
                var inGameLml = string.Equals(dir, _gameLmlDir, StringComparison.OrdinalIgnoreCase);
                if (!inGameLml && !string.Equals(dir, ModsDir, StringComparison.OrdinalIgnoreCase))
                    locationPrefix = Path.GetRelativePath(AsiDir, dir).Replace('\\', '/');

                var mod = new ModItem
                {
                    Id = "lml|" + folder,
                    Kind = ModKind.Lml,
                    Folder = folder,
                    FileName = "install.xml",
                    FullPath = directory,
                    LmlDirectory = dir,
                    LocationPrefix = locationPrefix,
                    ShowGameLmlLocation = inGameLml && mergesGameLml,
                    Name = string.IsNullOrWhiteSpace(meta.Name) ? folder : meta.Name!,
                    Author = meta.Author ?? "",
                    Version = meta.Version ?? "",
                    Link = meta.Link ?? "",
                    Description = meta.Description ?? "",
                    SizeBytes = SafeDirectorySize(directory),
                    IsEnabled = enabled
                };
                mod.Requires.AddRange(meta.Requires);
                lmlMods.Add(mod);
                _scannedLmlCounts[dir] = _scannedLmlCounts.GetValueOrDefault(dir) + 1;
            }

            // Loose EasyInstall mods ship install.xml directly in their lml folder
            // instead of in a sub-folder; treat that lml folder as one module.
            if (!string.Equals(dir, ModsDir, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(dir, _gameLmlDir, StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(dir).Equals("lml", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(Path.Combine(dir, "install.xml")))
            {
                var containerDir = Path.GetDirectoryName(dir);
                if (!string.IsNullOrEmpty(containerDir) &&
                    _customRoot.Length > 0 &&
                    IsUnder(containerDir, _customRoot, allowSelf: false) &&
                    !string.Equals(containerDir, _customRoot, StringComparison.OrdinalIgnoreCase))
                {
                    var folder = Path.GetFileName(containerDir);
                    if (seenFolders.Add(folder))
                    {
                        var meta = ReadInstallXml(Path.Combine(dir, "install.xml"), result.Warnings);
                        var enabled = true;
                        if (dirNodes != null && dirNodes.TryGetValue(folder, out var looseNode))
                        {
                            enabled = !string.Equals(
                                looseNode.Elements().FirstOrDefault(e => e.Name.LocalName == "Enabled")?.Value.Trim(),
                                "false",
                                StringComparison.OrdinalIgnoreCase);
                        }

                        var looseMod = new ModItem
                        {
                            Id = "lml|" + folder,
                            Kind = ModKind.Lml,
                            Folder = folder,
                            FileName = "install.xml",
                            FullPath = dir,
                            LmlDirectory = dir,
                            LocationPrefix = Path.GetRelativePath(AsiDir, dir).Replace('\\', '/'),
                            Name = string.IsNullOrWhiteSpace(meta.Name) ? folder : meta.Name!,
                            Author = meta.Author ?? "",
                            Version = meta.Version ?? "",
                            Link = meta.Link ?? "",
                            Description = meta.Description ?? "",
                            SizeBytes = SafeDirectorySize(dir),
                            IsEnabled = enabled
                        };
                        looseMod.Requires.AddRange(meta.Requires);
                        lmlMods.Add(looseMod);
                        _scannedLmlCounts[dir] = _scannedLmlCounts.GetValueOrDefault(dir) + 1;
                    }
                }
            }
        }

        var sortedLml = lmlMods
            .OrderBy(m => orderIndex.TryGetValue(m.Folder, out var index) ? index : int.MaxValue)
            .ThenBy(m => m.Folder, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        for (var i = 0; i < sortedLml.Count; i++)
            sortedLml[i].OrderIndex = i + 1;

        var asiMods = ScanAsiMods(result.Warnings);
        if (!string.IsNullOrWhiteSpace(customRoot))
            MergeContainerMods(sortedLml, asiMods, Path.GetFullPath(customRoot));

        result.Mods.AddRange(sortedLml);
        result.Mods.AddRange(asiMods);
        AssignLibraryContainers(result.Mods, _customRoot);
        if (!string.IsNullOrWhiteSpace(customRoot))
            DetectNamespaceDependencies(result.Mods);
        return result;
    }

    private void AssignLibraryContainers(List<ModItem> mods, string customRoot)
    {
        if (customRoot.Length == 0) return;

        var root = TrimPath(customRoot);
        var modsRoot = TrimPath(ModsDir);

        foreach (var mod in mods)
        {
            mod.ContainerPath = "";

            if (mod.Kind == ModKind.Lml)
            {
                var lmlDir = TrimPath(mod.LmlDirectory);
                var parent = Path.GetDirectoryName(lmlDir);
                if (Path.GetFileName(lmlDir).Equals("lml", StringComparison.OrdinalIgnoreCase) &&
                    parent != null &&
                    IsUnder(parent, root, allowSelf: false) &&
                    !string.Equals(parent, root, StringComparison.OrdinalIgnoreCase))
                {
                    mod.ContainerPath = parent;
                }
                else if (!string.IsNullOrEmpty(mod.FullPath) && IsUnder(mod.FullPath, root, allowSelf: false))
                {
                    mod.ContainerPath = TrimPath(mod.FullPath);
                }
            }
            else if (!string.IsNullOrEmpty(mod.AsiDirectory))
            {
                var asiDir = TrimPath(mod.AsiDirectory);
                if (IsUnder(asiDir, root, allowSelf: false) &&
                    !string.Equals(asiDir, root, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(asiDir, modsRoot, StringComparison.OrdinalIgnoreCase))
                {
                    mod.ContainerPath = asiDir;
                }
            }
        }

        foreach (var group in mods
                     .Where(m => m.ContainerPath.Length > 0)
                     .GroupBy(m => m.ContainerPath, StringComparer.OrdinalIgnoreCase))
        {
            var owner = group.FirstOrDefault(m => m.Kind == ModKind.Lml && m.IsMixed)
                        ?? group.FirstOrDefault(m => m.Kind == ModKind.Lml)
                        ?? group.OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase).First();

            foreach (var dir in Directory.GetDirectories(group.Key))
            {
                var name = Path.GetFileName(dir);
                if (name.Equals("lml", StringComparison.OrdinalIgnoreCase)) continue;
                if (!IsOptionalName(name)) continue;
                if (File.Exists(Path.Combine(dir, "install.xml")) || HasAsiFiles(dir)) continue;

                owner.OptionalParts.Add(new OptionalComponent
                {
                    Name = name,
                    SourcePath = dir
                });
            }
        }
    }

    private static bool IsOptionalName(string name)
        => name.Contains("optional", StringComparison.OrdinalIgnoreCase) ||
           name.Contains("可选", StringComparison.Ordinal);

    // 基础模组会把插件资源放在自己的命名空间目录里（如 PNA 的 lml/-1907-），
    // 插件模组则在容器根目录放同名文件夹；同名目录说明前者是后者的前置。
    private static void DetectNamespaceDependencies(List<ModItem> mods)
    {
        var owners = new Dictionary<string, ModItem>(StringComparer.OrdinalIgnoreCase);
        var ambiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var mod in mods.Where(m =>
                     m.Kind == ModKind.Lml &&
                     m.LmlDirectory.Length > 0 &&
                     Path.GetFileName(TrimPath(m.LmlDirectory)).Equals("lml", StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var directory in SafeDirectories(mod.LmlDirectory))
            {
                var name = Path.GetFileName(directory);
                if (!IsNamespaceFolder(name)) continue;

                if (owners.TryGetValue(name, out var existing))
                {
                    if (!string.Equals(existing.Id, mod.Id, StringComparison.OrdinalIgnoreCase))
                        ambiguous.Add(name);
                    continue;
                }

                owners[name] = mod;
            }
        }

        if (owners.Count == 0) return;

        foreach (var mod in mods.Where(m => m.ContainerPath.Length > 0))
        {
            foreach (var directory in SafeDirectories(mod.ContainerPath))
            {
                var name = Path.GetFileName(directory);
                if (ambiguous.Contains(name)) continue;
                if (!owners.TryGetValue(name, out var owner)) continue;
                if (ReferenceEquals(owner, mod)) continue;
                if (mod.Requires.Any(r =>
                        string.Equals(r, owner.Name, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(r, owner.Folder, StringComparison.OrdinalIgnoreCase)))
                    continue;

                mod.Requires.Add(string.IsNullOrWhiteSpace(owner.Name) ? owner.Folder : owner.Name);
            }
        }
    }

    private static readonly HashSet<string> GenericLmlFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "lml", "stream", "streams", "meta", "models", "model", "textures", "assets", "addon", "addons",
        "optional", "dlc", "update", "platform", "common", "audio", "anim", "animation", "animations",
        "scripts", "script", "data", "ymap", "ytyp", "ybn", "yft", "ydr", "ytd", "levels", "maps", "map",
        "terrain", "collisions", "collision", "peds", "weapons", "props", "config", "cfg", "ini", "docs",
        "backup", "backups", "temp", "trash", "vfs"
    };

    private static bool IsNamespaceFolder(string name)
        => name.Length > 0 && !IsOptionalName(name) && !GenericLmlFolders.Contains(name);

    private static IEnumerable<string> SafeDirectories(string path)
    {
        try { return Directory.GetDirectories(path); }
        catch { return Array.Empty<string>(); }
    }

    private static void MergeContainerMods(List<ModItem> lmlMods, List<ModItem> asiMods, string customRoot)
    {
        var containers = new Dictionary<string, List<ModItem>>(StringComparer.OrdinalIgnoreCase);
        foreach (var mod in lmlMods)
        {
            if (string.IsNullOrEmpty(mod.LmlDirectory)) continue;

            string? container;
            if (string.Equals(TrimPath(mod.LmlDirectory), TrimPath(customRoot), StringComparison.OrdinalIgnoreCase))
            {
                // Loose layout: install.xml directly in a per-mod folder, the root acts as the lml folder.
                container = string.Equals(TrimPath(mod.FullPath), TrimPath(customRoot), StringComparison.OrdinalIgnoreCase)
                    ? null
                    : mod.FullPath;
            }
            else
            {
                container = Path.GetDirectoryName(mod.LmlDirectory);
                if (string.IsNullOrEmpty(container) || !IsUnder(container, customRoot, allowSelf: false))
                    container = null;
            }

            if (container == null) continue;

            if (!containers.TryGetValue(container, out var list))
                containers[container] = list = new List<ModItem>();
            list.Add(mod);
        }

        if (containers.Count == 0) return;

        var used = new HashSet<ModItem>();
        foreach (var (container, mods) in containers.OrderByDescending(p => p.Key.Length))
        {
            if (mods.Count != 1) continue;
            var lml = mods[0];
            foreach (var asi in asiMods)
            {
                if (used.Contains(asi)) continue;
                if (!IsUnder(asi.AsiDirectory, container, allowSelf: true)) continue;

                lml.AsiParts.Add(asi);
                lml.SizeBytes += asi.SizeBytes;
                used.Add(asi);
            }
        }

        if (used.Count > 0) asiMods.RemoveAll(used.Contains);
    }

    private static bool IsUnder(string path, string ancestor, bool allowSelf)
    {
        var p = TrimPath(path);
        var a = TrimPath(ancestor);
        if (string.Equals(p, a, StringComparison.OrdinalIgnoreCase)) return allowSelf;
        return p.StartsWith(a + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    // 有些整合包在 lml 下多套了一层包装目录（lml/包装/模块/install.xml）；
    // LML 只认 lml 下一层的模块，这里把真正含 install.xml 的文件夹作为模块返回。
    private IEnumerable<string> EnumerateModuleDirs(string lmlDir)
    {
        string[] children;
        try
        {
            children = Directory.GetDirectories(lmlDir);
        }
        catch
        {
            yield break;
        }

        foreach (var child in children.OrderBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase))
        {
            if (File.Exists(Path.Combine(child, "install.xml")))
            {
                yield return child;
                continue;
            }

            if (_customRoot.Length == 0 || !IsUnder(child, _customRoot, allowSelf: false)) continue;

            string[] inner;
            try
            {
                inner = Directory.GetDirectories(child);
            }
            catch
            {
                continue;
            }

            foreach (var nested in inner.OrderBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase))
            {
                // lml 子目录属于松散安装（容器/lml/install.xml），由松散分支处理，
                // 不能当作包装目录里的模块，否则会重复识别成名为 lml 的模组。
                if (Path.GetFileName(nested).Equals("lml", StringComparison.OrdinalIgnoreCase)) continue;
                if (File.Exists(Path.Combine(nested, "install.xml")))
                    yield return nested;
            }
        }
    }

    private static string TrimPath(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static void CollectCustomTree(string root, string primaryLml,
        List<string> lmlDirs, List<string> asiDirs)
    {
        var seenLml = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { primaryLml };

        void Walk(string dir)
        {
            List<string> children;
            try
            {
                children = Directory.GetDirectories(dir)
                    .OrderBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
            }
            catch
            {
                return;
            }

            foreach (var child in children)
            {
                if (string.Equals(Path.GetFileName(child), "lml", StringComparison.OrdinalIgnoreCase))
                {
                    if (seenLml.Add(child)) lmlDirs.Add(child);
                    continue;
                }

                if (HasAsiFiles(child)) asiDirs.Add(child);
                Walk(child);
            }
        }

        Walk(root);
    }

    private static bool HasAsiFiles(string directory)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly))
            {
                var name = Path.GetFileName(file);
                var disabled = name.EndsWith(".asi.disabled", StringComparison.OrdinalIgnoreCase);
                if (!disabled && !name.EndsWith(".asi", StringComparison.OrdinalIgnoreCase)) continue;
                var baseName = disabled ? name[..^".asi.disabled".Length] : name[..^".asi".Length];
                if (baseName.Length > 0 && !baseName.Equals("vfs", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch
        {
        }
        return false;
    }

    private List<ModItem> ScanAsiMods(List<string> warnings)
    {
        var merged = new Dictionary<string, (string Dir, string FileName, bool Enabled)>(StringComparer.OrdinalIgnoreCase);

        foreach (var dir in AsiDirs)
        {
            if (!Directory.Exists(dir)) continue;

            var found = new Dictionary<string, (string FileName, bool Enabled)>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly))
            {
                if (_deploymentEnabled && _deployment.IsDeployedTarget(file)) continue;

                var fileName = Path.GetFileName(file);
                var disabled = fileName.EndsWith(".asi.disabled", StringComparison.OrdinalIgnoreCase);
                var enabled = !disabled && fileName.EndsWith(".asi", StringComparison.OrdinalIgnoreCase);
                if (!enabled && !disabled) continue;

                var baseName = disabled
                    ? fileName[..^".asi.disabled".Length]
                    : fileName[..^".asi".Length];
                if (baseName.Length == 0) continue;
                if (baseName.Equals("vfs", StringComparison.OrdinalIgnoreCase)) continue;

                if (found.TryGetValue(baseName, out var previous))
                {
                    if (enabled && !previous.Enabled)
                    {
                        warnings.Add(Loc.F("发现重复脚本 {0}，已忽略旧的禁用副本。", fileName));
                        found[baseName] = (fileName, true);
                    }
                    else
                    {
                        warnings.Add(Loc.F("发现重复脚本：{0}", fileName));
                    }
                    continue;
                }

                found[baseName] = (fileName, enabled);
            }

            foreach (var pair in found)
            {
                if (merged.ContainsKey(pair.Key))
                {
                    warnings.Add(Loc.F("发现重复脚本 {0}，已忽略：{1}", pair.Key, Path.Combine(dir, pair.Value.FileName)));
                    continue;
                }
                merged[pair.Key] = (dir, pair.Value.FileName, pair.Value.Enabled);
            }
        }

        return merged
            .Select(pair =>
            {
                var path = Path.Combine(pair.Value.Dir, pair.Value.FileName);
                long size = 0;
                try { size = new FileInfo(path).Length; } catch { }

                var inPrimaryAsiDir = string.Equals(pair.Value.Dir, AsiDir, StringComparison.OrdinalIgnoreCase);
                var showGameRoot = !inPrimaryAsiDir &&
                    string.Equals(pair.Value.Dir, GameDir, StringComparison.OrdinalIgnoreCase);
                var location = inPrimaryAsiDir || showGameRoot
                    ? ""
                    : Path.GetRelativePath(AsiDir, pair.Value.Dir).Replace('\\', '/');

                return new ModItem
                {
                    Id = "asi|" + pair.Key,
                    Kind = ModKind.Asi,
                    Folder = pair.Key,
                    FileName = pair.Value.FileName,
                    FullPath = path,
                    AsiDirectory = pair.Value.Dir,
                    AsiLocation = location,
                    ShowGameRootAsiLocation = showGameRoot,
                    Name = pair.Key,
                    IsEnabled = pair.Value.Enabled,
                    SizeBytes = size
                };
            })
            .OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public SaveResult Save(IEnumerable<ModItem> mods)
    {
        var result = new SaveResult();
        var all = mods.ToList();

        foreach (var mod in all)
        {
            if (mod.Kind == ModKind.Asi)
            {
                ApplyAsiState(mod, result);
                continue;
            }

            foreach (var part in mod.AsiParts)
            {
                part.IsEnabled = mod.IsEnabled;
                ApplyAsiState(part, result);
            }
        }

        if (_deploymentEnabled)
        {
            var deploy = _deployment.Apply(GameDir, ModsDir, _customRoot, all);
            result.Deployment = deploy;
            result.Errors.AddRange(deploy.Errors);
        }

        var lmlMods = all.Where(m => m.Kind == ModKind.Lml).OrderBy(m => m.OrderIndex).ToList();
        var groups = lmlMods
            .GroupBy(m => string.IsNullOrEmpty(m.LmlDirectory) ? ModsDir : m.LmlDirectory,
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key,
                g => g.OrderBy(m => m.OrderIndex)
                    .Select(m => new ModsXmlEntry(m.Folder,
                        string.IsNullOrWhiteSpace(m.Name) ? m.Folder : m.Name, m.IsEnabled, m.OrderIndex))
                    .ToList(),
                StringComparer.OrdinalIgnoreCase);

        if (result.Deployment is { LmlModules.Count: > 0 })
        {
            if (!groups.TryGetValue(_gameLmlDir, out var deployedGroup))
                groups[_gameLmlDir] = deployedGroup = new List<ModsXmlEntry>();

            foreach (var module in result.Deployment.LmlModules)
            {
                deployedGroup.Add(new ModsXmlEntry(module.Folder,
                    string.IsNullOrWhiteSpace(module.Name) ? module.Folder : module.Name,
                    module.IsEnabled, module.OrderIndex));
            }

            if (!string.Equals(_gameLmlDir, ModsDir, StringComparison.OrdinalIgnoreCase) &&
                !_lmlDirs.Contains(_gameLmlDir, StringComparer.OrdinalIgnoreCase))
                _lmlDirs.Add(_gameLmlDir);
        }

        var dirs = new List<string>();
        foreach (var dir in _lmlDirs)
            if (!dirs.Contains(dir, StringComparer.OrdinalIgnoreCase)) dirs.Add(dir);
        foreach (var dir in groups.Keys)
            if (!dirs.Contains(dir, StringComparer.OrdinalIgnoreCase)) dirs.Add(dir);
        if (!dirs.Contains(ModsDir, StringComparer.OrdinalIgnoreCase)) dirs.Add(ModsDir);

        foreach (var dir in dirs)
        {
            groups.TryGetValue(dir, out var group);
            group ??= new List<ModsXmlEntry>();

            var shouldWrite = group.Count > 0
                              || (_scannedLmlCounts.TryGetValue(dir, out var scanned) && scanned > 0)
                              || (string.Equals(dir, ModsDir, StringComparison.OrdinalIgnoreCase) && Directory.Exists(dir))
                              || (_deploymentEnabled &&
                                  string.Equals(dir, _gameLmlDir, StringComparison.OrdinalIgnoreCase) &&
                                  Directory.Exists(dir));
            if (!shouldWrite) continue;

            try
            {
                WriteModsXmlFor(dir, group, result);
            }
            catch (Exception ex)
            {
                result.Errors.Add(Loc.F("写入 {0} 失败：{1}", Path.Combine(dir, "mods.xml"), ex.Message));
            }
        }

        return result;
    }

    private sealed record ModsXmlEntry(string Folder, string Name, bool Enabled, int OrderIndex);

    private void WriteModsXmlFor(string directory, List<ModsXmlEntry> lmlMods, SaveResult result)
    {
        Directory.CreateDirectory(directory);

        var ordered = lmlMods
            .GroupBy(m => m.Folder, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(m => m.OrderIndex)
            .ThenBy(m => m.Folder, StringComparer.OrdinalIgnoreCase)
            .ToList();

        _existingDocuments.TryGetValue(directory, out var document);
        var root = document?.Root;
        if (root == null || root.Name.LocalName != "ModsManager")
        {
            root = new XElement("ModsManager");
            document = new XDocument(root);
            _existingDocuments[directory] = document;
        }

        _existingNodes.TryGetValue(directory, out var oldNodes);
        oldNodes ??= new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);

        var modsElement = root.Elements().FirstOrDefault(e => e.Name.LocalName == "Mods");
        if (modsElement == null)
        {
            modsElement = new XElement("Mods");
            root.AddFirst(modsElement);
        }

        var presentFolders = ordered.Select(m => m.Folder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var element in modsElement.Elements().Where(e => e.Name.LocalName == "Mod").ToList())
        {
            var folder = ((string?)element.Attribute("folder"))?.Trim();
            if (folder == null || !presentFolders.Contains(folder))
                element.Remove();
        }

        foreach (var mod in ordered)
        {
            oldNodes.TryGetValue(mod.Folder, out var oldNode);
            var node = BuildModNode(mod, oldNode);
            var existing = modsElement.Elements().FirstOrDefault(e =>
                e.Name.LocalName == "Mod" &&
                string.Equals(((string?)e.Attribute("folder"))?.Trim(), mod.Folder, StringComparison.OrdinalIgnoreCase));

            if (existing != null) existing.ReplaceWith(node);
            else modsElement.Add(node);
        }

        var orderElement = root.Elements().FirstOrDefault(e => e.Name.LocalName == "LoadOrder");
        if (orderElement == null)
        {
            orderElement = new XElement("LoadOrder");
            root.Add(orderElement);
        }

        orderElement.RemoveNodes();
        foreach (var mod in ordered)
            orderElement.Add(new XElement("Mod", mod.Folder));

        var xmlPath = Path.Combine(directory, "mods.xml");
        if (File.Exists(xmlPath))
        {
            var backupDir = Path.Combine(AppContext.BaseDirectory, "backups");
            Directory.CreateDirectory(backupDir);
            var backupPath = Path.Combine(backupDir, $"mods_{DateTime.Now:yyyyMMdd_HHmmss_fff}.xml");
            File.Copy(xmlPath, backupPath, true);
            result.BackupPaths.Add(backupPath);
            result.BackupPath ??= backupPath;
            PruneBackups(backupDir);
        }

        var tempPath = xmlPath + ".tmp";
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(true),
            Indent = true,
            IndentChars = "  ",
            NewLineChars = "\r\n",
            NewLineHandling = NewLineHandling.Replace,
            OmitXmlDeclaration = false
        };

        using (var writer = XmlWriter.Create(tempPath, settings))
        {
            document!.Save(writer);
        }

        File.Move(tempPath, xmlPath, true);
    }

    private static XElement BuildModNode(ModsXmlEntry mod, XElement? oldNode)
    {
        var node = new XElement("Mod", new XAttribute("folder", mod.Folder));
        node.Add(new XElement("Name", string.IsNullOrWhiteSpace(mod.Name) ? mod.Folder : mod.Name));
        node.Add(new XElement("Enabled", mod.Enabled ? "true" : "false"));

        var overwrite = oldNode?.Elements().FirstOrDefault(e => e.Name.LocalName == "Overwrite")?.Value.Trim();
        node.Add(new XElement("Overwrite", string.IsNullOrWhiteSpace(overwrite) ? "false" : overwrite));

        var groups = oldNode?.Elements().FirstOrDefault(e => e.Name.LocalName == "DisabledGroups");
        node.Add(groups != null ? new XElement(groups) : new XElement("DisabledGroups"));

        if (oldNode != null)
        {
            foreach (var extra in oldNode.Elements().Where(e =>
                         e.Name.LocalName is not ("Name" or "Enabled" or "Overwrite" or "DisabledGroups")))
            {
                node.Add(new XElement(extra));
            }
        }

        return node;
    }

    private static void ApplyAsiState(ModItem mod, SaveResult result)
    {
        try
        {
            var asiDir = string.IsNullOrEmpty(mod.AsiDirectory)
                ? Path.GetDirectoryName(mod.FullPath) ?? ""
                : mod.AsiDirectory;
            var currentPath = Path.Combine(asiDir, mod.FileName);
            if (!File.Exists(currentPath))
            {
                if (File.Exists(mod.FullPath)) currentPath = mod.FullPath;
                else
                {
                    result.Errors.Add(Loc.F("{0}：脚本文件已不存在", mod.Folder));
                    return;
                }
            }

            var isDisabledOnDisk = currentPath.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase);
            if (mod.IsEnabled && isDisabledOnDisk)
            {
                var target = currentPath[..^".disabled".Length];
                if (File.Exists(target)) result.Errors.Add(Loc.F("{0}：目标文件 {1} 已存在", mod.Folder, Path.GetFileName(target)));
                else
                {
                    File.Move(currentPath, target);
                    mod.FileName = Path.GetFileName(target);
                    result.AsiChanged++;
                }
            }
            else if (!mod.IsEnabled && !isDisabledOnDisk)
            {
                var target = currentPath + ".disabled";
                if (File.Exists(target)) result.Errors.Add(Loc.F("{0}：目标文件 {1} 已存在", mod.Folder, Path.GetFileName(target)));
                else
                {
                    File.Move(currentPath, target);
                    mod.FileName = Path.GetFileName(target);
                    result.AsiChanged++;
                }
            }
        }
        catch (Exception ex)
        {
            result.Errors.Add(Loc.F("{0}：{1}", mod.Folder, ex.Message));
        }
    }

    public UninstallResult Uninstall(IEnumerable<ModItem> mods)
    {
        var result = new UninstallResult();
        var list = mods.ToList();
        if (list.Count == 0) return result;

        if (_deploymentEnabled)
        {
            _deployment.LoadManifest(GameDir);
            result.DeployedRolledBack = _deployment.RollbackForMods(list, result.Errors);
        }

        var trashRoot = Path.Combine(AppContext.BaseDirectory, "trash", DateTime.Now.ToString("yyyyMMdd_HHmmss_fff"));

        foreach (var mod in list)
        {
            try
            {
                if (mod.Kind == ModKind.Lml)
                {
                    var container = mod.ContainerPath;
                    var moveContainer = !string.IsNullOrEmpty(container) &&
                                        _customRoot.Length > 0 &&
                                        IsUnder(container, _customRoot, allowSelf: false) &&
                                        !string.Equals(TrimPath(container), TrimPath(mod.FullPath), StringComparison.OrdinalIgnoreCase) &&
                                        Directory.Exists(container);

                    if (moveContainer)
                    {
                        var containerDestination = Path.Combine(trashRoot, "lml", Path.GetFileName(TrimPath(container)));
                        Directory.CreateDirectory(Path.GetDirectoryName(containerDestination)!);
                        MoveDirectory(container, containerDestination);
                        result.Moved.Add(mod.Name);
                        result.MovedIds.Add(mod.Id);
                        foreach (var part in mod.AsiParts)
                            result.MovedIds.Add(part.Id);
                        continue;
                    }

                    if (!Directory.Exists(mod.FullPath))
                    {
                        result.Errors.Add(Loc.F("{0}：模组文件夹已不存在", mod.Folder));
                        continue;
                    }

                    var destination = Path.Combine(trashRoot, "lml", mod.Folder);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    MoveDirectory(mod.FullPath, destination);
                    result.Moved.Add(mod.Name);
                    result.MovedIds.Add(mod.Id);

                    foreach (var part in mod.AsiParts)
                    {
                        if (MoveAsiToTrash(part, trashRoot, result))
                            result.MovedIds.Add(part.Id);
                    }
                }
                else if (MoveAsiToTrash(mod, trashRoot, result))
                {
                    result.Moved.Add(mod.Name);
                    result.MovedIds.Add(mod.Id);
                }
            }
            catch (Exception ex)
            {
                result.Errors.Add(Loc.F("{0}：{1}", mod.Name, ex.Message));
            }
        }

        if (result.Moved.Count > 0) result.TrashDirectory = trashRoot;
        else TryDeleteTreeIfEmpty(trashRoot);
        return result;
    }

    private bool MoveAsiToTrash(ModItem mod, string trashRoot, UninstallResult result)
    {
        var destinationDirectory = Path.Combine(trashRoot, "root");
        Directory.CreateDirectory(destinationDirectory);

        var asiDir = string.IsNullOrEmpty(mod.AsiDirectory) ? AsiDir : mod.AsiDirectory;
        var candidates = new List<string>();
        if (File.Exists(mod.FullPath)) candidates.Add(mod.FullPath);
        var enabledPath = Path.Combine(asiDir, mod.Folder + ".asi");
        var disabledPath = enabledPath + ".disabled";
        if (File.Exists(enabledPath) && !candidates.Contains(enabledPath)) candidates.Add(enabledPath);
        if (File.Exists(disabledPath) && !candidates.Contains(disabledPath)) candidates.Add(disabledPath);

        var ini = Directory.EnumerateFiles(asiDir, "*.ini", SearchOption.TopDirectoryOnly)
            .FirstOrDefault(f => string.Equals(Path.GetFileName(f), mod.Folder + ".ini", StringComparison.OrdinalIgnoreCase));
        if (ini != null) candidates.Add(ini);

        if (candidates.Count == 0)
        {
            result.Errors.Add(Loc.F("{0}：脚本文件已不存在", mod.Folder));
            return false;
        }

        foreach (var file in candidates)
        {
            var name = Path.GetFileName(file);
            var destination = Path.Combine(destinationDirectory, name);
            var counter = 1;
            while (File.Exists(destination))
            {
                destination = Path.Combine(destinationDirectory,
                    $"{Path.GetFileNameWithoutExtension(name)}({counter++}){Path.GetExtension(name)}");
            }
            FileMove(file, destination);
        }
        return true;
    }

    public static bool IsGameRunning()
    {
        try
        {
            return Process.GetProcessesByName("RDR2").Length > 0;
        }
        catch
        {
            return false;
        }
    }

    public string? FindLaunchTarget()
    {
        var launcher = Path.Combine(GameDir, "Launcher.exe");
        if (File.Exists(launcher)) return launcher;
        var exe = Path.Combine(GameDir, "RDR2.exe");
        if (File.Exists(exe)) return exe;
        var bat = Path.Combine(GameDir, "1、点我启动游戏.bat");
        return File.Exists(bat) ? bat : null;
    }

    private static void PruneBackups(string directory)
    {
        try
        {
            var files = new DirectoryInfo(directory)
                .GetFiles("mods_*.xml")
                .OrderByDescending(f => f.CreationTimeUtc)
                .Skip(40);
            foreach (var file in files)
            {
                try { file.Delete(); } catch { }
            }
        }
        catch
        {
        }
    }

    private static void TryDeleteTreeIfEmpty(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return;
            if (Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Any()) return;
            Directory.Delete(path, true);
        }
        catch
        {
        }
    }

    private static void MoveDirectory(string source, string destination)
    {
        try
        {
            Directory.Move(source, destination);
            return;
        }
        catch (IOException)
        {
            // Directory.Move refuses to cross volumes; copy then remove instead.
        }

        try
        {
            CopyDirectory(source, destination);
            Directory.Delete(source, true);
        }
        catch
        {
            try { if (Directory.Exists(destination)) Directory.Delete(destination, true); } catch { }
            throw;
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(destination, Path.GetRelativePath(source, dir));
            Directory.CreateDirectory(target);
        }
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(destination, Path.GetRelativePath(source, file));
            File.Copy(file, target, false);
        }
    }

    private static void FileMove(string source, string destination)
    {
        try
        {
            File.Move(source, destination);
        }
        catch (IOException)
        {
            File.Copy(source, destination, false);
            File.Delete(source);
        }
    }

    private static long SafeDirectorySize(string directory)
    {
        try
        {
            long total = 0;
            foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                try { total += new FileInfo(file).Length; } catch { }
            }
            return total;
        }
        catch
        {
            return 0;
        }
    }

    private static (string? Name, string? Author, string? Version, string? Link, string? Description,
        List<string> Requires) ReadInstallXml(string path, List<string> warnings)
    {
        try
        {
            var doc = XDocument.Load(path, LoadOptions.None);
            var root = doc.Root;
            if (root == null) return (null, null, null, null, null, new List<string>());

            string? Value(string localName) => root.Elements()
                .FirstOrDefault(e => e.Name.LocalName == localName)?.Value.Trim();

            return (Value("Name"), Value("Author"), Value("Version"), Value("Link"), Value("Metadata"),
                ParseRequires(root));
        }
        catch
        {
            var folder = Path.GetFileName(Path.GetDirectoryName(path));
            warnings.Add(Loc.F("{0}/install.xml 读取失败，已使用文件夹名。", folder));
            return (null, null, null, null, null, new List<string>());
        }
    }

    private static List<string> ParseRequires(XElement root)
    {
        var result = new List<string>();
        foreach (var container in root.Elements().Where(e =>
                     e.Name.LocalName is "Requires" or "Dependencies" or "RequiredMods"))
        {
            var children = container.Elements()
                .Select(e => e.Value.Trim())
                .Where(v => v.Length > 0)
                .ToList();

            if (children.Count > 0)
            {
                result.AddRange(children);
                continue;
            }

            foreach (var part in container.Value.Split(new[] { ',', ';', '|', '\r', '\n' },
                         StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (part.Length > 0) result.Add(part);
            }
        }

        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public sealed class ConflictGroup
    {
        public required string Path { get; init; }
        public List<ModItem> Mods { get; } = new();
    }

    public List<ConflictGroup> FindConflicts(IEnumerable<ModItem> enabledMods)
    {
        var groups = new Dictionary<string, ConflictGroup>(StringComparer.OrdinalIgnoreCase);

        void AddOwner(string relativePath, ModItem owner)
        {
            if (relativePath.Length == 0) return;
            if (!groups.TryGetValue(relativePath, out var group))
            {
                group = new ConflictGroup { Path = relativePath };
                groups[relativePath] = group;
            }
            if (!group.Mods.Contains(owner)) group.Mods.Add(owner);
        }

        foreach (var mod in enabledMods)
        {
            if (!mod.IsEnabled) continue;

            if (mod.Kind == ModKind.Lml && Directory.Exists(mod.FullPath))
            {
                try
                {
                    foreach (var file in Directory.EnumerateFiles(mod.FullPath, "*", SearchOption.AllDirectories))
                    {
                        var relative = Path.GetRelativePath(mod.FullPath, file).Replace('\\', '/');
                        if (string.Equals(relative, "install.xml", StringComparison.OrdinalIgnoreCase)) continue;
                        AddOwner(relative, mod);
                    }
                }
                catch
                {
                    // A locked subfolder should not break the whole conflict report.
                }

                foreach (var part in mod.AsiParts)
                    AddOwner(part.FileName, mod);
            }
            else if (mod.Kind == ModKind.Asi)
            {
                AddOwner(mod.FileName, mod);
            }
        }

        return groups.Values
            .Where(g => g.Mods.Select(m => m.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
            .OrderBy(g => g.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
