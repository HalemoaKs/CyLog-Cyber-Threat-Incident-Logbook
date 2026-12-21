using CyLog.Models;

namespace CyLog.Data
{
    // Separate seeder so Data/DbSeeder.cs stays untouched.
    // Sets a default bcrypt password ("Password123!") on any seeded user missing a password hash.
    public static class AuthSeeder
    {
        public const string DefaultSeedPassword = "Password123!";

        public static void SeedPasswords(AppDbContext db)
        {
            List<User> usersWithoutPassword = db.Users
                .Where(u => u.PasswordHash == null || u.PasswordHash == "")
                .ToList();

            if (usersWithoutPassword.Count == 0)
            {
                return;
            }

            string defaultHash = BCrypt.Net.BCrypt.HashPassword(DefaultSeedPassword);
            foreach (User user in usersWithoutPassword)
            {
                user.PasswordHash = defaultHash;
            }

            db.SaveChanges();
        }
    }
}
