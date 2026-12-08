namespace StockSync.Domain.Enums;

/// <summary>
/// Режим синхронизации товарных остатков
/// </summary>
public enum SyncMode
{
    /// <summary>
    /// Синхронизация остатков из актуального файла
    /// </summary>
    Normal = 1,

    /// <summary>
    /// Установка резервного остатка при отсутствии актуального файла
    /// </summary>
    Fallback = 2
}