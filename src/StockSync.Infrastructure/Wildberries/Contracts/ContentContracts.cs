using System.Text.Json.Serialization;

namespace StockSync.Infrastructure.Wildberries.Contracts;

/// <summary>
/// Тело запроса списка карточек
/// </summary>
internal sealed class CardsListRequest
{
    /// <summary>
    /// Настройки выборки карточек
    /// </summary>
    [JsonPropertyName("settings")]
    public required CardsSettingsDto Settings { get; init; }
}

/// <summary>
/// Настройки выборки карточек
/// </summary>
internal sealed class CardsSettingsDto
{
    /// <summary>
    /// Порядок сортировки
    /// </summary>
    [JsonPropertyName("sort")]
    public required CardsSortDto Sort { get; init; }

    /// <summary>
    /// Параметры курсора
    /// </summary>
    [JsonPropertyName("cursor")]
    public required CardsCursorRequestDto Cursor { get; init; }

    /// <summary>
    /// Фильтры карточек
    /// </summary>
    [JsonPropertyName("filter")]
    public required CardsFilterDto Filter { get; init; }
}

/// <summary>
/// Параметры сортировки карточек
/// </summary>
internal sealed class CardsSortDto
{
    /// <summary>
    /// Признак сортировки по возрастанию
    /// </summary>
    [JsonPropertyName("ascending")]
    public required bool Ascending { get; init; }
}

/// <summary>
/// Фильтры выборки карточек
/// </summary>
internal sealed class CardsFilterDto
{
    /// <summary>
    /// Режим фильтрации карточек по фотографиям
    /// </summary>
    [JsonPropertyName("withPhoto")]
    public required int WithPhoto { get; init; }
}

/// <summary>
/// Курсор запроса страниц карточек
/// </summary>
internal sealed class CardsCursorRequestDto
{
    /// <summary>
    /// Максимальное количество карточек за запрос
    /// </summary>
    [JsonPropertyName("limit")]
    public required int Limit { get; init; }

    /// <summary>
    /// Дата последней карточки предыдущей страницы
    /// </summary>
    [JsonPropertyName("updatedAt")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UpdatedAt { get; init; }

    /// <summary>
    /// Артикул последней карточки предыдущей страницы
    /// </summary>
    [JsonPropertyName("nmID")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? NmId { get; init; }
}

/// <summary>
/// Страница карточек товаров
/// </summary>
internal sealed class CardsListResponse
{
    /// <summary>
    /// Полученные карточки товаров
    /// </summary>
    [JsonPropertyName("cards")]
    public required CardDto[] Cards { get; init; }

    /// <summary>
    /// Курсор следующей страницы
    /// </summary>
    [JsonPropertyName("cursor")]
    public required CardsCursorResponseDto Cursor { get; init; }
}

/// <summary>
/// Карточка товара Wildberries
/// </summary>
internal sealed class CardDto
{
    /// <summary>
    /// Размеры товара
    /// </summary>
    [JsonPropertyName("sizes")]
    public required CardSizeDto[] Sizes { get; init; }
}

/// <summary>
/// Размер товара Wildberries
/// </summary>
internal sealed class CardSizeDto
{
    /// <summary>
    /// Идентификатор размера товара
    /// </summary>
    [JsonPropertyName("chrtID")]
    public required ulong ChrtId { get; init; }

    /// <summary>
    /// Штрихкоды размера товара
    /// </summary>
    [JsonPropertyName("skus")]
    public required string[] Skus { get; init; }
}

/// <summary>
/// Курсор из ответа API
/// </summary>
internal sealed class CardsCursorResponseDto
{
    /// <summary>
    /// Количество карточек на текущей странице
    /// </summary>
    [JsonPropertyName("total")]
    public required int Total { get; init; }

    /// <summary>
    /// Дата последней карточки
    /// </summary>
    [JsonPropertyName("updatedAt")]
    public string? UpdatedAt { get; init; }

    /// <summary>
    /// Артикул последней карточки
    /// </summary>
    [JsonPropertyName("nmID")]
    public long? NmId { get; init; }
}