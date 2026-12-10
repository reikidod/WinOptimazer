namespace WinOptimizer.Tweaks;

/// <summary>Насколько твик подтверждён измерениями (а не пересказом чужих гайдов).</summary>
public enum EvidenceLevel
{
    /// <summary>Есть замеры в независимых тестах.</summary>
    Measured,

    /// <summary>Есть техническое обоснование, но не найдено бенчмарков.</summary>
    Reasoned,

    /// <summary>Количественных данных найти не удалось: эффект не гарантирован.</summary>
    NoData,
}

/// <summary>Риск для безопасности и стабильности при применении твика (не вероятность сбоя).</summary>
public enum TweakRisk
{
    /// <summary>Пользовательская настройка, которую легко вернуть.</summary>
    Low,
    /// <summary>Меняет системное поведение; перед применением стоит прочитать описание.</summary>
    Moderate,
    /// <summary>Может ослабить защиту или повлиять на критичные системные функции.</summary>
    High
}

/// <summary>Описание твика для интерфейса.</summary>
public sealed record TweakInfo(
    string Id,
    string Title,
    string Description,
    EvidenceLevel Evidence,
    string EvidenceNote,
    bool RequiresReboot,
    string? Warning = null,
    string Category = "Система",
    /// <summary>Общий ключ группы (например firewall). Дочерние скрыты, пока группа свёрнута.</summary>
    string? GroupKey = null,
    /// <summary>True — заголовок группы со стрелкой; False при GroupKey — дочерний пункт.</summary>
    bool IsGroupHeader = false)
{
    /// <summary>Консервативная оценка последствий применения, отдельно от уровня доказанности эффекта.</summary>
    public TweakRisk Risk { get; init; } = TweakRisk.Moderate;

    /// <summary>Ограничения по редакции или сборке Windows, если они известны.</summary>
    public string? CompatibilityNote { get; init; }
}

public interface ITweak
{
    TweakInfo Info { get; }

    /// <summary>Меняет системные параметры (HKLM, схема питания): перед применением предлагается точка восстановления.</summary>
    bool RequiresRestorePoint { get; }

    bool IsApplied();

    /// <summary>Применяет твик. При ошибке не оставляет систему в полупримененном состоянии.</summary>
    void Apply();

    /// <summary>Возвращает значения, сохранённые до применения (или значения Windows по умолчанию).</summary>
    void Revert();
}
