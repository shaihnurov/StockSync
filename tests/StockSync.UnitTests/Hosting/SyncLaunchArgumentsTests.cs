using StockSync.API.Startup;
using Xunit;

namespace StockSync.UnitTests.Hosting;

/// <summary>
/// Проверяет отделение специального флага запуска от параметров конфигурации
/// </summary>
public sealed class SyncLaunchArgumentsTests
{
    private static readonly string[] expected = ["--Sync:FilePath", "exchange/stocks.csv", "--Sync:OnceMaxAttempts=2"];

    /// <summary>
    /// Проверяет включение режима --once и сохранение остальных аргументов в исходном порядке
    /// </summary>
    [Theory]
    [InlineData("--once")]
    [InlineData("--ONCE")]
    public void Parse_RemovesOnceFlagAndPreservesConfiguration(string flag)
    {
        var result = SyncLaunchArguments.Parse(["--Sync:FilePath", "exchange/stocks.csv", flag, "--Sync:OnceMaxAttempts=2"]);

        Assert.True(result.RunOnce);
        Assert.Equal(expected, result.ConfigurationArguments);
    }

    /// <summary>
    /// Проверяет сохранение обычных параметров без включения однократного режима
    /// </summary>
    [Fact]
    public void Parse_PreservesArgumentsForContinuousMode()
    {
        var arguments = new[] { "--urls", "http://localhost:5082", "--Sync:IntervalSeconds=60" };

        var result = SyncLaunchArguments.Parse(arguments);

        Assert.False(result.RunOnce);
        Assert.Equal(arguments, result.ConfigurationArguments);
    }

    /// <summary>
    /// Проверяет стандартный фоновый режим при отсутствии аргументов
    /// </summary>
    [Fact]
    public void Parse_WithoutArgumentsUsesContinuousMode()
    {
        var result = SyncLaunchArguments.Parse([]);

        Assert.False(result.RunOnce);
        Assert.Empty(result.ConfigurationArguments);
    }
}