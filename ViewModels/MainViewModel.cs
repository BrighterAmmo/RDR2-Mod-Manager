using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Rdr2ModManager.Models;
using Rdr2ModManager.Services;

namespace Rdr2ModManager.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private const string UncategorizedLabel = "未分类";

    private static Brush AccentBrush => ThemeService.GetBrush("Accent");
    private static Brush LmlBrush => ThemeService.GetBrush("LmlAccent");
    private static Brush AsiBrush => ThemeService.GetBrush("AsiAccent");
    private static Brush DangerBrush => ThemeService.GetBrush("Danger");
    private static Brush SuccessBrush => ThemeService.GetBrush("Success");
    private static Brush WarningBrush => ThemeService.GetBrush("Warning");
    private static Brush MutedBrush => ThemeService.GetBrush("TextMuted");
    private static Brush CategoryBrush => ThemeService.GetBrush("CategoryAccent");

    private readonly GameModService _service = new();
    private readonly AppConfig _config;
    private readonly Dictionary<string, SidebarEntry> _sidebarByKey = new(StringComparer.OrdinalIgnoreCase);

    private List<ModItem> _allMods = new();
    private List<ModItem> _lmlOrder = new();
    private List<ModItem> _selection = new();
    private string[]? _pendingSelectionIds;

    private string _gameDir = "";
    private string _modsDir = "";
    private bool _gameReady;
    private bool _isCustomModsDir;
    private string? _modsDirNotice;
    private string _searchText = "";
    private bool _isDirty;
    private bool _isSaving;
    private bool _suppressModEvents;
    private string _statusMessage = Loc.T("就绪");
    private Brush _statusBrush = MutedBrush;
    private string _statsText = Loc.T("尚未选择游戏目录");
    private string _lmlSummary = Loc.F("LML  {0} / {1} 启用", 0, 0);
    private string _asiSummary = Loc.F("ASI  {0} / {1} 启用", 0, 0);
    private string _emptyTitle = Loc.T("尚未选择游戏目录");
    private string _emptyHint = Loc.T("点击“更改目录”，选择包含 RDR2.exe 的游戏根目录。");
    private string _selectionTitle = "";
    private string _selectionSubtitle = "";
    private string _selectionPath = "";
    private string _selectionDescription = "";

    public MainViewModel()
    {
        _config = ConfigService.Load();

        BrowseGameDirCommand = new RelayCommand(_ => BrowseGameDir());
        ChooseModsDirCommand = new RelayCommand(_ => ChooseModsDir(), _ => _gameReady);
        ResetModsDirCommand = new RelayCommand(_ => ResetModsDir(), _ => _gameReady && _isCustomModsDir);
        OpenGameDirCommand = new RelayCommand(_ => OpenGameDir(), _ => _gameReady);
        RefreshCommand = new RelayCommand(_ => Refresh(), _ => _gameReady);
        SaveCommand = new RelayCommand(_ => _ = SaveAsync(), _ => _gameReady && !_isSaving);
        StartGameCommand = new RelayCommand(_ => _ = StartGameAsync(), _ => _gameReady && !_isSaving);
        EnableSelectedCommand = new RelayCommand(_ => SetSelectionEnabled(true), _ => _selection.Count > 0);
        DisableSelectedCommand = new RelayCommand(_ => SetSelectionEnabled(false), _ => _selection.Count > 0);
        MoveUpCommand = new RelayCommand(_ => Move(-1), _ => CanReorder);
        MoveDownCommand = new RelayCommand(_ => Move(1), _ => CanReorder);
        MoveTopCommand = new RelayCommand(_ => MoveToEdge(true), _ => CanReorder);
        MoveBottomCommand = new RelayCommand(_ => MoveToEdge(false), _ => CanReorder);
        SortLmlNameCommand = new RelayCommand(_ => SortLmlByName(), _ => _lmlOrder.Count > 1);
        UninstallSelectedCommand = new RelayCommand(_ => UninstallSelected(), _ => _selection.Count > 0);
        OpenSelectedFolderCommand = new RelayCommand(_ => OpenSelectedFolder(), _ => _selection.Count > 0);
        AddToCategoryCommand = new RelayCommand(_ => ShowAddToCategoryMenu(), _ => _selection.Count > 0);
        RemoveFromCategoriesCommand = new RelayCommand(_ => RemoveFromCategories(), _ => _selection.Count > 0);
        ClearSearchCommand = new RelayCommand(_ => SearchText = "", _ => SearchText.Length > 0);
        CheckConflictsCommand = new RelayCommand(_ => CheckConflicts(), _ => _gameReady);
        EditPrerequisitesCommand = new RelayCommand(_ => EditPrerequisites(), _ => _selection.Count == 1);
        NewCategoryCommand = new RelayCommand(_ => CreateCategoryFromSidebar());
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<string>? SidebarSelectionRequested;
    public event Action<IReadOnlyList<string>>? SelectionRestoreRequested;
    public event Action? CategoryCreated;

    public ObservableCollection<ModItem> VisibleMods { get; } = new();
    public ObservableCollection<SidebarEntry> Sidebar { get; } = new();
    public ObservableCollection<CategoryModel> Categories { get; } = new();
    public ObservableCollection<CategoryColumn> Columns { get; } = new();
    public ObservableCollection<CategoryColumn> PinnedColumns { get; } = new();

    public ICommand BrowseGameDirCommand { get; }
    public ICommand ChooseModsDirCommand { get; }
    public ICommand ResetModsDirCommand { get; }
    public ICommand OpenGameDirCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand StartGameCommand { get; }
    public ICommand EnableSelectedCommand { get; }
    public ICommand DisableSelectedCommand { get; }
    public ICommand MoveUpCommand { get; }
    public ICommand MoveDownCommand { get; }
    public ICommand MoveTopCommand { get; }
    public ICommand MoveBottomCommand { get; }
    public ICommand SortLmlNameCommand { get; }
    public ICommand UninstallSelectedCommand { get; }
    public ICommand OpenSelectedFolderCommand { get; }
    public ICommand AddToCategoryCommand { get; }
    public ICommand RemoveFromCategoriesCommand { get; }
    public ICommand ClearSearchCommand { get; }
    public ICommand CheckConflictsCommand { get; }
    public ICommand EditPrerequisitesCommand { get; }
    public ICommand NewCategoryCommand { get; }

    public string GameDirDisplay => _gameReady ? _gameDir : Loc.T("未选择游戏目录");
    public string GameDirTip => _gameReady ? _gameDir : Loc.T("尚未选择 RDR2 游戏目录");
    public string ModsDirDisplay => _gameReady ? _modsDir : Loc.T("未选择游戏目录");
    public string ModsDirTip
    {
        get
        {
            if (!_gameReady) return Loc.T("尚未选择 RDR2 游戏目录");
            if (!_isCustomModsDir)
                return _modsDir + "\n" + Loc.T("默认：游戏目录下的 lml 文件夹 + 游戏根目录 ASI");
            var (modsDir, asiDir) = ResolveCustomLayout(_modsDir);
            var gameLml = Path.Combine(_gameDir, "lml");
            var gameLmlTip = PathsEqual(modsDir, gameLml) ? "" : "\n" + Loc.F("兼容游戏根 LML：{0}", gameLml);
            var legacy = PathsEqual(asiDir, _gameDir) ? "" : "\n" + Loc.F("兼容游戏根目录 ASI：{0}", _gameDir);
            return Loc.F("LML：{0}\n（递归识别子文件夹中的 lml）{1}\nASI：{2}\n（递归识别子文件夹中的 ASI）{3}",
                modsDir, gameLmlTip, asiDir, legacy);
        }
    }
    public bool IsCustomModsDir => _isCustomModsDir;
    public bool IsGameMissing => !_gameReady;
    public bool IsGameReady => _gameReady;
    public double InitialWidth => _config.WindowWidth;
    public double InitialHeight => _config.WindowHeight;

    public string CurrentViewKey { get; private set; } = ViewKeys.All;
    public string CurrentViewTitle { get; private set; } = Loc.T("全部模组");
    public string CurrentViewCountText => VisibleMods.Count.ToString();

    public string StatsText
    {
        get => _statsText;
        private set { _statsText = value; Raise(); }
    }

    public string LmlSummary
    {
        get => _lmlSummary;
        private set { _lmlSummary = value; Raise(); }
    }

    public string AsiSummary
    {
        get => _asiSummary;
        private set { _asiSummary = value; Raise(); }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set { _statusMessage = value; Raise(); }
    }

    public Brush StatusBrush
    {
        get => _statusBrush;
        private set { _statusBrush = value; Raise(); }
    }

    public bool IsDirty
    {
        get => _isDirty;
        private set
        {
            if (_isDirty == value) return;
            _isDirty = value;
            Raise();
            Raise(nameof(SaveButtonText));
        }
    }

    public bool IsSaving
    {
        get => _isSaving;
        private set
        {
            if (_isSaving == value) return;
            _isSaving = value;
            Raise();
            Raise(nameof(SaveButtonText));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public string SaveButtonText => IsSaving
        ? Loc.T("正在保存…")
        : IsDirty ? Loc.T("保存更改 •") : Loc.T("保存更改");

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (_searchText == value) return;
            _searchText = value ?? "";
            Raise();
            RebuildVisible();
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool ShowEmpty => VisibleMods.Count == 0;
    public string EmptyTitle
    {
        get => _emptyTitle;
        private set { _emptyTitle = value; Raise(); }
    }
    public string EmptyHint
    {
        get => _emptyHint;
        private set { _emptyHint = value; Raise(); }
    }

    public bool HasSelection => _selection.Count > 0;
    public bool IsSingleSelection => _selection.Count == 1;
    public bool CanReorder => _selection.Count == 1 && _selection[0].Kind == ModKind.Lml;
    public IReadOnlyList<OptionalComponent> SelectionOptionalParts =>
        _selection.Count == 1 ? _selection[0].OptionalParts : Array.Empty<OptionalComponent>();
    public bool HasOptionalSelection => SelectionOptionalParts.Count > 0;
    public string SelectionTitle
    {
        get => _selectionTitle;
        private set { _selectionTitle = value; Raise(); }
    }
    public string SelectionSubtitle
    {
        get => _selectionSubtitle;
        private set { _selectionSubtitle = value; Raise(); }
    }
    public string SelectionPath
    {
        get => _selectionPath;
        private set { _selectionPath = value; Raise(); }
    }
    public string SelectionDescription
    {
        get => _selectionDescription;
        private set { _selectionDescription = value; Raise(); }
    }

    public void Initialize()
    {
        LoadCategoriesFromConfig();
        var detected = ResolveInitialGameDir();
        if (detected != null)
        {
            _gameDir = detected;
            _gameReady = true;
            _config.GameDir = detected;
            Raise(nameof(GameDirDisplay));
            Raise(nameof(GameDirTip));
            Raise(nameof(IsGameMissing));
            Raise(nameof(IsGameReady));
        }

        ResolveModsDir(readConfig: true);
        RaiseModsDirChanged();

        CurrentViewKey = ValidateViewKey(_config.LastViewKey) ?? ViewKeys.All;
        Reload();
        PersistConfig();
        if (!_gameReady)
            SetStatus("请选择游戏目录以扫描模组。", WarningBrush);
    }

    private void LoadCategoriesFromConfig()
    {
        foreach (var stored in _config.Categories)
        {
            if (string.IsNullOrWhiteSpace(stored.Name)) continue;
            if (Categories.Any(c => c.Name.Equals(stored.Name.Trim(), StringComparison.OrdinalIgnoreCase))) continue;

            var category = new CategoryModel
            {
                Name = stored.Name.Trim(),
                ColorHex = string.IsNullOrWhiteSpace(stored.Color) ? null : stored.Color.Trim()
            };
            foreach (var id in stored.ModIds)
                if (!string.IsNullOrWhiteSpace(id)) category.ModIds.Add(id);
            Categories.Add(category);
        }
    }

    private string? ResolveInitialGameDir()
    {
        if (!string.IsNullOrWhiteSpace(_config.GameDir) && IsValidGameDir(_config.GameDir))
            return Path.GetFullPath(_config.GameDir);

        foreach (var candidate in CandidateGameDirs())
        {
            if (IsValidGameDir(candidate)) return candidate;
        }
        return null;
    }

    private static IEnumerable<string> CandidateGameDirs()
    {
        yield return @"C:\Program Files\Rockstar Games\Red Dead Redemption 2";
        yield return @"C:\Program Files (x86)\Rockstar Games\Red Dead Redemption 2";

        DriveInfo[] drives;
        try { drives = DriveInfo.GetDrives(); }
        catch { drives = Array.Empty<DriveInfo>(); }

        foreach (var drive in drives)
        {
            if (!drive.IsReady || drive.DriveType != DriveType.Fixed) continue;
            var root = drive.RootDirectory.FullName;
            yield return Path.Combine(root, "SteamLibrary", "steamapps", "common", "Red Dead Redemption 2");
            yield return Path.Combine(root, "Games", "Red Dead Redemption 2");
        }
    }

    private static bool IsValidGameDir(string dir)
    {
        try
        {
            return Directory.Exists(dir) &&
                   (File.Exists(Path.Combine(dir, "RDR2.exe")) || Directory.Exists(Path.Combine(dir, "lml")));
        }
        catch
        {
            return false;
        }
    }

    private void ResolveModsDir(bool readConfig)
    {
        var defaultDir = _gameReady ? Path.Combine(_gameDir, "lml") : "";

        if (readConfig)
        {
            _isCustomModsDir = false;
            _modsDir = defaultDir;
            if (string.IsNullOrWhiteSpace(_config.ModsDir)) return;

            try
            {
                var configured = Path.GetFullPath(_config.ModsDir);
                if (!Directory.Exists(configured))
                {
                    _modsDirNotice = "配置的模组目录不存在，已使用默认 lml 目录。";
                    return;
                }
                if (PathsEqual(configured, _gameDir))
                {
                    _modsDirNotice = "配置的模组目录不能是游戏根目录，已使用默认 lml 目录。";
                    return;
                }
                if (PathsEqual(configured, defaultDir)) return;

                _modsDir = configured;
                _isCustomModsDir = true;
            }
            catch
            {
                _modsDirNotice = "配置的模组目录无效，已使用默认 lml 目录。";
            }
            return;
        }

        if (_isCustomModsDir && Directory.Exists(_modsDir)) return;

        if (_isCustomModsDir)
            _modsDirNotice = "原模组目录已不存在，已回退到默认 lml 目录。";
        _isCustomModsDir = false;
        _modsDir = defaultDir;
    }

    private void RaiseModsDirChanged()
    {
        Raise(nameof(ModsDirDisplay));
        Raise(nameof(ModsDirTip));
        Raise(nameof(IsCustomModsDir));
        CommandManager.InvalidateRequerySuggested();
    }

    private static (string ModsDir, string AsiDir) ResolveCustomLayout(string root)
    {
        var lml = Path.Combine(root, "lml");
        return Directory.Exists(lml) ? (lml, root) : (root, root);
    }

    private static bool PathsEqual(string a, string b)
    {
        try
        {
            return string.Equals(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    // 一次重扫相对上一次识别结果的差异，用于「刷新」按钮的反馈。
    private sealed record ReloadSummary(int Added, int Removed)
    {
        public static ReloadSummary Empty { get; } = new(0, 0);
        public bool HasChanges => Added > 0 || Removed > 0;
    }

    private ReloadSummary Reload()
    {
        var previousIds = _allMods.Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var warnings = new List<string>();
        _allMods = new List<ModItem>();
        _lmlOrder = new List<ModItem>();

        if (_gameReady)
        {
            if (!string.IsNullOrEmpty(_modsDirNotice))
            {
                warnings.Add(_modsDirNotice);
                _modsDirNotice = null;
            }

            var result = _service.Load(_gameDir, _isCustomModsDir ? _modsDir : null);
            _allMods = result.Mods;
            warnings.AddRange(result.Warnings);
        }

        _lmlOrder = _allMods.Where(m => m.Kind == ModKind.Lml).OrderBy(m => m.OrderIndex).ToList();
        ApplyStoredLmlOrder();
        var loadOrderRegrouped = NormalizeLmlOrderToBoard(markDirty: false);
        ApplyOptionalSelections();
        ApplyNewModDefaults();
        ResolvePrerequisites();
        ResetConflictMarks();

        foreach (var mod in _allMods)
        {
            mod.PropertyChanged += Mod_PropertyChanged;
            foreach (var optional in mod.OptionalParts)
                optional.PropertyChanged += Optional_PropertyChanged;
        }

        UpdateCategoryLabels();
        UpdateCategoryCounts();
        RebuildSidebar();
        RebuildVisible();
        UpdateSummaries();
        SetDirty(false);
        UpdateSelection(Array.Empty<ModItem>());

        if (loadOrderRegrouped) SetDirty(true);
        if (warnings.Count > 0)
            SetStatus(warnings.Count == 1 ? warnings[0] : Loc.F("{0}（另有 {1} 条提示）", warnings[0], warnings.Count - 1), WarningBrush);
        else if (loadOrderRegrouped)
            SetStatus(Loc.T("mods.xml 的加载顺序与看板分类布局不一致，已按看板重排；点击“保存更改”后写入。"), WarningBrush);
        else if (_gameReady)
            SetStatus(_isCustomModsDir
                ? Loc.F("已识别 {0} 个模组（LML {1} / ASI {2}）。保存时会同步部署到游戏目录。", _allMods.Count, _lmlOrder.Count, _allMods.Count - _lmlOrder.Count)
                : Loc.F("已识别 {0} 个模组（LML {1} / ASI {2}）。", _allMods.Count, _lmlOrder.Count, _allMods.Count - _lmlOrder.Count), MutedBrush);

        var currentIds = _allMods.Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new ReloadSummary(currentIds.Count(id => !previousIds.Contains(id)),
            previousIds.Count(id => !currentIds.Contains(id)));
    }

    private void Mod_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ModItem.IsEnabled)) return;
        if (_suppressModEvents) return;

        SetDirty(true);
        UpdateSummaries();
        SyncSidebarCounts();
        ResolvePrerequisites();
        SetStatus("有未保存的更改，点击“保存更改”后才会写入游戏。", WarningBrush);
    }

    private void Optional_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(OptionalComponent.IsEnabled)) return;
        SetDirty(true);
        SetStatus("可选组件已更改，保存后会同步部署到游戏目录。", AccentBrush);
    }

    private void ApplyOptionalSelections()
    {
        var stored = _config.OptionalSelections;
        if (stored == null) return;

        foreach (var mod in _allMods.Where(m => m.OptionalParts.Count > 0))
        {
            if (!stored.TryGetValue(mod.ContainerPath, out var names) || names == null) continue;
            var enabled = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var optional in mod.OptionalParts)
                optional.IsEnabled = enabled.Contains(optional.Name);
        }
    }

    private void RebuildSidebar()
    {
        Sidebar.Clear();
        _sidebarByKey.Clear();

        var lmlCount = _allMods.Count(m => m.Kind == ModKind.Lml);
        var asiCount = _allMods.Count(m => m.HasAsiPart);

        Sidebar.Add(new SidebarEntry { IsHeader = true, Title = Loc.T("视图") });
        AddSidebarEntry(ViewKeys.All, Loc.T("全部模组"), Loc.T("全"), AccentBrush, ThemeService.GetBrush("SoftAll"), _allMods.Count);
        AddSidebarEntry(ViewKeys.Lml, Loc.T("LML 模组"), "L", LmlBrush, ThemeService.GetBrush("SoftLml"), lmlCount);
        AddSidebarEntry(ViewKeys.Asi, Loc.T("ASI 脚本"), "A", AsiBrush, ThemeService.GetBrush("SoftAsi"), asiCount);
        AddSidebarEntry(ViewKeys.Disabled, Loc.T("已禁用"), Loc.T("禁"), DangerBrush, ThemeService.GetBrush("SoftDanger"), _allMods.Count(m => !m.IsEnabled));
        AddSidebarEntry(ViewKeys.Uncategorized, Loc.T("未分类"), Loc.T("未"), MutedBrush, ThemeService.GetBrush("SoftMuted"), _allMods.Count(m => GetCategoryOf(m) == null));

        Sidebar.Add(new SidebarEntry { IsHeader = true, Title = Loc.T("自定义分类") });
        foreach (var category in Categories)
        {
            AddSidebarEntry(ViewKeys.CategoryPrefix + category.Name, category.Name, category.Glyph,
                CategoryBrush, ThemeService.GetBrush("SoftCategory"), category.Count);
        }
        Sidebar.Add(new SidebarEntry
        {
            IsAction = true,
            Key = "action:newcat",
            Title = Loc.T("新建分类"),
            Glyph = "＋",
            GlyphBrush = AccentBrush,
            GlyphBackground = ThemeService.GetBrush("SoftAll")
        });

        if (!_sidebarByKey.ContainsKey(CurrentViewKey) && !CurrentViewKey.StartsWith(ViewKeys.CategoryPrefix, StringComparison.OrdinalIgnoreCase))
            CurrentViewKey = ViewKeys.All;

        SidebarSelectionRequested?.Invoke(CurrentViewKey);
    }

    private void AddSidebarEntry(string key, string title, string glyph, Brush glyphBrush, Brush glyphBackground, int count)
    {
        var entry = new SidebarEntry
        {
            Key = key,
            Title = title,
            Glyph = glyph,
            GlyphBrush = glyphBrush,
            GlyphBackground = glyphBackground,
            Count = count
        };
        _sidebarByKey[key] = entry;
        Sidebar.Add(entry);
    }

    private void SyncSidebarCounts()
    {
        if (_sidebarByKey.TryGetValue(ViewKeys.All, out var all)) all.Count = _allMods.Count;
        if (_sidebarByKey.TryGetValue(ViewKeys.Lml, out var lml)) lml.Count = _allMods.Count(m => m.Kind == ModKind.Lml);
        if (_sidebarByKey.TryGetValue(ViewKeys.Asi, out var asi)) asi.Count = _allMods.Count(m => m.HasAsiPart);
        if (_sidebarByKey.TryGetValue(ViewKeys.Disabled, out var disabled)) disabled.Count = _allMods.Count(m => !m.IsEnabled);
        if (_sidebarByKey.TryGetValue(ViewKeys.Uncategorized, out var uncat)) uncat.Count = _allMods.Count(m => GetCategoryOf(m) == null);
        foreach (var category in Categories)
        {
            if (_sidebarByKey.TryGetValue(ViewKeys.CategoryPrefix + category.Name, out var entry))
                entry.Count = category.Count;
        }
    }

    private void RebuildVisible()
    {
        CurrentViewTitle = Loc.T("模组看板");
        Raise(nameof(CurrentViewTitle));

        var query = SearchText.Trim();
        bool Matches(ModItem m) =>
            query.Length == 0 ||
            m.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            m.Author.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            m.Folder.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            m.AsiPartsText.Contains(query, StringComparison.OrdinalIgnoreCase);

        var pinned = new List<CategoryColumn>
        {
            new()
            {
                Key = "uncat",
                Name = Loc.T(UncategorizedLabel),
                Mods = OrderColumn(_allMods.Where(m => GetCategoryOf(m) == null && Matches(m)))
            }
        };

        var columns = new List<CategoryColumn>();
        foreach (var category in Categories)
        {
            columns.Add(new CategoryColumn
            {
                Key = ViewKeys.CategoryPrefix + category.Name,
                Name = category.Name,
                Category = category,
                Mods = OrderColumn(_allMods.Where(m => ReferenceEquals(GetCategoryOf(m), category) && Matches(m)))
            });
        }

        foreach (var column in Columns) column.Detach();
        foreach (var column in PinnedColumns) column.Detach();
        Columns.Clear();
        PinnedColumns.Clear();
        foreach (var column in columns)
        {
            column.Attach();
            Columns.Add(column);
        }
        foreach (var column in pinned)
        {
            column.Attach();
            PinnedColumns.Add(column);
        }

        VisibleMods.Clear();
        foreach (var column in pinned)
            foreach (var mod in column.Mods)
                VisibleMods.Add(mod);
        foreach (var column in columns)
            foreach (var mod in column.Mods)
                VisibleMods.Add(mod);

        Raise(nameof(CurrentViewCountText));
        Raise(nameof(ShowEmpty));
        CommandManager.InvalidateRequerySuggested();

        if (_pendingSelectionIds != null)
        {
            var ids = _pendingSelectionIds;
            _pendingSelectionIds = null;
            SelectionRestoreRequested?.Invoke(ids);
        }
    }

    private static IReadOnlyList<ModItem> OrderColumn(IEnumerable<ModItem> mods) => mods
        .OrderBy(m => m.Kind == ModKind.Lml ? 0 : 1)
        .ThenBy(m => m.Kind == ModKind.Lml ? m.OrderIndex : 0)
        .ThenBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
        .ToList();

    private CategoryModel? GetCategoryOf(ModItem mod) =>
        Categories.FirstOrDefault(c => c.ModIds.Contains(mod.Id));

    private static string TitleForView(string key)
    {
        if (key.StartsWith(ViewKeys.CategoryPrefix, StringComparison.OrdinalIgnoreCase))
            return key[ViewKeys.CategoryPrefix.Length..];
        return key switch
        {
            ViewKeys.Lml => Loc.T("LML 模组"),
            ViewKeys.Asi => Loc.T("ASI 脚本"),
            ViewKeys.Disabled => Loc.T("已禁用"),
            ViewKeys.Uncategorized => Loc.T("未分类"),
            _ => Loc.T("全部模组")
        };
    }

    private void UpdateEmptyState()
    {
        if (!_gameReady)
        {
            EmptyTitle = Loc.T("尚未选择游戏目录");
            EmptyHint = Loc.T("点击“更改目录”，选择包含 RDR2.exe 的游戏根目录。");
        }
        else if (_allMods.Count == 0)
        {
            EmptyTitle = Loc.T("未发现模组");
            EmptyHint = Loc.T("LML 模组应放在模组目录或游戏 lml 中（每个模组含 install.xml）；ASI 脚本放在模组目录或游戏根目录。");
        }
        else
        {
            EmptyTitle = Loc.T("没有匹配的模组");
            EmptyHint = Loc.T("尝试清空搜索词，或切换到其他分类。");
        }
    }

    private void UpdateCategoryLabels()
    {
        foreach (var mod in _allMods)
            mod.CategoryLabel = GetCategoryOf(mod)?.Name ?? Loc.T(UncategorizedLabel);
    }

    private void UpdateCategoryCounts()
    {
        foreach (var category in Categories)
            category.Count = _allMods.Count(m => ReferenceEquals(GetCategoryOf(m), category));
    }

    private void ApplyNewModDefaults()
    {
        var known = _config.KnownModIds;
        if (known == null)
        {
            _config.KnownModIds = _allMods.Select(m => m.Id).ToList();
            PersistConfig();
            return;
        }

        var knownSet = known.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var mod in _allMods)
        {
            if (knownSet.Contains(mod.Id)) continue;
            mod.IsNew = true;
            mod.IsEnabled = false;
        }
    }

    private void ResolvePrerequisites()
    {
        foreach (var mod in _allMods)
        {
            // 只有已启用（会实际加载）的模组才提示缺少前置；
            // 取消勾选后立即清除红色，避免“已禁用却还在报警”。
            if (!mod.IsEnabled)
            {
                mod.SetMissingPrereqs(Array.Empty<string>());
                RefreshIssueTip(mod);
                continue;
            }

            var missing = new List<string>();
            void CheckMatch(string requirement, ModItem? match)
            {
                if (match == null) missing.Add(Loc.F("{0}（未安装）", requirement));
                else if (!match.IsEnabled) missing.Add(Loc.F("{0}（已禁用）", match.Name));
            }

            foreach (var requirement in mod.Requires)
            {
                var match = _allMods.FirstOrDefault(other =>
                    !ReferenceEquals(other, mod) &&
                    (string.Equals(other.Folder, requirement, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(other.Name, requirement, StringComparison.OrdinalIgnoreCase)));
                CheckMatch(requirement, match);
            }

            // 用户手动指定的前置（install.xml 未声明依赖时使用），按模组 Id 存储。
            if (_config.Prerequisites != null &&
                _config.Prerequisites.TryGetValue(mod.Id, out var explicitIds))
            {
                foreach (var depId in explicitIds)
                {
                    var match = _allMods.FirstOrDefault(other =>
                        !ReferenceEquals(other, mod) &&
                        string.Equals(other.Id, depId, StringComparison.OrdinalIgnoreCase));
                    var label = depId.Contains('|') ? depId[(depId.IndexOf('|') + 1)..] : depId;
                    CheckMatch(match?.Name ?? label, match);
                }
            }

            mod.SetMissingPrereqs(missing.Distinct(StringComparer.CurrentCultureIgnoreCase));
            RefreshIssueTip(mod);
        }
    }

    private void ResetConflictMarks()
    {
        foreach (var mod in _allMods)
        {
            mod.ConflictCount = 0;
            RefreshIssueTip(mod);
        }
    }

    private static void RefreshIssueTip(ModItem mod)
    {
        var parts = new List<string>();
        if (mod.HasMissingPrereq) parts.Add(Loc.T("缺少前置：") + mod.PrereqSummary);
        if (mod.HasConflict) parts.Add(Loc.F("与其他模组存在 {0} 组同名文件", mod.ConflictCount));
        mod.IssueTip = parts.Count == 0 ? null : string.Join("\n", parts);
    }

    public void CheckConflicts()
    {
        if (!_gameReady) return;

        var enabled = _allMods.Where(m => m.IsEnabled).ToList();
        var groups = _service.FindConflicts(enabled);

        ResetConflictMarks();
        var perMod = new Dictionary<ModItem, int>();
        foreach (var group in groups)
        {
            foreach (var mod in group.Mods)
                perMod[mod] = perMod.GetValueOrDefault(mod) + 1;
        }

        foreach (var (mod, count) in perMod)
        {
            mod.ConflictCount = count;
            RefreshIssueTip(mod);
        }

        if (groups.Count == 0)
        {
            SetStatus("检查完成：已启用模组之间没有同名文件冲突。", SuccessBrush);
            return;
        }

        var lines = groups.Take(14).Select(g =>
            $"{g.Path}  ←  {string.Join(Loc.ListSeparator, g.Mods.Select(m => m.Name).Distinct(StringComparer.OrdinalIgnoreCase))}");
        var more = groups.Count > 14 ? Loc.F("\n… 另有 {0} 组", groups.Count - 14) : "";
        DialogWindow.Info(Owner, "检查模组冲突",
            Loc.F("已启用模组之间共发现 {0} 组同名文件冲突：\n\n{1}{2}\n\n同名文件通常由加载顺序靠后的模组覆盖；相关模组已在看板中标记。",
                groups.Count, string.Join("\n", lines), more));
        SetStatus(Loc.F("发现 {0} 组文件冲突，相关模组已标记。", groups.Count), DangerBrush);
    }

    private void UpdateSummaries()
    {
        var lml = _allMods.Where(m => m.Kind == ModKind.Lml).ToList();
        var asiScripts = _allMods.Where(m => m.Kind == ModKind.Asi).ToList();
        var asiTotal = asiScripts.Count + lml.Sum(m => m.AsiParts.Count);
        var asiEnabled = asiScripts.Count(m => m.IsEnabled)
                         + lml.Sum(m => m.IsEnabled ? m.AsiParts.Count : 0);
        LmlSummary = Loc.F("LML  {0} / {1} 启用", lml.Count(m => m.IsEnabled), lml.Count);
        AsiSummary = Loc.F("ASI  {0} / {1} 启用", asiEnabled, asiTotal);
        StatsText = _gameReady
            ? Loc.F("已识别 {0} 个模组 · LML {1} · ASI {2}", _allMods.Count, lml.Count, asiTotal)
            : Loc.T("尚未选择游戏目录");
    }

    public void SelectSidebar(string key)
    {
        if (key.StartsWith("action:", StringComparison.OrdinalIgnoreCase)) return;
        if (!_sidebarByKey.ContainsKey(key) && !key.StartsWith(ViewKeys.CategoryPrefix, StringComparison.OrdinalIgnoreCase))
            key = ViewKeys.All;

        CurrentViewKey = key;
        _config.LastViewKey = key;
        PersistConfig();
        RebuildVisible();
    }

    private string? ValidateViewKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        if (key.StartsWith(ViewKeys.CategoryPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var name = key[ViewKeys.CategoryPrefix.Length..];
            return Categories.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ? key : null;
        }
        return key is ViewKeys.All or ViewKeys.Lml or ViewKeys.Asi or ViewKeys.Disabled or ViewKeys.Uncategorized
            ? key
            : null;
    }

    public void UpdateSelection(IEnumerable<ModItem> items)
    {
        _selection = items.ToList();
        HasSelectionChanged();
    }

    private void HasSelectionChanged()
    {
        Raise(nameof(HasSelection));
        Raise(nameof(IsSingleSelection));
        Raise(nameof(CanReorder));
        Raise(nameof(SelectionOptionalParts));
        Raise(nameof(HasOptionalSelection));

        if (_selection.Count == 0)
        {
            SelectionTitle = "";
            SelectionSubtitle = "";
            SelectionPath = "";
            SelectionDescription = "";
        }
        else if (_selection.Count == 1)
        {
            var mod = _selection[0];
            SelectionTitle = mod.Name;
            SelectionSubtitle = $"{mod.TypeLabel} · {mod.AuthorDisplay} · {mod.VersionDisplay} · {mod.SizeLabel}";
            SelectionPath = mod.Kind == ModKind.Lml ? mod.FullPath : mod.FullPath;
            SelectionDescription = string.IsNullOrWhiteSpace(mod.Description)
                ? (string.IsNullOrWhiteSpace(mod.Link) ? Loc.T("无附加说明") : mod.Link)
                : mod.Description;
        }
        else
        {
            var lml = _selection.Count(m => m.Kind == ModKind.Lml);
            var asi = _selection.Count - lml;
            SelectionTitle = Loc.F("已选择 {0} 个模组", _selection.Count);
            SelectionSubtitle = $"LML {lml} · ASI {asi}";
            SelectionPath = "";
            SelectionDescription = Loc.T("可批量启用 / 禁用、加入分类或卸载。");
        }

        CommandManager.InvalidateRequerySuggested();
    }

    public void ToggleSelection()
    {
        if (_selection.Count == 0) return;
        SetSelectionEnabled(!_selection[0].IsEnabled);
    }

    private void SetSelectionEnabled(bool enabled)
    {
        if (_selection.Count == 0) return;
        foreach (var mod in _selection)
            mod.IsEnabled = enabled;
        ResolvePrerequisites();
        SetStatus(enabled ? "已标记为启用，保存后生效。" : "已标记为禁用，保存后生效。", AccentBrush);
    }

    private void Move(int delta)
    {
        if (_selection.Count != 1) return;
        var mod = _selection[0];
        if (mod.Kind != ModKind.Lml) return;

        var index = _lmlOrder.IndexOf(mod);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= _lmlOrder.Count || target == index) return;

        _lmlOrder.RemoveAt(index);
        _lmlOrder.Insert(target, mod);
        ReindexLml();
        _pendingSelectionIds = new[] { mod.Id };
        SetDirty(true);
        RebuildVisible();
        SetStatus("加载顺序已调整（仅 LML 模组），保存后写入 mods.xml。", AccentBrush);
    }

    public void MoveLmlTo(ModItem dragged, ModItem target, bool insertAfter)
    {
        if (ReferenceEquals(dragged, target)) return;
        if (dragged.Kind != ModKind.Lml || target.Kind != ModKind.Lml) return;

        var from = _lmlOrder.IndexOf(dragged);
        if (from < 0) return;
        var targetIndex = _lmlOrder.IndexOf(target);
        if (targetIndex < 0) return;

        _lmlOrder.RemoveAt(from);
        targetIndex = _lmlOrder.IndexOf(target);
        var insert = insertAfter ? targetIndex + 1 : targetIndex;
        insert = Math.Clamp(insert, 0, _lmlOrder.Count);
        if (insert == from) return;

        _lmlOrder.Insert(insert, dragged);
        ReindexLml();
        _pendingSelectionIds = new[] { dragged.Id };
        SetDirty(true);
        RebuildVisible();
        SetStatus("加载顺序已调整（拖拽，仅 LML 模组），保存后写入 mods.xml。", AccentBrush);
    }

    public void MoveModTo(ModItem dragged, CategoryColumn column, ModItem? target, bool insertAfter)
    {
        var categoryChanged = MoveModToCategory(dragged, column.Category);

        var reordered = false;
        if (dragged.Kind == ModKind.Lml)
        {
            var byColumn = new Dictionary<string, List<ModItem>>(StringComparer.OrdinalIgnoreCase)
            {
                ["uncat"] = _lmlOrder.Where(m => GetCategoryOf(m) == null).ToList()
            };
            foreach (var category in Categories)
                byColumn[ViewKeys.CategoryPrefix + category.Name] =
                    _lmlOrder.Where(m => ReferenceEquals(GetCategoryOf(m), category)).ToList();

            foreach (var list in byColumn.Values) list.Remove(dragged);

            var targetList = byColumn[column.Key];
            var index = targetList.Count;
            if (target is { Kind: ModKind.Lml })
            {
                var targetIndex = targetList.IndexOf(target);
                if (targetIndex >= 0) index = insertAfter ? targetIndex + 1 : targetIndex;
            }

            targetList.Insert(Math.Clamp(index, 0, targetList.Count), dragged);

            var ordered = new List<ModItem>();
            ordered.AddRange(byColumn["uncat"]);
            foreach (var category in Categories)
                ordered.AddRange(byColumn[ViewKeys.CategoryPrefix + category.Name]);
            _lmlOrder = ordered;
            ReindexLml();
            reordered = true;
        }

        if (!categoryChanged && !reordered) return;

        SetDirty(true);
        UpdateCategoryLabels();
        UpdateCategoryCounts();
        PersistConfig();
        RebuildSidebar();
        RebuildVisible();
        SetStatus(categoryChanged && dragged.Kind == ModKind.Lml
                ? Loc.F("已移动到分类“{0}”并调整加载顺序，保存后生效。", column.Name)
                : categoryChanged
                    ? Loc.F("已移动到分类“{0}”。", column.Name)
                    : Loc.T("加载顺序已调整（仅 LML），保存后写入 mods.xml。"),
            AccentBrush);
    }

    private bool MoveModToCategory(ModItem mod, CategoryModel? category)
    {
        var current = GetCategoryOf(mod);
        if (ReferenceEquals(current, category)) return false;

        foreach (var candidate in Categories)
            candidate.ModIds.Remove(mod.Id);
        if (category != null) category.ModIds.Add(mod.Id);
        return true;
    }

    private void MoveToEdge(bool top)
    {
        if (_selection.Count != 1) return;
        var mod = _selection[0];
        if (mod.Kind != ModKind.Lml) return;

        _lmlOrder.Remove(mod);
        if (top) _lmlOrder.Insert(0, mod);
        else _lmlOrder.Add(mod);
        ReindexLml();
        _pendingSelectionIds = new[] { mod.Id };
        SetDirty(true);
        RebuildVisible();
        SetStatus(top ? "已置顶，保存后生效。" : "已置底，保存后生效。", AccentBrush);
    }

    private void ReindexLml()
    {
        for (var i = 0; i < _lmlOrder.Count; i++)
            _lmlOrder[i].OrderIndex = i + 1;
    }

    // mods.xml 分散在每个模组容器的 lml 目录里，无法表达全局顺序；
    // manager_config 里保存的上一次顺序优先，保证重启后栏内顺序与保存时一致。
    private void ApplyStoredLmlOrder()
    {
        var stored = _config.LmlOrder;
        if (stored == null || stored.Count == 0 || _lmlOrder.Count == 0) return;

        var remaining = _lmlOrder.ToList();
        var ordered = new List<ModItem>(_lmlOrder.Count);
        foreach (var id in stored)
        {
            if (string.IsNullOrWhiteSpace(id)) continue;
            var index = remaining.FindIndex(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase));
            if (index < 0) continue;
            ordered.Add(remaining[index]);
            remaining.RemoveAt(index);
        }
        if (ordered.Count == 0) return;

        ordered.AddRange(remaining);
        _lmlOrder = ordered;
        ReindexLml();
    }

    // 看板布局就是加载顺序：未分类在最左，随后分类栏从左到右，栏内保持当前相对顺序。
    private bool NormalizeLmlOrderToBoard(bool markDirty)
    {
        if (_lmlOrder.Count == 0) return false;

        var ordered = new List<ModItem>(_lmlOrder.Count);
        ordered.AddRange(_lmlOrder.Where(m => GetCategoryOf(m) == null));
        foreach (var category in Categories)
        {
            var cat = category;
            ordered.AddRange(_lmlOrder.Where(m => ReferenceEquals(GetCategoryOf(m), cat)));
        }

        if (_lmlOrder.SequenceEqual(ordered)) return false;

        _lmlOrder = ordered;
        ReindexLml();
        if (markDirty) SetDirty(true);
        return true;
    }

    private void SortLmlByName()
    {
        if (_lmlOrder.Count <= 1) return;
        if (!DialogWindow.Confirm(Owner, "按名称排序",
                Loc.F("将按名称 A→Z 重新排列每个分类栏内 {0} 个 LML 模组的顺序。\n\n仅调整 LML 模组，ASI 脚本不受影响。", _lmlOrder.Count),
                "开始排序"))
            return;

        var ordered = new List<ModItem>();
        ordered.AddRange(_lmlOrder.Where(m => GetCategoryOf(m) == null)
            .OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(m => m.Folder, StringComparer.CurrentCultureIgnoreCase));
        foreach (var category in Categories)
            ordered.AddRange(_lmlOrder.Where(m => ReferenceEquals(GetCategoryOf(m), category))
                .OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(m => m.Folder, StringComparer.CurrentCultureIgnoreCase));

        _lmlOrder = ordered;
        ReindexLml();
        SetDirty(true);
        RebuildVisible();
        SetStatus("各分类栏内的 LML 已按名称重排，保存后生效。", AccentBrush);
    }

    private async Task SaveAsync()
    {
        if (!_gameReady || IsSaving) return;
        if (GameModService.IsGameRunning() &&
            !DialogWindow.Confirm(Owner, "游戏正在运行",
                "检测到 RDR2.exe 正在运行。LML 可能在游戏退出时重写 mods.xml，现在保存的内容可能被覆盖。\n\n仍要保存吗？",
                "仍然保存", danger: true))
            return;

        await SaveAsyncCore();
    }

    private async Task<bool> SaveAsyncCore(bool quiet = false)
    {
        if (!_gameReady)
        {
            if (!quiet) DialogWindow.Info(Owner, "无法保存", "尚未选择有效的游戏目录。");
            return false;
        }

        if (IsSaving) return false;

        IsSaving = true;
        SetStatus(Loc.T("正在保存并部署到游戏目录…"), AccentBrush);
        try
        {
            // 保存前先按看板布局（分类栏从左到右、栏内从上到下）归一化加载顺序。
            NormalizeLmlOrderToBoard(markDirty: false);
            // 部署会复制大量文件，放到后台线程，避免界面无响应。
            var result = await Task.Run(() => _service.Save(_allMods));
            return ApplySaveResult(result, quiet);
        }
        catch (Exception ex)
        {
            SetStatus(Loc.F("保存失败：{0}", ex.Message), DangerBrush);
            if (!quiet) DialogWindow.Info(Owner, "保存失败", ex.Message);
            return false;
        }
        finally
        {
            IsSaving = false;
        }
    }

    private bool SaveCore(bool quiet = false)
    {
        if (!_gameReady)
        {
            if (!quiet) DialogWindow.Info(Owner, "无法保存", "尚未选择有效的游戏目录。");
            return false;
        }

        NormalizeLmlOrderToBoard(markDirty: false);
        return ApplySaveResult(_service.Save(_allMods), quiet);
    }

    private bool ApplySaveResult(SaveResult result, bool quiet)
    {
        if (result.Errors.Count > 0)
        {
            Reload();
            SetDirty(true);
            SetStatus(Loc.F("保存时发生 {0} 个错误，请检查文件是否被占用。", result.Errors.Count), DangerBrush);
            if (!quiet)
                DialogWindow.Info(Owner, "保存失败", string.Join(Environment.NewLine, result.Errors.Take(8)));
            return false;
        }

        SetDirty(false);
        _config.KnownModIds = _allMods.Select(m => m.Id).ToList();
        _config.LmlOrder = _lmlOrder.Select(m => m.Id).ToList();
        PersistConfig();
        Reload();
        var backup = result.BackupPaths.Count switch
        {
            0 => "",
            1 => Loc.F(" 已备份：backups/{0}", Path.GetFileName(result.BackupPaths[0])),
            _ => Loc.F(" 已备份 {0} 个 mods.xml", result.BackupPaths.Count)
        };
        var asi = result.AsiChanged > 0 ? Loc.F(" 已重命名 {0} 个 ASI 文件。", result.AsiChanged) : "";
        var deploy = result.Deployment is { Ran: true } d
            ? d.Removed > 0
                ? Loc.F(" 已部署 {0} 个文件，回滚 {1} 个。", d.Copied, d.Removed)
                : Loc.F(" 已部署 {0} 个文件。", d.Copied)
            : "";
        SetStatus(Loc.T("已保存 mods.xml 与 ASI 状态。") + asi + deploy + backup, SuccessBrush);
        return true;
    }

    private void Refresh()
    {
        if (!_gameReady) return;
        if (IsDirty && !DialogWindow.Confirm(Owner, "刷新列表",
                "刷新会丢弃尚未保存的勾选与排序更改，是否继续？", "刷新"))
            return;

        var summary = Reload();
        if (summary.Added > 0)
            SetStatus(Loc.F("已重新扫描：发现 {0} 个新模组（默认不勾选，标记为“新”）。", summary.Added), SuccessBrush);
        else if (summary.Removed > 0)
            SetStatus(Loc.F("已重新扫描：{0} 个模组已不在目录中。", summary.Removed), WarningBrush);
        else
            SetStatus(Loc.T("已重新扫描模组，没有发现变化。"), MutedBrush);
    }

    private async Task StartGameAsync()
    {
        if (!_gameReady || IsSaving) return;

        if (IsDirty)
        {
            var choice = DialogWindow.Choose(Owner, "有未保存的更改",
                "启动游戏前是否保存当前勾选与加载顺序？", "保存并启动", "直接启动", "取消");
            if (choice == 2 || choice == -1) return;
            if (choice == 0 && !await SaveAsyncCore()) return;
        }

        var target = _service.FindLaunchTarget();
        if (target == null)
        {
            DialogWindow.Info(Owner, "未找到启动程序", "游戏目录中没有找到 Launcher.exe、RDR2.exe 或启动 bat。");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = target,
                WorkingDirectory = _gameDir,
                UseShellExecute = true
            });
            SetStatus("游戏已启动。", SuccessBrush);
        }
        catch (Exception ex)
        {
            DialogWindow.Info(Owner, "启动失败", ex.Message);
        }
    }

    private void BrowseGameDir()
    {
        var dialog = new OpenFolderDialog
        {
            Title = Loc.T("选择 Red Dead Redemption 2 游戏根目录"),
            Multiselect = false
        };
        if (_gameReady) dialog.InitialDirectory = _gameDir;

        if (dialog.ShowDialog() != true) return;
        var dir = dialog.FolderName;
        if (string.IsNullOrWhiteSpace(dir)) return;

        if (!IsValidGameDir(dir) &&
            !DialogWindow.Confirm(Owner, "目录可能不正确",
                "在所选目录中没有找到 RDR2.exe 或 lml 文件夹。\n仍要使用这个目录吗？", "仍然使用"))
            return;

        _gameDir = Path.GetFullPath(dir);
        _gameReady = Directory.Exists(_gameDir);
        _config.GameDir = _gameDir;
        ResolveModsDir(readConfig: false);
        PersistConfig();
        RaiseModsDirChanged();
        Reload();
        Raise(nameof(GameDirDisplay));
        Raise(nameof(GameDirTip));
        Raise(nameof(IsGameMissing));
        Raise(nameof(IsGameReady));
        SetStatus(_gameReady ? Loc.F("已切换游戏目录：{0}", _gameDir) : Loc.T("目录无效。"), _gameReady ? MutedBrush : DangerBrush);
    }

    private void ChooseModsDir()
    {
        if (!_gameReady) return;

        var dialog = new OpenFolderDialog
        {
            Title = Loc.T("选择 LML 模组目录"),
            Multiselect = false
        };
        if (Directory.Exists(_modsDir)) dialog.InitialDirectory = _modsDir;

        if (dialog.ShowDialog() != true) return;
        var dir = dialog.FolderName;
        if (string.IsNullOrWhiteSpace(dir)) return;

        string full;
        try { full = Path.GetFullPath(dir); }
        catch (Exception ex)
        {
            DialogWindow.Info(Owner, "目录无效", ex.Message);
            return;
        }
        if (!Directory.Exists(full))
        {
            DialogWindow.Info(Owner, "目录不存在", full);
            return;
        }

        if (IsDirty && !DialogWindow.Confirm(Owner, "切换模组目录",
                "切换模组目录会丢弃尚未保存的勾选与排序更改，是否继续？", "切换"))
            return;

        var defaultDir = Path.Combine(_gameDir, "lml");
        if (PathsEqual(full, _gameDir) || PathsEqual(full, defaultDir))
        {
            DialogWindow.Info(Owner, "模组目录无效",
                "模组目录不能是游戏根目录，也不能是游戏根目录下的 lml 文件夹。\n请选择单独的模组库目录。");
            return;
        }

        var hasLmlFolder = false;
        var hasModFolder = false;
        var hasAsi = false;
        try
        {
            hasLmlFolder = Directory.EnumerateDirectories(full, "lml", SearchOption.AllDirectories).Any();
            hasModFolder = Directory.EnumerateFiles(full, "install.xml", SearchOption.AllDirectories).Any();
            hasAsi = Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories).Any(f =>
            {
                var name = Path.GetFileName(f);
                return name.EndsWith(".asi", StringComparison.OrdinalIgnoreCase) ||
                       name.EndsWith(".asi.disabled", StringComparison.OrdinalIgnoreCase);
            });
        }
        catch
        {
        }

        if (!hasLmlFolder && !hasModFolder && !hasAsi &&
            !DialogWindow.Confirm(Owner, "目录中没有模组",
                "该目录下没有发现 lml 文件夹、LML 模组（install.xml）或 ASI 脚本。\n仍要将它设为模组根目录吗？", "仍然使用"))
            return;

        _config.ModsDir = full;
        _modsDir = full;
        _isCustomModsDir = true;

        PersistConfig();
        RaiseModsDirChanged();
        Reload();
        SetStatus(Loc.F("模组目录：{0}", _modsDir), MutedBrush);
    }

    private void ResetModsDir()
    {
        if (!_gameReady || !_isCustomModsDir) return;
        if (IsDirty && !DialogWindow.Confirm(Owner, "恢复默认模组目录",
                "切换模组目录会丢弃尚未保存的勾选与排序更改，是否继续？", "恢复默认"))
            return;

        _config.ModsDir = null;
        _modsDir = Path.Combine(_gameDir, "lml");
        _isCustomModsDir = false;
        PersistConfig();
        RaiseModsDirChanged();
        Reload();
        SetStatus("已恢复默认模组目录（游戏目录\\lml）。", MutedBrush);
    }

    private void OpenGameDir()
    {
        if (!_gameReady) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_gameDir}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            DialogWindow.Info(Owner, "无法打开目录", ex.Message);
        }
    }

    private void OpenSelectedFolder()
    {
        if (_selection.Count == 0) return;
        var mod = _selection[0];
        try
        {
            var args = mod.Kind == ModKind.Asi
                ? $"/select,\"{mod.FullPath}\""
                : $"\"{mod.FullPath}\"";
            Process.Start(new ProcessStartInfo("explorer.exe", args) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            DialogWindow.Info(Owner, "无法打开位置", ex.Message);
        }
    }

    private void UninstallSelected()
    {
        if (_selection.Count == 0) return;
        var count = _selection.Count;
        var trashPath = Path.Combine(AppContext.BaseDirectory, "trash", Loc.T("<时间戳>"));
        var message = Loc.F(
            "确定卸载 {0} 个模组吗？\n\n" +
            "· LML 模组：整个模组文件夹会被移动\n" +
            "· ASI 脚本：脚本文件及同名 .ini 会被移动\n" +
            "· LML+ASI 混合模组：LML 文件夹与关联 ASI 会一起移动\n" +
            "· 已部署到游戏目录的文件（含可选组件）会先自动回滚\n\n" +
            "文件不会永久删除，而是移动到：\n" +
            "{1}\n\n需要时可从该目录手动恢复。", count, trashPath);

        if (!DialogWindow.Confirm(Owner, "卸载模组", message, "卸载", danger: true))
            return;

        var result = _service.Uninstall(_selection);

        foreach (var category in Categories)
            category.ModIds.RemoveWhere(id => result.MovedIds.Contains(id));

        UpdateCategoryLabels();
        UpdateCategoryCounts();
        PersistConfig();
        Reload();
        if (result.Moved.Count > 0)
            SaveCore(quiet: true);

        if (result.Errors.Count > 0)
        {
            SetStatus(Loc.F("已卸载 {0} 个，{1} 个未能卸载。", result.Moved.Count, result.Errors.Count), DangerBrush);
            DialogWindow.Info(Owner, "部分模组未能卸载", string.Join(Environment.NewLine, result.Errors.Take(8)));
            return;
        }

        SetStatus(result.DeployedRolledBack > 0
                ? Loc.F("已卸载 {0} 个模组，并回滚 {1} 个部署文件（已移至 trash，可手动恢复）。", result.Moved.Count, result.DeployedRolledBack)
                : Loc.F("已卸载 {0} 个模组（已移至 trash，可手动恢复）。", result.Moved.Count),
            SuccessBrush);
    }

    private void RemoveFromCategories()
    {
        if (_selection.Count == 0) return;
        var ids = _selection.Select(m => m.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var category in Categories)
            category.ModIds.RemoveWhere(id => ids.Contains(id));

        UpdateCategoryLabels();
        UpdateCategoryCounts();
        PersistConfig();
        RebuildSidebar();
        RebuildVisible();
        SetStatus("已将所选模组移出所有分类。", MutedBrush);
    }

    private void ShowAddToCategoryMenu()
    {
        if (_selection.Count == 0) return;

        var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
        foreach (var category in Categories)
        {
            var item = new MenuItem { Header = category.Name };
            var captured = category;
            item.Click += (_, _) => AssignSelectionToCategory(captured);
            menu.Items.Add(item);
        }

        if (Categories.Count > 0) menu.Items.Add(new Separator());
        var createItem = new MenuItem { Header = Loc.T("新建分类…") };
        createItem.Click += (_, _) =>
        {
            var category = CreateCategoryInternal();
            if (category == null) return;
            RebuildSidebar();
            AssignSelectionToCategory(category);
        };
        menu.Items.Add(createItem);
        menu.IsOpen = true;
    }

    private void AssignSelectionToCategory(CategoryModel category)
    {
        if (_selection.Count == 0) return;
        var count = _selection.Count;
        foreach (var mod in _selection)
        {
            foreach (var other in Categories)
                other.ModIds.Remove(mod.Id);
            category.ModIds.Add(mod.Id);
        }

        UpdateCategoryLabels();
        UpdateCategoryCounts();
        PersistConfig();
        RebuildSidebar();
        RebuildVisible();
        SetStatus(Loc.F("已将 {0} 个模组加入分类“{1}”。", count, category.Name), SuccessBrush);
    }

    public void CreateCategoryFromSidebar()
    {
        var category = CreateCategoryInternal();
        if (category == null) return;
        RebuildSidebar();
        RebuildVisible();
        CategoryCreated?.Invoke();
        SetStatus(Loc.F("已创建分类“{0}”。把模组拖到新栏，或右键 → 加入分类… 即可归类。", category.Name), AccentBrush);
    }

    private CategoryModel? CreateCategoryInternal()
    {
        var name = DialogWindow.Prompt(Owner, "新建分类", "输入分类名称（例如：画质、玩法、必备前置）", "");
        if (name == null) return null;
        name = name.Trim();
        if (name.Length == 0)
        {
            DialogWindow.Info(Owner, "新建分类", "分类名称不能为空。");
            return null;
        }
        if (Categories.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            DialogWindow.Info(Owner, "新建分类", "已存在同名分类。");
            return null;
        }

        var category = new CategoryModel { Name = name };
        Categories.Add(category);
        PersistConfig();
        return category;
    }

    public void RenameCategory(CategoryModel category)
    {
        var name = DialogWindow.Prompt(Owner, "重命名分类", "输入新的分类名称：", category.Name);
        if (name == null) return;
        name = name.Trim();
        if (name.Length == 0 || name.Equals(category.Name, StringComparison.Ordinal))
        {
            if (name.Length == 0) DialogWindow.Info(Owner, "重命名分类", "分类名称不能为空。");
            return;
        }
        if (Categories.Any(c => !ReferenceEquals(c, category) && c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            DialogWindow.Info(Owner, "重命名分类", "已存在同名分类。");
            return;
        }

        var wasCurrent = CurrentViewKey.Equals(ViewKeys.CategoryPrefix + category.Name, StringComparison.OrdinalIgnoreCase);
        category.Name = name;
        if (wasCurrent)
        {
            CurrentViewKey = ViewKeys.CategoryPrefix + name;
            _config.LastViewKey = CurrentViewKey;
        }

        UpdateCategoryLabels();
        UpdateCategoryCounts();
        PersistConfig();
        RebuildSidebar();
        RebuildVisible();
        SetStatus(Loc.F("分类已重命名为“{0}”。", name), SuccessBrush);
    }

    public void DeleteCategory(CategoryModel category)
    {
        if (!DialogWindow.Confirm(Owner, "删除分类",
                Loc.F("确定删除分类“{0}”吗？\n\n模组本身不会被删除，只会回到“未分类”。", category.Name),
                "删除", danger: true))
            return;

        var wasCurrent = CurrentViewKey.Equals(ViewKeys.CategoryPrefix + category.Name, StringComparison.OrdinalIgnoreCase);
        Categories.Remove(category);
        category.ModIds.Clear();
        if (wasCurrent) CurrentViewKey = ViewKeys.Uncategorized;

        NormalizeLmlOrderToBoard(markDirty: true);
        UpdateCategoryLabels();
        UpdateCategoryCounts();
        PersistConfig();
        RebuildSidebar();
        RebuildVisible();
        SetStatus("分类已删除，相关模组已回到未分类。", MutedBrush);
    }

    public void MoveCategory(CategoryModel category, int delta)
    {
        var index = Categories.IndexOf(category);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= Categories.Count) return;

        Categories.Move(index, target);
        ApplyCategoryOrder();
        SetDirty(true);
        PersistConfig();
        RebuildSidebar();
        RebuildVisible();
        SetStatus(Loc.F("分类“{0}”已{1}，加载顺序相应调整，保存后生效。", category.Name,
            delta < 0 ? Loc.T("左移") : Loc.T("右移")), AccentBrush);
    }

    public void MoveCategoryTo(CategoryModel category, CategoryModel? target, bool insertAfter)
    {
        if (ReferenceEquals(category, target)) return;
        var from = Categories.IndexOf(category);
        if (from < 0) return;

        Categories.Remove(category);
        var insert = 0;
        if (target != null)
        {
            var targetIndex = Categories.IndexOf(target);
            if (targetIndex < 0)
            {
                Categories.Insert(from, category);
                return;
            }
            insert = insertAfter ? targetIndex + 1 : targetIndex;
        }

        Categories.Insert(Math.Clamp(insert, 0, Categories.Count), category);
        ApplyCategoryOrder();
        SetDirty(true);
        UpdateCategoryCounts();
        PersistConfig();
        RebuildSidebar();
        RebuildVisible();
        SetStatus(Loc.F("分类“{0}”位置已调整，右侧分类的模组排在其后，保存后生效。", category.Name), AccentBrush);
    }

    private void ApplyCategoryOrder() => NormalizeLmlOrderToBoard(markDirty: false);

    private void EditPrerequisites()
    {
        var mod = _selection.FirstOrDefault();
        if (mod == null) return;

        var candidates = _allMods.Where(m => !ReferenceEquals(m, mod)).ToList();
        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (_config.Prerequisites != null &&
            _config.Prerequisites.TryGetValue(mod.Id, out var current) && current != null)
            selected.UnionWith(current);

        var chosen = PrerequisitePickerWindow.Pick(Owner, Loc.T("设置前置依赖"),
            Loc.F("选择启用“{0}”前必须先启用的模组：", mod.Name), candidates, selected);
        if (chosen == null) return;

        if (chosen.Count == 0)
            _config.Prerequisites?.Remove(mod.Id);
        else
        {
            _config.Prerequisites ??= new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            _config.Prerequisites[mod.Id] = chosen;
        }

        PersistConfig();
        ResolvePrerequisites();
        SetStatus(chosen.Count == 0
            ? Loc.F("已清除“{0}”的前置依赖。", mod.Name)
            : Loc.F("已设置“{0}”的前置依赖。", mod.Name), AccentBrush);
    }

    public void ShowProfilesMenu(UIElement anchor)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };

        var save = new MenuItem { Header = Loc.T("保存当前勾选为模组包…"), IsEnabled = _gameReady };
        save.Click += (_, _) => SaveCurrentProfile();
        menu.Items.Add(save);
        menu.Items.Add(new Separator());

        var profiles = _config.Profiles ?? new List<ModProfile>();
        if (profiles.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = Loc.T("（还没有模组包）"), IsEnabled = false });
        }
        else
        {
            foreach (var profile in profiles)
            {
                var item = new MenuItem
                {
                    Header = Loc.F("{0}（{1} 个模组）", profile.Name, profile.EnabledIds.Count)
                };

                var apply = new MenuItem { Header = Loc.T("应用此模组包") };
                apply.Click += (_, _) => ApplyProfile(profile);
                var overwrite = new MenuItem { Header = Loc.T("用当前勾选覆盖") };
                overwrite.Click += (_, _) => OverwriteProfile(profile);
                var rename = new MenuItem { Header = Loc.T("重命名…") };
                rename.Click += (_, _) => RenameProfile(profile);
                var delete = new MenuItem { Header = Loc.T("删除…") };
                delete.Click += (_, _) => DeleteProfile(profile);

                item.Items.Add(apply);
                item.Items.Add(overwrite);
                item.Items.Add(new Separator());
                item.Items.Add(rename);
                item.Items.Add(delete);
                menu.Items.Add(item);
            }
        }

        menu.IsOpen = true;
    }

    private void SaveCurrentProfile()
    {
        if (!_gameReady) return;
        var name = DialogWindow.Prompt(Owner, "新建模组包",
            "输入模组包名称（保存当前的勾选组合，之后可一键恢复）：", "");
        if (name == null) return;
        name = name.Trim();
        if (name.Length == 0)
        {
            DialogWindow.Info(Owner, "新建模组包", "模组包名称不能为空。");
            return;
        }
        _config.Profiles ??= new List<ModProfile>();
        if (_config.Profiles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            DialogWindow.Info(Owner, "新建模组包", "已存在同名模组包。");
            return;
        }

        var enabled = _allMods.Where(m => m.IsEnabled).Select(m => m.Id).ToList();
        if (enabled.Count == 0 &&
            !DialogWindow.Confirm(Owner, "新建模组包", "当前没有勾选任何模组，仍要保存这个空模组包吗？", "仍然保存"))
            return;

        _config.Profiles.Add(new ModProfile { Name = name, EnabledIds = enabled });
        PersistConfig();
        SetStatus(Loc.F("已保存模组包“{0}”（{1} 个模组）。", name, enabled.Count), SuccessBrush);
    }

    private void ApplyProfile(ModProfile profile)
    {
        if (!_gameReady) return;

        var ids = profile.EnabledIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        _suppressModEvents = true;
        try
        {
            foreach (var mod in _allMods)
                mod.IsEnabled = ids.Contains(mod.Id);
        }
        finally
        {
            _suppressModEvents = false;
        }

        SetDirty(true);
        UpdateSummaries();
        SyncSidebarCounts();
        ResolvePrerequisites();
        SetStatus(Loc.F("已应用模组包“{0}”（启用 {1} 个模组），点击“保存更改”后写入游戏。",
            profile.Name, _allMods.Count(m => m.IsEnabled)), AccentBrush);
    }

    private void OverwriteProfile(ModProfile profile)
    {
        if (!_gameReady) return;
        if (!DialogWindow.Confirm(Owner, "覆盖模组包",
                Loc.F("用当前勾选覆盖模组包“{0}”吗？", profile.Name), "覆盖"))
            return;

        profile.EnabledIds = _allMods.Where(m => m.IsEnabled).Select(m => m.Id).ToList();
        PersistConfig();
        SetStatus(Loc.F("已用当前勾选更新模组包“{0}”（{1} 个模组）。", profile.Name, profile.EnabledIds.Count), SuccessBrush);
    }

    private void RenameProfile(ModProfile profile)
    {
        var name = DialogWindow.Prompt(Owner, "重命名模组包", "输入新的模组包名称：", profile.Name);
        if (name == null) return;
        name = name.Trim();
        if (name.Length == 0)
        {
            DialogWindow.Info(Owner, "重命名模组包", "模组包名称不能为空。");
            return;
        }
        if (_config.Profiles != null &&
            _config.Profiles.Any(p => !ReferenceEquals(p, profile) && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            DialogWindow.Info(Owner, "重命名模组包", "已存在同名模组包。");
            return;
        }

        profile.Name = name;
        PersistConfig();
        SetStatus(Loc.F("模组包已重命名为“{0}”。", name), SuccessBrush);
    }

    private void DeleteProfile(ModProfile profile)
    {
        if (!DialogWindow.Confirm(Owner, "删除模组包",
                Loc.F("删除模组包“{0}”吗？模组本身不会受影响。", profile.Name), "删除", danger: true))
            return;

        _config.Profiles?.Remove(profile);
        PersistConfig();
        SetStatus(Loc.F("已删除模组包“{0}”。", profile.Name), MutedBrush);
    }

    public void ShowCategoryAdminMenu(CategoryModel category, UIElement anchor)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
        var rename = new MenuItem { Header = Loc.T("重命名分类…") };
        rename.Click += (_, _) => RenameCategory(category);
        var color = new MenuItem { Header = Loc.T("分类颜色") };
        AddColorItems(category, color.Items);
        var left = new MenuItem { Header = Loc.T("左移") };
        left.Click += (_, _) => MoveCategory(category, -1);
        var right = new MenuItem { Header = Loc.T("右移") };
        right.Click += (_, _) => MoveCategory(category, 1);
        var delete = new MenuItem { Header = Loc.T("删除分类…") };
        delete.Click += (_, _) => DeleteCategory(category);
        menu.Items.Add(rename);
        menu.Items.Add(color);
        menu.Items.Add(new Separator());
        menu.Items.Add(left);
        menu.Items.Add(right);
        menu.Items.Add(new Separator());
        menu.Items.Add(delete);
        menu.IsOpen = true;
    }

    private static readonly (string Name, string Hex)[] CategoryPalette =
    {
        ("红色", "#C0392B"),
        ("橙色", "#C2571B"),
        ("琥珀", "#B7791F"),
        ("绿色", "#1E8449"),
        ("青色", "#0E7490"),
        ("蓝色", "#1F6FEB"),
        ("靛蓝", "#4C4CCF"),
        ("紫色", "#8E44AD"),
        ("粉色", "#B03A6E"),
        ("棕色", "#7B5E3B"),
        ("灰色", "#5F6B7A"),
    };

    public void ShowColorMenu(CategoryModel category, UIElement anchor)
    {
        var menu = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
        AddColorItems(category, menu.Items);
        menu.IsOpen = true;
    }

    private void AddColorItems(CategoryModel category, ItemCollection items)
    {
        var none = new MenuItem
        {
            Header = Loc.T("无颜色（默认）"),
            IsCheckable = true,
            IsChecked = category.ColorHex == null
        };
        none.Click += (_, _) => SetCategoryColor(category, null);
        items.Add(none);
        items.Add(new Separator());

        foreach (var (name, hex) in CategoryPalette)
        {
            var item = new MenuItem
            {
                Header = Loc.T(name),
                Icon = MakeSwatch(hex),
                IsCheckable = true,
                IsChecked = string.Equals(category.ColorHex, hex, StringComparison.OrdinalIgnoreCase)
            };
            var capturedName = name;
            item.Click += (_, _) => SetCategoryColor(category, hex, capturedName);
            items.Add(item);
        }
    }

    private static Border MakeSwatch(string hex)
    {
        Brush brush = Brushes.Gray;
        try
        {
            if (ColorConverter.ConvertFromString(hex) is Color color)
                brush = new SolidColorBrush(color);
        }
        catch
        {
        }
        if (brush.CanFreeze) brush.Freeze();
        return new Border
        {
            Width = 14,
            Height = 14,
            CornerRadius = new CornerRadius(3),
            Background = brush,
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0))
        };
    }

    private void SetCategoryColor(CategoryModel category, string? hex, string? colorName = null)
    {
        if (string.Equals(category.ColorHex, hex, StringComparison.OrdinalIgnoreCase)) return;
        category.ColorHex = hex;
        PersistConfig();
        SetStatus(hex == null
                ? Loc.F("已恢复“{0}”的默认颜色。", category.Name)
                : Loc.F("已把“{0}”设为{1}。", category.Name, colorName == null ? hex : Loc.T(colorName)),
            AccentBrush);
    }

    private void SetCurrentView(string key, bool notifyUi)
    {
        CurrentViewKey = key;
        _config.LastViewKey = key;
        PersistConfig();
        RebuildVisible();
        if (notifyUi) SidebarSelectionRequested?.Invoke(key);
    }

    public bool ConfirmClose()
    {
        if (!IsDirty) return true;
        var choice = DialogWindow.Choose(Owner, "退出 RDR2 Mod Manager",
            "当前有未保存的勾选 / 排序更改。", "保存并退出", "直接退出", "取消");
        return choice switch
        {
            0 => SaveCore(),
            1 => true,
            _ => false
        };
    }

    public void PersistWindowSize(double width, double height)
    {
        _config.WindowWidth = width;
        _config.WindowHeight = height;
        PersistConfig();
    }

    private void PersistConfig()
    {
        _config.GameDir = string.IsNullOrWhiteSpace(_gameDir) ? _config.GameDir : _gameDir;
        _config.Categories = Categories.Select(c => new CategoryConfig
        {
            Name = c.Name,
            ModIds = c.ModIds.ToList(),
            Color = c.ColorHex
        }).ToList();
        _config.LastViewKey = CurrentViewKey;
        _config.Theme = ThemeService.CurrentName;
        _config.Language = Loc.Language;
        _config.OptionalSelections = _allMods
            .Where(m => m.OptionalParts.Count > 0 && m.ContainerPath.Length > 0)
            .GroupBy(m => m.ContainerPath, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => g.First().OptionalParts.Where(o => o.IsEnabled).Select(o => o.Name).ToList(),
                StringComparer.OrdinalIgnoreCase);
        ConfigService.Save(_config);
    }

    public void RefreshTheme()
    {
        RebuildSidebar();
        if (ThemeService.GetKey(_statusBrush) is { } key)
            StatusBrush = ThemeService.GetBrush(key);
    }

    public void PersistTheme()
    {
        _config.Theme = ThemeService.CurrentName;
        PersistConfig();
    }

    public void ApplyLanguage()
    {
        foreach (var mod in _allMods)
        {
            mod.RefreshLocalization();
        }
        UpdateCategoryLabels();
        Raise(nameof(GameDirDisplay));
        Raise(nameof(GameDirTip));
        Raise(nameof(ModsDirDisplay));
        Raise(nameof(ModsDirTip));
        Raise(nameof(SaveButtonText));
        RebuildSidebar();
        UpdateEmptyState();
        RebuildVisible();
        UpdateSummaries();
        if (_selection.Count > 0) HasSelectionChanged();
        SetDirty(IsDirty);
        SetStatus(IsDirty ? Loc.T("有未保存的更改，点击“保存更改”后才会写入游戏。") : Loc.T("就绪"),
            IsDirty ? WarningBrush : MutedBrush);
    }

    private void SetStatus(string message, Brush brush)
    {
        StatusMessage = Loc.T(message);
        StatusBrush = brush;
    }

    private void SetDirty(bool value) => IsDirty = value;

    private static Window? Owner => Application.Current?.MainWindow;

    private void Raise([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
