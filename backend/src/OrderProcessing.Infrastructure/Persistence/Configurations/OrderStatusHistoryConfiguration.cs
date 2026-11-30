using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderProcessing.Core.Orders;

namespace OrderProcessing.Infrastructure.Persistence.Configurations;

public sealed class OrderStatusHistoryConfiguration : IEntityTypeConfiguration<OrderStatusHistory>
{
    public void Configure(EntityTypeBuilder<OrderStatusHistory> builder)
    {
        builder.ToTable("order_status_history");
        builder.HasKey(h => h.Id);
        builder.Property(h => h.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(h => h.OrderId).HasColumnName("order_id").IsRequired();
        builder.Property(h => h.FromStatus).HasColumnName("from_status").HasConversion<string?>().HasMaxLength(20);
        builder.Property(h => h.ToStatus).HasColumnName("to_status").HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(h => h.OccurredAt).HasColumnName("occurred_at").IsRequired();
        builder.Property(h => h.Note).HasColumnName("note").HasMaxLength(500);

        builder.HasIndex(h => new { h.OrderId, h.OccurredAt }).HasDatabaseName("ix_order_status_history_order_id_occurred_at");
    }
}
