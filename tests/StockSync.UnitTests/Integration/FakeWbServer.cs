using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace StockSync.UnitTests.Integration;

/// <summary>
/// Эмулирует API карточек, складов и товарных остатков Wildberries
/// </summary>
internal sealed class FakeWbServer
{
    /// <summary>
    /// Идентификатор целевого тестового склада
    /// </summary>
    public const long WarehouseId = 42;

    /// <summary>
    /// Тестовый токен авторизации
    /// </summary>
    public const string Token = "integration-test-token";

    /// <summary>
    /// Количество запросов списка карточек
    /// </summary>
    private int _catalogCalls;

    /// <summary>
    /// Количество запросов обновления остатков
    /// </summary>
    private int _writeCalls;

    /// <summary>
    /// Количество запросов проверки остатков
    /// </summary>
    private int _readCalls;

    /// <summary>
    /// Количество запросов списка карточек
    /// </summary>
    public int CatalogCalls => Volatile.Read(ref _catalogCalls);

    /// <summary>
    /// Количество запросов проверки остатков
    /// </summary>
    public int ReadCalls => Volatile.Read(ref _readCalls);

    /// <summary>
    /// Фактические остатки в эмулируемом кабинете
    /// </summary>
    public ConcurrentDictionary<ulong, int> Stocks { get; } = new();

    /// <summary>
    /// История полученных батчей обновления остатков
    /// </summary>
    public ConcurrentQueue<Dictionary<ulong, int>> Writes { get; } = new();

    /// <summary>
    /// Позволяет подменить ответ отдельного запроса обновления
    /// </summary>
    public Func<int, HttpResponseMessage?>? BeforeWrite { get; set; }

    /// <summary>
    /// Определяет необходимость возвращать неверные остатки при проверке после записи
    /// </summary>
    public bool MismatchReadback { get; set; }

    /// <summary>
    /// Обрабатывает разрешённые HTTP-запросы к эмулируемому API Wildberries
    /// </summary>
    public async Task<HttpResponseMessage> HandleAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        Assert.Equal(Token, Assert.Single(request.Headers.GetValues("Authorization")));

        var uri = request.RequestUri ?? throw new InvalidOperationException("Не указан адрес запроса");

        if (uri.Host == "content.example.invalid" && uri.AbsolutePath == "/content/v2/get/cards/list" && request.Method == HttpMethod.Post)
        {
            Interlocked.Increment(ref _catalogCalls);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """
                    {
                      "cards": [
                        {
                          "sizes": [
                            {
                              "chrtID": 101,
                              "skus": ["1010", "1011"]
                            },
                            {
                              "chrtID": 102,
                              "skus": ["1020"]
                            },
                            {
                              "chrtID": 103,
                              "skus": ["1030"]
                            }
                          ]
                        }
                      ],
                      "cursor": {
                        "total": 1
                      }
                    }
                    """,
                    Encoding.UTF8,
                    "application/json")
            };
        }

        if (uri.Host == "marketplace.example.invalid" && uri.AbsolutePath == "/api/v3/warehouses" && request.Method == HttpMethod.Get)
        {
            return JsonResponse(
                HttpStatusCode.OK,
                new[]
                {
                    new
                    {
                        id = 7L,
                        name = "Дополнительный склад",
                        cargoType = 1,
                        deliveryType = 1,
                        isDeleting = false,
                        isProcessing = false
                    },
                    new
                    {
                        id = WarehouseId,
                        name = "Основной склад",
                        cargoType = 1,
                        deliveryType = 1,
                        isDeleting = false,
                        isProcessing = false
                    }
                });
        }

        if (uri.Host == "marketplace.example.invalid" && uri.AbsolutePath == $"/api/v3/stocks/{WarehouseId}")
        {
            var content = request.Content ?? throw new InvalidOperationException("Отсутствует тело запроса");

            var body = await content.ReadAsStringAsync(ct);

            using var document = JsonDocument.Parse(body);

            if (request.Method == HttpMethod.Put)
            {
                var stocks = document.RootElement.GetProperty("stocks").EnumerateArray()
                    .ToDictionary(item => item.GetProperty("chrtId").GetUInt64(), item => item.GetProperty("amount").GetInt32());

                Writes.Enqueue(stocks);

                var call = Interlocked.Increment(ref _writeCalls);

                if (BeforeWrite?.Invoke(call) is { } error)
                    return error;

                foreach (var stock in stocks)
                    Stocks[stock.Key] = stock.Value;

                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (request.Method == HttpMethod.Post)
            {
                Interlocked.Increment(ref _readCalls);

                var stocks = document.RootElement.GetProperty("chrtIds").EnumerateArray().Select(item => item.GetUInt64()).Where(Stocks.ContainsKey)
                    .Select(id => new
                    {
                        chrtId = id,
                        amount = Stocks[id] + (MismatchReadback ? 1 : 0)
                    }).ToArray();

                return JsonResponse(HttpStatusCode.OK, new { stocks });
            }
        }

        throw new InvalidOperationException($"Неожиданный запрос: {request.Method} {uri}");
    }

    /// <summary>
    /// Формирует HTTP-ответ с JSON-содержимым
    /// </summary>
    private static HttpResponseMessage JsonResponse(HttpStatusCode status, object body)
    {
        return new HttpResponseMessage(status)
        {
            Content = JsonContent.Create(body)
        };
    }
}