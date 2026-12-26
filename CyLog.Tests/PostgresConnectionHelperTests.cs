using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using CyLog.Data;
using Npgsql;

namespace CyLog.Tests
{
    [TestFixture]
    public class PostgresConnectionHelperTests
    {
        [Test]
        public async Task DevelopmentStartup_ConfiguresPostgresWithoutOpeningConnection()
        {
            await using var app = Program.BuildApp(["--environment=Development",
                "--ConnectionStrings:DefaultConnection=Host=127.0.0.1;Port=1;Database=offline;Username=offline",
                "--Database:ApplyMigrations=false", "--Database:SeedSampleData=false"]);
            using var scope = app.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.That(db.Database.IsNpgsql(), Is.True);
            Assert.That(db.Database.CreateExecutionStrategy().RetriesOnFailure, Is.False);
            Assert.That(db.Database.HasPendingModelChanges(), Is.False);
            Assert.That(db.Database.GetDbConnection().State, Is.EqualTo(System.Data.ConnectionState.Closed));
        }

        [Test]
        public void NormalizeConnectionString_ParsesSupabaseSessionPoolerUri_AndRequiresSsl()
        {
            string uri = "postgresql://postgres.projref:SuperSecret123@aws-0-ap-southeast-1.pooler.supabase.com:5432/postgres";

            string normalized = PostgresConnectionHelper.NormalizeConnectionString(uri);
            var parsed = new NpgsqlConnectionStringBuilder(normalized);

            Assert.That(parsed.Host, Is.EqualTo("aws-0-ap-southeast-1.pooler.supabase.com"));
            Assert.That(parsed.Port, Is.EqualTo(5432));
            Assert.That(parsed.Database, Is.EqualTo("postgres"));
            Assert.That(parsed.Username, Is.EqualTo("postgres.projref"));
            Assert.That(parsed.Password, Is.EqualTo("SuperSecret123"));
            Assert.That(parsed.SslMode, Is.EqualTo(SslMode.Require));
        }

        [Test]
        public void NormalizeConnectionString_HandlesAtSignAndEncodedCharsInPassword()
        {
            string uri = "postgresql://postgres.projref:P@ss%23word@aws-0-ap-southeast-1.pooler.supabase.com:5432/postgres";

            string normalized = PostgresConnectionHelper.NormalizeConnectionString(uri);
            var parsed = new NpgsqlConnectionStringBuilder(normalized);

            Assert.That(parsed.Password, Is.EqualTo("P@ss#word"));
            Assert.That(parsed.Host, Is.EqualTo("aws-0-ap-southeast-1.pooler.supabase.com"));
        }

        [Test]
        public void NormalizeConnectionString_AcceptsStandardNpgsqlFormat()
        {
            string kv = "Host=aws-0-ap-southeast-1.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.ref;Password=secret";

            string normalized = PostgresConnectionHelper.NormalizeConnectionString(kv);
            var parsed = new NpgsqlConnectionStringBuilder(normalized);

            Assert.That(parsed.Host, Is.EqualTo("aws-0-ap-southeast-1.pooler.supabase.com"));
            Assert.That(parsed.SslMode, Is.EqualTo(SslMode.Require));
        }

        [Test]
        public void NormalizeConnectionString_RejectsPlaceholderPassword()
        {
            string uri = "postgresql://postgres.ref:[YOUR-PASSWORD]@aws-0-ap-southeast-1.pooler.supabase.com:5432/postgres";

            Assert.Throws<InvalidOperationException>(() =>
                PostgresConnectionHelper.NormalizeConnectionString(uri));
        }
    }
}
