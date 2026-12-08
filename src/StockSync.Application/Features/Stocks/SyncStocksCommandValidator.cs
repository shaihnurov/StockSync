using FluentValidation;

namespace StockSync.Application.Features.Stocks;

/// <summary>
/// Валидирует входные параметры команды синхронизации без обращения к файловой системе
/// </summary>
public sealed class SyncStocksCommandValidator : AbstractValidator<SyncStocksCommand>
{
    /// <summary>
    /// Настраивает проверку пути к файлу
    /// </summary>
    public SyncStocksCommandValidator()
    {
        RuleFor(command => command.FilePath).Cascade(CascadeMode.Stop).NotEmpty()
            .WithMessage("Не указан путь к файлу остатков")
            .Must(path => path.IndexOfAny(Path.GetInvalidPathChars()) < 0)
            .WithMessage("Путь к файлу содержит недопустимые символы");
    }
}