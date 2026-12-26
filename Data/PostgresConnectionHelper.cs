using Npgsql;

namespace CyLog.Data
{
    // Converts either a standard Npgsql connection string ("Host=...;Port=5432;...")
    // or a Supabase/Postgres URI ("postgresql://user:password@host:5432/postgres")
    // into a normalized Npgsql connection string.
    public static class PostgresConnectionHelper
    {
        public static string NormalizeConnectionString(string rawConnectionString)
        {
            if (string.IsNullOrWhiteSpace(rawConnectionString))
            {
                throw new InvalidOperationException(
                    "Database connection string is missing. Set it locally with:\n" +
                    "  dotnet user-secrets set \"ConnectionStrings:DefaultConnection\" \"<your-supabase-session-pooler-url>\"");
            }

            string trimmed = rawConnectionString.Trim();

            if (trimmed.Contains("[YOUR-PASSWORD]", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("<YOUR-PASSWORD>", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Database connection string still contains a password placeholder. " +
                    "Replace [YOUR-PASSWORD] with your actual Supabase database password.");
            }

            if (trimmed.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
            {
                return BuildFromUri(trimmed);
            }

            var builder = new NpgsqlConnectionStringBuilder(trimmed);
            ApplySupabaseDefaults(builder);
            return builder.ConnectionString;
        }

        private static string BuildFromUri(string rawUri)
        {
            int schemeEnd = rawUri.IndexOf("://", StringComparison.Ordinal);
            string remainder = rawUri[(schemeEnd + 3)..];

            // Split query string if present (e.g. ?sslmode=require)
            string queryPart = string.Empty;
            int queryIndex = remainder.IndexOf('?');
            if (queryIndex >= 0)
            {
                queryPart = remainder[(queryIndex + 1)..];
                remainder = remainder[..queryIndex];
            }

            // Use the LAST '@' so passwords containing '@' still parse cleanly
            int atIndex = remainder.LastIndexOf('@');
            if (atIndex < 0)
            {
                throw new FormatException("Invalid PostgreSQL URI: missing '@' separating credentials and host.");
            }

            string userInfo = remainder[..atIndex];
            string hostAndPath = remainder[(atIndex + 1)..];

            int colonIndex = userInfo.IndexOf(':');
            string username = colonIndex >= 0 ? userInfo[..colonIndex] : userInfo;
            string password = colonIndex >= 0 ? userInfo[(colonIndex + 1)..] : string.Empty;

            int slashIndex = hostAndPath.IndexOf('/');
            string hostPort = slashIndex >= 0 ? hostAndPath[..slashIndex] : hostAndPath;
            string database = slashIndex >= 0 ? hostAndPath[(slashIndex + 1)..] : "postgres";
            if (string.IsNullOrWhiteSpace(database))
            {
                database = "postgres";
            }

            string host = hostPort;
            int port = 5432;
            int portColon = hostPort.LastIndexOf(':');
            if (portColon >= 0 && int.TryParse(hostPort[(portColon + 1)..], out int parsedPort))
            {
                host = hostPort[..portColon];
                port = parsedPort;
            }

            var builder = new NpgsqlConnectionStringBuilder
            {
                Host = host,
                Port = port,
                Database = Uri.UnescapeDataString(database),
                Username = Uri.UnescapeDataString(username),
                Password = Uri.UnescapeDataString(password)
            };

            // Apply any query parameters (e.g., sslmode=require)
            if (!string.IsNullOrWhiteSpace(queryPart))
            {
                foreach (string pair in queryPart.Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    int eq = pair.IndexOf('=');
                    if (eq <= 0) continue;

                    string key = Uri.UnescapeDataString(pair[..eq]).Trim();
                    string value = Uri.UnescapeDataString(pair[(eq + 1)..]).Trim();

                    if (key.Equals("sslmode", StringComparison.OrdinalIgnoreCase) &&
                        Enum.TryParse<SslMode>(value, ignoreCase: true, out SslMode sslMode))
                    {
                        builder.SslMode = sslMode;
                    }
                }
            }

            ApplySupabaseDefaults(builder);
            return builder.ConnectionString;
        }

        private static void ApplySupabaseDefaults(NpgsqlConnectionStringBuilder builder)
        {
            if (string.IsNullOrWhiteSpace(builder.Host))
            {
                return;
            }

            bool isLocal = builder.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
                           builder.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase);

            // Supabase requires TLS for remote connections
            if (!isLocal && builder.SslMode == SslMode.Prefer)
            {
                builder.SslMode = SslMode.Require;
            }
        }
    }
}
