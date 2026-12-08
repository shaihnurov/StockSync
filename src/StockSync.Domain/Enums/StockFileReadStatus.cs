namespace StockSync.Domain.Enums;

/// <summary>
/// Состояние результата чтения файла товарных остатков
/// </summary>
public enum StockFileReadStatus
{
    /// <summary>
    /// Файл успешно прочитан
    /// </summary>
    Success = 0,

    /// <summary>
    /// Файл не найден
    /// </summary>
    NotFound = 1,

    /// <summary>
    /// Возникла ошибка при чтении файла
    /// </summary>
    ReadFailed = 2,

    /// <summary>
    /// Файл имеет некорректный формат
    /// </summary>
    InvalidFormat = 3
}