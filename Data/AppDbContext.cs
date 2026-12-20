using CyLog.Models;
using Microsoft.EntityFrameworkCore;

namespace CyLog.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        public DbSet<User> Users { get; set; } = null!;
        public DbSet<Incident> Incidents { get; set; } = null!;
        public DbSet<IncidentHistory> IncidentHistories { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // foreign keys on the incidents table (Restrict = can't delete a user/incident that is still used)
            modelBuilder.Entity<Incident>()
                .HasOne<User>()
                .WithMany()
                .HasForeignKey(i => i.ReportedBy)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Incident>()
                .HasOne<User>()
                .WithMany()
                .HasForeignKey(i => i.AssignedTo)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Incident>()
                .HasOne<Incident>()
                .WithMany()
                .HasForeignKey(i => i.DuplicateOf)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<IncidentHistory>()
                .HasOne<Incident>()
                .WithMany()
                .HasForeignKey(h => h.IncidentId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<IncidentHistory>()
                .HasOne<User>()
                .WithMany()
                .HasForeignKey(h => h.ChangedBy)
                .OnDelete(DeleteBehavior.Restrict);
        }

        // updated_at must change on every save, so I do it here once
        // instead of remembering it in every service method
        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            CheckHistoryIsReadOnly();
            SetUpdatedAt();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            CheckHistoryIsReadOnly();
            SetUpdatedAt();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        private void CheckHistoryIsReadOnly()
        {
            foreach (var entry in ChangeTracker.Entries<IncidentHistory>())
            {
                if (entry.State == EntityState.Modified || entry.State == EntityState.Deleted)
                    throw new InvalidOperationException("History entries cannot be edited or deleted.");
            }
        }

        private void SetUpdatedAt()
        {
            foreach (var entry in ChangeTracker.Entries<Incident>())
            {
                if (entry.State == EntityState.Added || entry.State == EntityState.Modified)
                {
                    entry.Entity.UpdatedAt = DateTime.UtcNow;
                }
            }
        }

        // Phishing analysis records
        public DbSet<PhishingAnalysis> PhishingAnalyses
            => Set<PhishingAnalysis>();
    }
}