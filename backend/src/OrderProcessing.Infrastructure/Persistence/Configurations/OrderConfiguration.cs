using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderProcessing.Core.Orders;

namespace OrderProcessing.Infrastructure.Persistence.Configurations;

public sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(o => o.Cliente).HasColumnName("cliente").HasMaxLength(200).IsRequired();
        builder.Property(o => o.Produto).HasColumnName("produto").HasMaxLength(200).IsRequired();
        builder.Property(o => o.Valor).HasColumnName("valor").HasPrecision(18, 2).IsRequired();
        builder.Property(o => o.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(o => o.DataCriacao).HasColumnName("data_criacao").IsRequired();
        builder.Property(o => o.AtualizadoEm).HasColumnName("atualizado_em").IsRequired();

        builder.HasIndex(o => o.DataCriacao).HasDatabaseName("ix_orders_data_criacao");
        builder.HasIndex(o => o.Status).HasDatabaseName("ix_orders_status");

        builder.Metadata.FindNavigation(nameof(Order.StatusHistory))!
            .SetPropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(o => o.StatusHistory)
            .WithOne()
            .HasForeignKey(h => h.OrderId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
