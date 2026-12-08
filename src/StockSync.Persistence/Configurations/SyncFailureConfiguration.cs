using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockSync.Domain.Entities;
using StockSync.Persistence.Converters;

namespace StockSync.Persistence.Configurations;

/// <summary>
/// Настраивает таблицу ошибок синхронизации товарных остатков
/// </summary>
public sealed class SyncFailureConfiguration : IEntityTypeConfiguration<SyncFailure>
{
    /// <summary>
    /// Настраивает первичный ключ, преобразование идентификатора размера и внешний ключ прохода
    /// </summary>
    public void Configure(EntityTypeBuilder<SyncFailure> builder)
    {
        builder.ToTable("SyncFailures");

        builder.HasKey(failure => failure.Id);

        builder.Property(failure => failure.Id).ValueGeneratedOnAdd();
        builder.Property(failure => failure.ChrtId).HasConversion<ChrtIdConverter>().HasColumnType("TEXT");
        builder.Property(failure => failure.Reason).HasConversion<int>().IsRequired();
        builder.Property(failure => failure.Details).IsRequired();

        builder.HasOne<SyncRun>().WithMany().HasForeignKey(failure => failure.SyncRunId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(failure => failure.SyncRunId);
    }
}