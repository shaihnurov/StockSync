using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StockSync.Domain.Entities;
using StockSync.Persistence.Converters;

namespace StockSync.Persistence.Configurations;

/// <summary>
/// Настраивает таблицу сопоставлений товарных штрихкодов
/// </summary>
public sealed class ProductMappingConfiguration : IEntityTypeConfiguration<ProductMapping>
{
    /// <summary>
    /// Настраивает первичный ключ, преобразования и индекс сопоставлений
    /// </summary>
    public void Configure(EntityTypeBuilder<ProductMapping> builder)
    {
        builder.ToTable("ProductMappings");

        builder.HasKey(mapping => mapping.Barcode);

        builder.Property(mapping => mapping.Barcode).IsRequired().ValueGeneratedNever();
        builder.Property(mapping => mapping.ChrtId).HasConversion<ChrtIdConverter>().HasColumnType("TEXT").IsRequired();
        builder.Property(mapping => mapping.UpdatedAt).HasConversion<UtcDateTimeOffsetConverter>().HasColumnType("INTEGER").IsRequired();

        builder.HasIndex(mapping => mapping.ChrtId);
    }
}