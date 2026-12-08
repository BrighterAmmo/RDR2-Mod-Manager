using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using Rdr2ModManager.Services;

namespace Rdr2ModManager.Models;

public enum ModKind
{
    Lml,
    Asi
}

public static class ViewKeys
{
    public const string All = "all";
    public const string Lml = "lml";
    public const string Asi = "asi";
    public const string Disabled = "disabled";
    public const string Uncategorized = "uncategorized";
    public const string CategoryPrefix = "cat:";
}

public sealed class ModItem : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public required string Id { get; init; }
    public required ModKind Kind { get; init; }
    public required string Folder { get; init; }
    public required string FullPath { get; init; }

    public string FileName { get; set; } = "";
    public string AsiDirectory { get; init; } = "";
    public string AsiLocation { get; init; } = "";
    public bool ShowGameRootAsiLocation { get; init; }
    public string LmlDirectory { get; init; } = "";
    public string LocationPrefix { get; init; } = "lml";
    public bool ShowGameLmlLocation { get; init; }
    public string ContainerPath { get; set; } = "";
    public List<ModItem> AsiParts { get; } = new();
    public List<OptionalComponent> OptionalParts { get; } = new();
    public bool HasOptionalParts => OptionalParts.Count > 0;
    public string OptionalSummary => Loc.F("可选 {0}", OptionalParts.Count);
    public bool HasAsiPart => Kind == ModKind.Asi || AsiParts.Count > 0;
    public bool IsMixed => Kind == ModKind.Lml && AsiParts.Count > 0;
    public string Name { get; set; } = "";
    public string Author { get; set; } = "";
    public string Version { get; set; } = "";
    public string Link { get; set; } = "";
    public string Description { get; set; } = "";
    public long SizeBytes { get; set; }

    public List<string> Requires { get; } = new();
    public List<string> MissingPrereqs { get; } = new();
    public bool HasMissingPrereq => MissingPrereqs.Count > 0;
    public string PrereqSummary => string.Join(Loc.ListSeparator, MissingPrereqs);

    // 看板行内的红色提示文字；为空表示没有缺失前置。
    public string PrereqLabel => HasMissingPrereq ? Loc.T("缺少前置：") + PrereqSummary : "";

    private bool _isNew;
    public bool IsNew
    {
        get => _isNew;
        set
        {
            if (_isNew == value) return;
            _isNew = value;
            OnPropertyChanged();
        }
    }

    private int _conflictCount;
    public int ConflictCount
    {
        get => _conflictCount;
        set
        {
            if (_conflictCount == value) return;
            _conflictCount = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasConflict));
            OnPropertyChanged(nameof(ConflictLabel));
        }
    }

    public bool HasConflict => ConflictCount > 0;
    public string ConflictLabel => Loc.F("冲突 {0}", ConflictCount);

    private string? _issueTip;
    public string? IssueTip
    {
        get => _issueTip;
        set
        {
            if (_issueTip == value) return;
            _issueTip = value;
            OnPropertyChanged();
        }
    }

    public void SetMissingPrereqs(IEnumerable<string> missing)
    {
        MissingPrereqs.Clear();
        MissingPrereqs.AddRange(missing);
        OnPropertyChanged(nameof(HasMissingPrereq));
        OnPropertyChanged(nameof(PrereqSummary));
        OnPropertyChanged(nameof(PrereqLabel));
    }

    private bool _isEnabled;
    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled == value) return;
            _isEnabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(StatusLabel));
        }
    }

    private int _orderIndex;
    public int OrderIndex
    {
        get => _orderIndex;
        set
        {
            if (_orderIndex == value) return;
            _orderIndex = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(OrderDisplay));
        }
    }

    private string _categoryLabel = "未分类";
    public string CategoryLabel
    {
        get => _categoryLabel;
        set
        {
            if (_categoryLabel == value) return;
            _categoryLabel = value;
            OnPropertyChanged();
        }
    }

    public bool IsLml => Kind == ModKind.Lml;
    public string TypeLabel => IsMixed ? "LML+ASI" : Kind == ModKind.Lml ? "LML" : "ASI";
    public string StatusLabel => IsEnabled ? Loc.T("已启用") : Loc.T("已禁用");
    public string OrderDisplay => Kind == ModKind.Lml ? OrderIndex.ToString() : "—";
    public string AuthorDisplay => string.IsNullOrWhiteSpace(Author) ? "—" : Author;
    public string VersionDisplay => string.IsNullOrWhiteSpace(Version) ? "—" : Version;
    public string AsiPartsText => string.Join(Loc.ListSeparator, AsiParts.Select(p => p.FileName));
    public string SubLabel
    {
        get
        {
            if (Kind == ModKind.Lml)
            {
                var location = ShowGameLmlLocation ? Loc.T("游戏 lml") : LocationPrefix;
                var label = $"{location}/{Folder}";
                return IsMixed ? $"{label} + {AsiPartsText}" : label;
            }

            var asiLocation = ShowGameRootAsiLocation ? Loc.T("游戏根目录") : AsiLocation;
            return string.IsNullOrEmpty(asiLocation) ? FileName : $"{asiLocation}/{FileName}";
        }
    }

    public string SizeLabel
    {
        get
        {
            if (SizeBytes <= 0) return "—";
            string[] units = { "B", "KB", "MB", "GB" };
            double value = SizeBytes;
            var unit = 0;
            while (value >= 1024 && unit < units.Length - 1)
            {
                value /= 1024;
                unit++;
            }
            return unit == 0 ? $"{value:0} {units[unit]}" : $"{value:0.#} {units[unit]}";
        }
    }

    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(StatusLabel));
        OnPropertyChanged(nameof(ConflictLabel));
        OnPropertyChanged(nameof(OptionalSummary));
        OnPropertyChanged(nameof(PrereqSummary));
        OnPropertyChanged(nameof(SubLabel));
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class OptionalComponent : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public required string Name { get; init; }
    public required string SourcePath { get; init; }

    private bool _isEnabled;
    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (_isEnabled == value) return;
            _isEnabled = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsEnabled)));
        }
    }
}

