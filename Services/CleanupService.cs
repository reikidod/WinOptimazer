using System.Globalization;

namespace WinOptimizer.Services;

/// <param name="Files">Сколько файлов удалено (или было бы удалено при сканировании).</param>
/// <param name="Skipped">Сколько пропущено: свежие файлы, занятые программами, нет доступа, ссылки.</param>
/// <param name="Bytes">Объём освобождённого (или освободимого) места.</param>
public sealed record CleanupResult(int Files, int Skipped, long Bytes);

public sealed record CleanupProgress(int Scanned, int Eligible, int Skipped, long Bytes);

public interface ICleanupService
{
    /// <summary>Считает, сколько места можно освободить. Ничего не удаляет.</summary>
    CleanupResult Scan();

    /// <summary>Удаляет подходящие временные файлы.</summary>
    CleanupResult Clean();

    Task<CleanupResult> ScanAsync(
        IProgress<CleanupProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<CleanupResult> CleanAsync(
        IProgress<CleanupProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Очистка временных файлов. Консервативна по построению: трогает только файлы старше порога
/// (по умолчанию сутки), не заходит в ссылки и никогда не работает с корнем диска.
/// Перечисляет элементы лениво, не материализуя содержимое каждой папки в памяти.
/// </summary>
public sealed class CleanupService : ICleanupService
{
    private readonly IReadOnlyList<string> _roots;
    private readonly TimeSpan _minAge;

    public CleanupService(IEnumerable<string> roots, TimeSpan? minAge = null)
    {
        ArgumentNullException.ThrowIfNull(roots);

        var normalized = new List<string>();
        foreach (var root in roots)
        {
            var full = Path.GetFullPath(root);
            if (string.Equals(Path.GetPathRoot(full), full, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"Корень диска нельзя использовать для очистки: {root}", nameof(roots));

            // «C:\Temp» и «C:\Temp\» — одна папка: без нормализации файлы посчитались бы дважды.
            full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!normalized.Contains(full, StringComparer.OrdinalIgnoreCase))
                normalized.Add(full);
        }

        _roots = normalized;
        _minAge = minAge ?? TimeSpan.FromHours(24);
    }

    /// <summary>Временные папки текущего пользователя и Windows.</summary>
    public static CleanupService ForWindowsTemp() => new(
    [
        Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"),
    ]);

    public CleanupResult Scan() => Run(delete: false, progress: null, CancellationToken.None);

    public CleanupResult Clean() => Run(delete: true, progress: null, CancellationToken.None);

    public Task<CleanupResult> ScanAsync(
        IProgress<CleanupProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        Task.Run(() => Run(delete: false, progress: progress, cancellationToken: cancellationToken), cancellationToken);

    public Task<CleanupResult> CleanAsync(
        IProgress<CleanupProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        Task.Run(() => Run(delete: true, progress: progress, cancellationToken: cancellationToken), cancellationToken);

    private CleanupResult Run(
        bool delete,
        IProgress<CleanupProgress>? progress,
        CancellationToken cancellationToken)
    {
        var files = 0;
        var skipped = 0;
        var scanned = 0;
        long bytes = 0;
        var cutoff = DateTime.UtcNow - _minAge;
        cancellationToken.ThrowIfCancellationRequested();

        void ReportProgress() =>
            progress?.Report(new CleanupProgress(scanned, files, skipped, bytes));

        void ReportIfNeeded()
        {
            if (scanned % 32 == 0)
                ReportProgress();
        }

        try
        {
            foreach (var root in _roots)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Directory.Exists(root))
                    Walk(new DirectoryInfo(root), isRoot: true);
            }
        }
        catch (OperationCanceledException)
        {
            ReportProgress();
            throw;
        }

        ReportProgress();
        return new CleanupResult(files, skipped, bytes);

        void Walk(DirectoryInfo directory, bool isRoot)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                // Проверяем и сам корень: он тоже может оказаться junction/symlink.
                if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    skipped++;
                    ReportIfNeeded();
                    return;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                skipped++;
                ReportIfNeeded();
                return;
            }

            IEnumerable<FileSystemInfo> entries;
            try
            {
                // Enumeration is intentionally lazy: large Temp folders do not allocate a second list of all entries.
                entries = directory.EnumerateFileSystemInfos();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                skipped++;
                ReportIfNeeded();
                return;
            }

            try
            {
                foreach (var entry in entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    scanned++;

                    FileAttributes attributes;
                    try
                    {
                        attributes = entry.Attributes;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        skipped++;
                        ReportIfNeeded();
                        continue;
                    }

                    // Ссылки не разворачиваем: иначе удаление пошло бы за пределы временной папки.
                    if (attributes.HasFlag(FileAttributes.ReparsePoint))
                    {
                        skipped++;
                        ReportIfNeeded();
                        continue;
                    }

                    if (entry is DirectoryInfo subdirectory)
                    {
                        Walk(subdirectory, isRoot: false);
                        ReportIfNeeded();
                        continue;
                    }

                    if (entry is not FileInfo file)
                    {
                        ReportIfNeeded();
                        continue;
                    }

                    try
                    {
                        if (file.LastWriteTimeUtc > cutoff)
                        {
                            skipped++;
                            ReportIfNeeded();
                            continue;
                        }

                        var length = file.Length;
                        if (delete)
                        {
                            file.IsReadOnly = false;
                            file.Delete();
                        }

                        files++;
                        bytes += length;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // Файл занят процессом или нет прав: это нормальная ситуация для временных папок.
                        skipped++;
                    }

                    ReportIfNeeded();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Ошибка перечисления одного каталога не должна останавливать очистку остальных корней.
                skipped++;
                ReportIfNeeded();
            }

            if (delete && !isRoot)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    if (!directory.EnumerateFileSystemInfos().Any())
                        directory.Delete();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Папка занята — оставляем.
                }
            }
        }
    }
}

public static class ByteSize
{
    private static readonly string[] Units = ["Б", "КБ", "МБ", "ГБ", "ТБ"];

    public static string Format(long bytes)
    {
        if (bytes <= 0)
            return "0 Б";

        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        var format = unit == 0 || value >= 100 ? "0" : "0.#";
        return string.Create(CultureInfo.CurrentCulture, $"{value.ToString(format, CultureInfo.CurrentCulture)} {Units[unit]}");
    }
}
