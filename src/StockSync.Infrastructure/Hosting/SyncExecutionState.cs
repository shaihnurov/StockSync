namespace StockSync.Infrastructure.Hosting;

/// <summary>
/// Передаёт результат однократного запуска от фонового сервиса к точке входа приложения
/// </summary>
public sealed class SyncExecutionState
{
    /// <summary>
    /// Код завершения; до успешного окончания соответствует ошибке
    /// </summary>
    private int _exitCode = (int)SyncExitCode.Failed;

    /// <summary>
    /// Возвращает код завершения одного прохода
    /// </summary>
    public SyncExitCode ExitCode => (SyncExitCode)Volatile.Read(ref _exitCode);

    /// <summary>
    /// Потокобезопасно сохраняет итоговый код завершения
    /// </summary>
    internal void SetExitCode(SyncExitCode exitCode) => Volatile.Write(ref _exitCode, (int)exitCode);
}