using WinOptimizer.Infrastructure;

namespace WinOptimizer.Tweaks;

/// <summary>
/// Проверяет, относится ли параметр к защищённой ветке политик.
/// WinOptimizer не меняет владельца и ACL системных разделов автоматически:
/// такие изменения переживают откат значения и могут ослабить безопасность Windows.
/// Если запись запрещена системой, операция завершается понятной ошибкой.
/// </summary>
internal static class RegistryAcl
{
    private const string PoliciesPrefix = @"SOFTWARE\\Policies\\";

    public static bool CanRepair(RegistryEntry entry) =>
        entry.Hive == Microsoft.Win32.RegistryHive.LocalMachine
        && entry.SubKey.StartsWith(PoliciesPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Автоматическое изменение ACL отключено намеренно.
    /// Возвращаем false, чтобы вызывающий код выдал исходную ошибку доступа,
    /// а не оставлял системе изменённого владельца/разрешения после операции.
    /// </summary>
    public static bool TryGrantAdministrators(RegistryEntry entry)
    {
        if (CanRepair(entry))
            Logger.Info($"Запись в защищённый раздел политик отклонена без изменения ACL: {entry.FullKey}");

        return false;
    }
}
