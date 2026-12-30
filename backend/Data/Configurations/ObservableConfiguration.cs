using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using backend.Models;

namespace backend.Data.Configurations;

public sealed class ObservableConfiguration : IEntityTypeConfiguration<Observable>
{
    public void Configure(EntityTypeBuilder<Observable> builder)
    {
        // US-12: een observable hoort bij een alert en verdwijnt mee met die alert
        builder.HasOne(o => o.Alert)
            .WithMany(a => a.Observables)
            .HasForeignKey(o => o.AlertId)
            .OnDelete(DeleteBehavior.Cascade);

        // US-12: observables zoeken per klant en alert
        builder.HasIndex(o => new { o.TenantId, o.AlertId });
    }
}
