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
        // FR-016: investigation notes table
        public DbSet<IncidentNote> IncidentNotes { get; set; } = null!;
        // FR-018: in-app notifications
        public DbSet<Notification> Notifications { get; set; } = null!;
        // FR-017: response checklists per incident type
        public DbSet<ChecklistTemplate> ChecklistTemplates { get; set; } = null!;
        public DbSet<ChecklistItem> ChecklistItems { get; set; } = null!;
        // FR-019: configurable response target hours per severity
        public DbSet<ResponseTarget> ResponseTargets { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<Incident>().Property(i => i.UpdatedAt).IsConcurrencyToken();
            modelBuilder.Entity<PhishingAnalysis>().Property(a => a.IncidentId).IsConcurrencyToken();
            modelBuilder.Entity<ChecklistItem>().Property(c => c.IsDone).IsConcurrencyToken();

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

            // FR-013: incidents.closed_by -> users.user_id
            modelBuilder.Entity<Incident>()
                .HasOne<User>()
                .WithMany()
                .HasForeignKey(i => i.ClosedBy)
                .OnDelete(DeleteBehavior.Restrict);

            // FR-010: phishing_analyses foreign keys
            modelBuilder.Entity<PhishingAnalysis>()
                .HasOne<User>()
                .WithMany()
                .HasForeignKey(p => p.AnalyzedBy)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<PhishingAnalysis>()
                .HasOne<Incident>()
                .WithMany()
                .HasForeignKey(p => p.IncidentId)
                .OnDelete(DeleteBehavior.Restrict);

            // FR-016: incident_notes foreign keys
            modelBuilder.Entity<IncidentNote>()
                .HasOne<Incident>()
                .WithMany()
                .HasForeignKey(n => n.IncidentId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<IncidentNote>()
                .HasOne<User>()
                .WithMany()
                .HasForeignKey(n => n.AuthorId)
                .OnDelete(DeleteBehavior.Restrict);

            // FR-018: notification recipients and related incidents
            modelBuilder.Entity<Notification>()
                .HasOne<User>()
                .WithMany()
                .HasForeignKey(n => n.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Notification>()
                .HasOne<Incident>()
                .WithMany()
                .HasForeignKey(n => n.IncidentId)
                .OnDelete(DeleteBehavior.Restrict);

            // FR-001: users.email must be unique (FSD Section 7)
            modelBuilder.Entity<User>()
                .HasIndex(u => u.Email)
                .IsUnique();

            // FR-017: checklist_templates unique (incident_type, step_order) + seeded steps
            modelBuilder.Entity<ChecklistTemplate>()
                .HasIndex(t => new { t.IncidentType, t.StepOrder })
                .IsUnique();

            modelBuilder.Entity<ChecklistTemplate>()
                .HasData(ChecklistAndTargetSeeder.GetChecklistTemplates());

            // FR-017: incident_checklist foreign keys
            modelBuilder.Entity<ChecklistItem>()
                .HasOne<Incident>()
                .WithMany()
                .HasForeignKey(c => c.IncidentId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<ChecklistItem>()
                .HasOne<User>()
                .WithMany()
                .HasForeignKey(c => c.DoneBy)
                .OnDelete(DeleteBehavior.Restrict);

            // FR-019: seeded BR-12 default response targets
            modelBuilder.Entity<ResponseTarget>()
                .HasData(ChecklistAndTargetSeeder.GetDefaultResponseTargets());

            // Query performance indexes for incident lists, dashboard aggregations, timelines, and notifications
            modelBuilder.Entity<Incident>()
                .HasIndex(i => new { i.Status, i.Severity });

            modelBuilder.Entity<Incident>()
                .HasIndex(i => i.IncidentDate);

            modelBuilder.Entity<IncidentHistory>()
                .HasIndex(h => new { h.IncidentId, h.ChangedAt });

            modelBuilder.Entity<IncidentNote>()
                .HasIndex(n => new { n.IncidentId, n.CreatedAt });

            modelBuilder.Entity<Notification>()
                .HasIndex(n => new { n.UserId, n.IsRead, n.CreatedAt });

            modelBuilder.Entity<PhishingAnalysis>()
                .HasIndex(p => p.CreatedAt);
        }

        // updated_at must change on every save, so I do it here once
        // instead of remembering it in every service method
        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            CheckHistoryIsReadOnly();
            SetUpdatedAt();
            NormalizeDateTimesToUtc();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            CheckHistoryIsReadOnly();
            SetUpdatedAt();
            NormalizeDateTimesToUtc();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        private void CheckHistoryIsReadOnly()
        {
            foreach (var entry in ChangeTracker.Entries<IncidentHistory>())
            {
                if (entry.State == EntityState.Modified || entry.State == EntityState.Deleted)
                    throw new InvalidOperationException("History entries cannot be edited or deleted.");
            }

            // FR-016: notes cannot be edited or deleted after saving (FSD Section 7)
            foreach (var entry in ChangeTracker.Entries<IncidentNote>())
            {
                if (entry.State == EntityState.Modified || entry.State == EntityState.Deleted)
                    throw new InvalidOperationException("Notes cannot be edited or deleted.");
            }
        }

        private void SetUpdatedAt()
        {
            // Child edits (notes, checklist steps) also invalidate open incident editors.
            var changedChildren = ChangeTracker.Entries<IncidentNote>()
                .Where(e => e.State == EntityState.Added).Select(e => e.Entity.IncidentId)
                .Concat(ChangeTracker.Entries<ChecklistItem>()
                    .Where(e => e.State == EntityState.Modified).Select(e => e.Entity.IncidentId))
                .ToHashSet();
            foreach (var entry in ChangeTracker.Entries<Incident>())
            {
                if (entry.State is EntityState.Added or EntityState.Modified || changedChildren.Contains(entry.Entity.IncidentId))
                {
                    // PostgreSQL stores microseconds. Keep the returned and persisted versions identical.
                    long ticks = DateTime.UtcNow.Ticks;
                    ticks -= ticks % 10;
                    if (entry.State != EntityState.Added)
                        ticks = Math.Max(ticks, entry.Property(i => i.UpdatedAt).OriginalValue.Ticks + 10);
                    entry.Entity.UpdatedAt = new DateTime(ticks, DateTimeKind.Utc);
                }
            }
        }

        // Npgsql requires DateTimeKind.Utc for PostgreSQL 'timestamp with time zone' columns.
        // Form/JSON dates often deserialize with DateTimeKind.Unspecified, so normalize them once here.
        private void NormalizeDateTimesToUtc()
        {
            foreach (var entry in ChangeTracker.Entries())
            {
                if (entry.State != EntityState.Added && entry.State != EntityState.Modified)
                    continue;

                foreach (var property in entry.Properties)
                {
                    if (property.CurrentValue is DateTime dt)
                    {
                        if (dt.Kind == DateTimeKind.Unspecified)
                        {
                            property.CurrentValue = DateTime.SpecifyKind(dt, DateTimeKind.Utc);
                        }
                        else if (dt.Kind == DateTimeKind.Local)
                        {
                            property.CurrentValue = dt.ToUniversalTime();
                        }
                    }
                }
            }
        }

        // Phishing analysis records
        public DbSet<PhishingAnalysis> PhishingAnalyses
            => Set<PhishingAnalysis>();
    }
}