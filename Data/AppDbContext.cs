using CyLog.Models;
using Microsoft.EntityFrameworkCore;

namespace CyLog.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(
            DbContextOptions<AppDbContext> options)
            : base(options)
        {
        }

        // Phishing analysis records
        public DbSet<PhishingAnalysis> PhishingAnalyses
            => Set<PhishingAnalysis>();
    }
}