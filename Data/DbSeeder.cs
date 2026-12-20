using CyLog.Models;

namespace CyLog.Data
{
    public static class DbSeeder
    {
        // adds sample users + incidents so we can test right away (only if the tables are empty)
        public static void Seed(AppDbContext db)
        {
            if (!db.Users.Any())
            {
                // ids come out as 1..5 on a fresh database
                db.Users.AddRange(
                    new User { FullName = "Rina Reporter", Email = "rina.reporter@cylog.test", Role = "Reporter", IsActive = true },           // 1
                    new User { FullName = "Alex Admin", Email = "alex.admin@cylog.test", Role = "Administrator", IsActive = true },            // 2
                    new User { FullName = "Ian Inactive", Email = "ian.inactive@cylog.test", Role = "IT Staff", IsActive = false },            // 3
                    new User { FullName = "Sam Staff", Email = "sam.staff@cylog.test", Role = "IT Staff", IsActive = true },                   // 4
                    new User { FullName = "Tina Technician", Email = "tina.tech@cylog.test", Role = "IT Staff", IsActive = true }              // 5
                );
                db.SaveChanges();
            }

            if (!db.Incidents.Any())
            {
                // reported by the Reporter (user 1)
                int reporterId = db.Users.First(u => u.Role == "Reporter").UserId;

                db.Incidents.AddRange(
                    new Incident
                    {
                        IncidentDate = DateTime.UtcNow.AddDays(-2),
                        Description = "Staff received a fake payroll email with a suspicious link.",
                        Type = "Phishing",
                        Severity = "High",
                        ReportedBy = reporterId,
                        Status = "Open"
                    },
                    new Incident
                    {
                        IncidentDate = DateTime.UtcNow.AddDays(-1),
                        Description = "Antivirus flagged a strange file on the front desk computer.",
                        Type = "Malware",
                        Severity = "Medium",
                        ReportedBy = reporterId,
                        Status = "Open"
                    }
                );
                db.SaveChanges();
            }
        }
    }
}
