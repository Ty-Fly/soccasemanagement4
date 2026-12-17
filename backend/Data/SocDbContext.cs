using Microsoft.EntityFrameworkCore;
using backend.Models;

namespace backend.Data;

public sealed class SocDbContext : DbContext
{
    public SocDbContext(DbContextOptions<SocDbContext> options) : base(options)
    {
    }

    // Setting up DB Tables
    public DbSet<CasePlaybookStep> CasePlaybookSteps => Set<CasePlaybookStep>();
    public DbSet<CaseFile> CaseFiles => Set<CaseFile>();
    public DbSet<Case> Cases => Set<Case>();
    public DbSet<Observable> Observables => Set<Observable>();
    public DbSet<Alert> Alerts => Set<Alert>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<User> Users => Set<User>();

    public DbSet<HandoverReport> HandoverReports => Set<HandoverReport>();
    public DbSet<TimelineEntry> TimelineEntries => Set<TimelineEntry>();
    public DbSet<HandoverItem> HandoverItems => Set<HandoverItem>();

    //US05: Voor het opslaan van IngestApiKeys per klant/tentant
    public DbSet<IngestApiKey> IngestApiKeys => Set<IngestApiKey>();
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Applies all configurations from the files in "Configurations" folder
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SocDbContext).Assembly);

        modelBuilder.Entity<CasePlaybookStep>().Property(step => step.StepId).HasMaxLength(32);
        modelBuilder.Entity<CasePlaybookStep>().Property(step => step.SkipReason).HasMaxLength(2000);
        modelBuilder.Entity<CasePlaybookStep>().HasOne(step => step.TimelineEntry)
            .WithMany().HasForeignKey(step => step.TimelineEntryId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<CaseFile>().Property(file => file.Name).HasMaxLength(255);
        modelBuilder.Entity<CaseFile>().HasOne(file => file.UploadedByUser).WithMany()
            .HasForeignKey(file => file.UploadedByUserId).OnDelete(DeleteBehavior.NoAction);
        modelBuilder.Entity<HandoverItem>().HasMany(item => item.LinkedCases).WithMany()
            .UsingEntity("HandoverItemCases");
        modelBuilder.Entity<HandoverReport>().HasIndex(report => report.AutomaticShiftStartAt).IsUnique();

        // US-02 (Kuray): e-mail is uniek. Max. 254 tekens, want SQL Server kan geen index op nvarchar(max) maken.
        modelBuilder.Entity<User>()
            .Property(user => user.Email)
            .HasMaxLength(254);
        modelBuilder.Entity<User>()
            .HasIndex(user => user.Email)
            .IsUnique();
        modelBuilder.Entity<User>()
            .Property(user => user.LastTwoFactorCounter)
            .HasDefaultValue(-1L);
    }
}