public sealed class CategoryColumn : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public required string Key { get; init; }
    public required string Name { get; init; }
    public CategoryModel? Category { get; init; }
    public bool IsUncategorized => Category == null;
    public required IReadOnlyList<ModItem> Mods { get; init; }
    public int Count => Mods.Count;
    public string CountText => Count.ToString();
    public string Glyph => IsUncategorized ? Loc.T("未") : string.IsNullOrWhiteSpace(Name) ? Loc.T("分") : Name[..1];
    public bool IsEmpty => Mods.Count == 0;
    public bool HasMods => Mods.Count > 0;

    public bool? HeaderChecked
    {
        get
        {
            if (Mods.Count == 0) return false;
            var enabled = Mods.Count(m => m.IsEnabled);
            return enabled == 0 ? false : enabled == Mods.Count ? true : null;
        }
    }

    public void Attach()
    {
        foreach (var mod in Mods) mod.PropertyChanged += OnModPropertyChanged;
    }

    public void Detach()
    {
        foreach (var mod in Mods) mod.PropertyChanged -= OnModPropertyChanged;
    }

    private void OnModPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ModItem.IsEnabled))
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HeaderChecked)));
    }
}

public sealed class CategoryModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private string _name = "";
    public string Name
    {
        get => _name;
        set
        {
            if (_name == value) return;
            _name = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Glyph)));
        }
    }

    private int _count;
    public int Count
    {
        get => _count;
        set
        {
            if (_count == value) return;
            _count = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count)));
        }
    }

    private string? _colorHex;
    public string? ColorHex
    {
        get => _colorHex;
        set
        {
            if (string.Equals(_colorHex, value, StringComparison.OrdinalIgnoreCase)) return;
            _colorHex = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ColorHex)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasColor)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HeaderTint)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BodyTint)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TitleBrush)));
        }
    }

    public bool HasColor => TryParseColor(out _);

    // 半透明色叠在卡片底色上，明暗主题都能自然融合。
    public Brush? HeaderTint => Tint(0x38);
    public Brush? BodyTint => Tint(0x12);
    public Brush? TitleBrush => TryParseColor(out var c) ? Freeze(new SolidColorBrush(c)) : null;

    private Brush? Tint(byte alpha)
    {
        if (!TryParseColor(out var c)) return null;
        return Freeze(new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B)));
    }

    private bool TryParseColor(out Color color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(_colorHex)) return false;
        try
        {
            if (ColorConverter.ConvertFromString(_colorHex) is Color parsed)
            {
                color = parsed;
                return true;
            }
        }
        catch
        {
        }
        return false;
    }

    private static Brush Freeze(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }

    public HashSet<string> ModIds { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string Glyph => string.IsNullOrWhiteSpace(Name) ? Loc.T("分") : Name[..1];
}

public sealed class SidebarEntry : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsHeader { get; init; }
    public bool IsAction { get; init; }
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string Glyph { get; init; } = "";
    public Brush GlyphBrush { get; init; } = Brushes.White;
    public Brush GlyphBackground { get; init; } = Brushes.Transparent;

    private int _count;
    public int Count
    {
        get => _count;
        set
        {
            if (_count == value) return;
            _count = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CountText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ShowCount)));
        }
    }

    public string CountText => Count.ToString();
    public bool ShowCount => !IsHeader && !IsAction;
}

public sealed class AppConfig
{
    public string? GameDir { get; set; }
    public string? ModsDir { get; set; }
    public List<CategoryConfig> Categories { get; set; } = new();
    public double WindowWidth { get; set; } = 1280;
    public double WindowHeight { get; set; } = 820;
    public string? LastViewKey { get; set; }
    public string? Theme { get; set; }
    public string? Language { get; set; }
    public List<string>? KnownModIds { get; set; }
    public List<string>? LmlOrder { get; set; }
    public Dictionary<string, List<string>>? OptionalSelections { get; set; }
    public Dictionary<string, List<string>>? Prerequisites { get; set; }
    public List<ModProfile>? Profiles { get; set; }
}

public sealed class ModProfile
{
    public string Name { get; set; } = "";
    public List<string> EnabledIds { get; set; } = new();
}

public sealed class CategoryConfig
{
    public string Name { get; set; } = "";
    public List<string> ModIds { get; set; } = new();
    public string? Color { get; set; }
}
