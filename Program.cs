using CyLog.Data;
using CyLog.Services;
using Microsoft.EntityFrameworkCore;

namespace CyLog
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.
            builder.Services.AddControllersWithViews();

            // database (SQLite file next to the app, name can be changed in appsettings.json)
            string connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=cylog.db";
            builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite(connectionString));

            // FR-004, FR-005, FR-006
            builder.Services.AddScoped<IncidentLifecycleService>();

            // FR-007
            builder.Services.AddScoped<IncidentHistoryService>();

            // FR-008
            builder.Services.AddScoped<IncidentListService>();

            // FR-009
            builder.Services.AddScoped<IncidentExportService>();

            // FR-012
            builder.Services.AddScoped<DashboardService>();

            // FR-018
            builder.Services.AddScoped<NotificationService>();

            // Register phishing analyzer and FR-010, FR-013, FR-015, FR-016 services
            builder.Services.AddScoped<IPhishingAnalyzer, PhishingAnalyzer>();
            builder.Services.AddScoped<PhishingService>();
            builder.Services.AddScoped<ClosureService>();
            builder.Services.AddScoped<IncidentNoteService>();

            var app = builder.Build();

            // create the database and sample data when the app starts
            // (if the models change, delete cylog.db so it gets created again)
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                db.Database.EnsureCreated();
                DbSeeder.Seed(db);
            }

            // Configure the HTTP request pipeline.
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Home/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseHttpsRedirection();
            app.UseRouting();

            app.UseAuthorization();

            app.MapStaticAssets();
            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}")
                .WithStaticAssets();

            app.Run();
        }
    }
}
