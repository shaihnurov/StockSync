using FluentValidation;
using FluentValidation.Results;
using MediatR;

namespace StockSync.Application.Common.Behaviors;

/// <summary>
/// Проверяет входящие запросы MediatR до выполнения обработчика
/// </summary>
public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators) : IPipelineBehavior<TRequest, TResponse> 
    where TRequest : notnull
{
    /// <summary>
    /// Валидаторы текущего типа запроса
    /// </summary>
    private readonly IEnumerable<IValidator<TRequest>> _validators = validators;

    /// <summary>
    /// Выполняет все валидаторы и передаёт управление дальше при отсутствии ошибок
    /// </summary>
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        var failures = new List<ValidationFailure>();

        foreach (var validator in _validators)
        {
            var result = await validator.ValidateAsync(new ValidationContext<TRequest>(request), ct);
            failures.AddRange(result.Errors);
        }

        if (failures.Count > 0)
            throw new ValidationException(failures);

        return await next(ct);
    }
}