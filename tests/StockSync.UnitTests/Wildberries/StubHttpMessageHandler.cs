namespace StockSync.UnitTests.Wildberries;

/// <summary>
/// Подменяет HTTP-транспорт в тестах без обращения к сети
/// </summary>
internal sealed class StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
{
    /// <summary>
    /// Функция формирования тестового HTTP-ответа
    /// </summary>
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send = send;

    /// <summary>
    /// Выполняет заданный тестовый сценарий HTTP-запроса
    /// </summary>
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken) => _send(request, cancellationToken);
}