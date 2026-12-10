using WinOptimizer.Infrastructure;
using WinOptimizer.Tweaks;

namespace WinOptimizer.ViewModels;

/// <summary>Карточка одного твика: текущее состояние в системе и желаемое состояние (переключатель).</summary>
public sealed class TweakViewModel : ObservableObject
{
    private bool _isApplied;
    private bool _isSelected;
    private bool _isAvailable = true;
    private string? _errorText;

    public TweakViewModel(ITweak tweak)
    {
        Tweak = tweak ?? throw new ArgumentNullException(nameof(tweak));
    }

    public ITweak Tweak { get; }

    public string Title => Tweak.Info.Title;

    public string Category => Tweak.Info.Category;

    public string? GroupKey => Tweak.Info.GroupKey;

    public bool IsGroupHeader => Tweak.Info.IsGroupHeader;

    public bool IsGroupChild => !string.IsNullOrEmpty(GroupKey) && !IsGroupHeader;

    private bool _isGroupExpanded;

    public bool IsGroupExpanded
    {
        get => _isGroupExpanded;
        set
        {
            if (SetField(ref _isGroupExpanded, value))
                OnPropertyChanged(nameof(GroupArrow));
        }
    }

    public string GroupArrow => IsGroupExpanded ? "▼" : "▶";

    public string Description => Tweak.Info.Description;

    public string? Warning => Tweak.Info.Warning;

    public bool HasWarning => !string.IsNullOrWhiteSpace(Tweak.Info.Warning);

    public string EvidenceNote => Tweak.Info.EvidenceNote;

    public EvidenceLevel Evidence => Tweak.Info.Evidence;

    public TweakRisk Risk => Tweak.Info.Risk;

    public string RiskLabel => Risk switch
    {
        TweakRisk.Low => "Низкий риск",
        TweakRisk.High => "Высокий риск",
        _ => "Средний риск",
    };

    public string? CompatibilityNote => Tweak.Info.CompatibilityNote;

    public bool HasCompatibilityNote => !string.IsNullOrWhiteSpace(CompatibilityNote);

    public string EvidenceLabel => Tweak.Info.Evidence switch
    {
        EvidenceLevel.Measured => "Есть замеры",
        EvidenceLevel.Reasoned => "Только обоснование",
        _ => "Нет данных",
    };

    /// <summary>Текст подсказки «?» при наведении.</summary>
    public string HelpTip
    {
        get
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(Description);
            sb.AppendLine();
            sb.Append("Насколько помогает: ").Append(EvidenceLabel).AppendLine(".");
            sb.Append("Риск применения: ").Append(RiskLabel).AppendLine(".");
            if (HasCompatibilityNote)
                sb.Append("Совместимость: ").AppendLine(CompatibilityNote);
            if (!string.IsNullOrWhiteSpace(EvidenceNote))
                sb.AppendLine(EvidenceNote);
            if (HasWarning)
            {
                sb.AppendLine();
                sb.Append("⚠ ").Append(Warning);
            }
            if (RequiresReboot)
            {
                sb.AppendLine();
                sb.Append("После применения нужна перезагрузка.");
            }
            return sb.ToString().Trim();
        }
    }

    public bool RequiresReboot => Tweak.Info.RequiresReboot;

    public bool RequiresRestorePoint => Tweak.RequiresRestorePoint;

    /// <summary>Применён ли твик в системе прямо сейчас.</summary>
    public bool IsApplied
    {
        get => _isApplied;
        private set
        {
            if (SetField(ref _isApplied, value))
            {
                OnPropertyChanged(nameof(IsChanged));
            }
        }
    }

    /// <summary>Желаемое состояние (положение переключателя).</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetField(ref _isSelected, value))
            {
                OnPropertyChanged(nameof(IsChanged));
            }
        }
    }

    public bool IsChanged => IsSelected != IsApplied;

    /// <summary>False, если состояние твика прочитать не удалось: переключатель блокируется.</summary>
    public bool IsAvailable
    {
        get => _isAvailable;
        private set => SetField(ref _isAvailable, value);
    }

    public string? ErrorText
    {
        get => _errorText;
        set
        {
            if (SetField(ref _errorText, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrEmpty(_errorText);

    /// <summary>Обновляет состояние после чтения из системы и сбрасывает ожидающее изменение.</summary>
    public void SetState(bool? applied, string? error)
    {
        IsAvailable = applied.HasValue;
        IsApplied = applied ?? false;
        IsSelected = IsApplied;
        ErrorText = error;
    }
}
