namespace StockSync.Domain.Enums;

/// <summary>
/// Причина возникновения ошибки или предупреждения при синхронизации товарных остатков
/// </summary>
public enum FailureReason
{
    /// <summary>
    /// Неизвестная причина ошибки
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// Некорректный штрихкод товара
    /// </summary>
    InvalidBarcode = 1,

    /// <summary>
    /// Некорректное значение остатка
    /// </summary>
    InvalidAmount = 2,

    /// <summary>
    /// Отрицательное значение остатка
    /// </summary>
    NegativeAmount = 3,

    /// <summary>
    /// Превышение допустимого значения остатка
    /// </summary>
    AmountLimitExceeded = 4,

    /// <summary>
    /// Некорректный формат строки файла
    /// </summary>
    InvalidRowFormat = 5,

    /// <summary>
    /// Повторяющийся штрихкод, все вхождения которого исключены из синхронизации
    /// </summary>
    DuplicateBarcode = 6,

    /// <summary>
    /// Наличие разных остатков для одного штрихкода
    /// </summary>
    ConflictingBarcode = 7,

    /// <summary>
    /// Штрихкод не найден среди карточек Wildberries
    /// </summary>
    ProductMappingNotFound = 8,

    /// <summary>
    /// Штрихкод связан с несколькими идентификаторами размеров
    /// </summary>
    AmbiguousProductMapping = 9,

    /// <summary>
    /// Несколько штрихкодов соответствуют одному идентификатору размера товара
    /// </summary>
    ConflictingChrtId = 10,

    /// <summary>
    /// Ошибка взаимодействия с API Wildberries
    /// </summary>
    WildberriesApiError = 11,

    /// <summary>
    /// Постоянная ошибка обновления остатка товара
    /// </summary>
    PermanentProductError = 12,

    /// <summary>
    /// Фактический остаток не соответствует отправленному
    /// </summary>
    StockVerificationFailed = 13
}