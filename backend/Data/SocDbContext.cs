
using Microsoft.EntityFrameworkCore;
using backend.Models;

namespace backend.Data;

public sealed class SocDbContext : DbContext
{
    public SocDbContext(DbContextOptions<SocDbContext> options) : base(options)
    {
    }

    // Setting up DB Tables
    public DbSet<Case> Cases => Set<Case>();
    public DbSet<Observable> Observables => Set<Observable>();
    public DbSet<Alert> Alerts => Set<Alert>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();

    public DbSet<HandoverReport> HandoverReports => Set<HandoverReport>();
    public DbSet<TimelineEntry> TimelineEntries => Set<TimelineEntry>();
    public DbSet<HandoverItem> HandoverItems => Set<HandoverItem>();

    // US05: Voor het opslaan van IngestApiKeys per klant/tenant
    public DbSet<IngestApiKey> IngestApiKeys => Set<IngestApiKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // US-12: Een Observable hoort bij een Alert
        modelBuilder.Entity<Observable>()
            .HasOne(observable => observable.Alert)
            .WithMany(alert => alert.Observables)
            .HasForeignKey(observable => observable.AlertId)
            .OnDelete(DeleteBehavior.Cascade);

        // US-12: Index voor het zoeken van Observables per klant en Alert
        modelBuilder.Entity<Observable>()
            .HasIndex(observable => new
            {
                observable.TenantId,
                observable.AlertId
            });
    }
}
