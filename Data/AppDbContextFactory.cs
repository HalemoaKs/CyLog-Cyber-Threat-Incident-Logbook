using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace CyLog.Data
{
    // Enables `dotnet ef migrations add` and `dotnet ef database update` without requiring
    // the full web host pipeline to start up.
    public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext(string[] args)
        {
            IConfigurationRoot configuration = new ConfigurationBuilder()
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.json", optional: true)
                .AddJsonFile("appsettings.Development.json", optional: true)
                .AddUserSecrets(typeof(AppDbContext).Assembly, optional: true)
                .AddEnvironmentVariables()
                .Build();

            string? rawConnection = configuration.GetConnectionString("DefaultConnection")
                ?? configuration["DATABASE_URL"];

            string connectionString;
            if (string.IsNullOrWhiteSpace(rawConnection) ||
                rawConnection.Contains("[YOUR-PASSWORD]", StringComparison.OrdinalIgnoreCase))
            {
                // Placeholder used only when generating migrations offline (`dotnet ef migrations add`)
                connectionString = "Host=localhost;Port=5432;Database=cylog_design;Username=postgres;Password=postgres";
            }
            else
            {
                connectionString = PostgresConnectionHelper.NormalizeConnectionString(rawConnection);
            }

            var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
            optionsBuilder.UseNpgsql(connectionString);

            return new AppDbContext(optionsBuilder.Options);
        }
    }
}
