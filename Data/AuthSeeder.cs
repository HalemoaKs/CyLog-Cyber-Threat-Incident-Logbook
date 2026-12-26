using CyLog.Models;

namespace CyLog.Data
{
    // Only seeded users without a password hash receive the default password.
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
