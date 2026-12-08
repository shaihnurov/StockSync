using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockSync.Domain.Entities;
using StockSync.Persistence.Converters;

namespace StockSync.Persistence.Configurations;

/// <summary>
/// Настраивает таблицу проходов синхронизации товарных остатков
/// </summary>
public sealed class SyncRunConfiguration : IEntityTypeConfiguration<SyncRun>
{
    /// <summary>
    /// Настраивает первичный ключ, преобразования дат и индекс истории проходов
    /// </summary>
    public void Configure(EntityTypeBuilder<SyncRun> builder)
    {
        builder.ToTable("SyncRuns");

        builder.HasKey(run => run.Id);

        builder.Property(run => run.Id).ValueGeneratedOnAdd();
        builder.Property(run => run.StartedAt).HasConversion<UtcDateTimeOffsetConverter>().HasColumnType("INTEGER").IsRequired();
        builder.Property(run => run.FinishedAt).HasConversion<UtcDateTimeOffsetConverter>().HasColumnType("INTEGER");
        builder.Property(run => run.FileModifiedAt).HasConversion<UtcDateTimeOffsetConverter>().HasColumnType("INTEGER");
        builder.Property(run => run.Mode).HasConversion<int>();

        builder.HasIndex(run => new { run.StartedAt, run.Id });
    }
}