using CyLog.Data;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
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

            // Database (PostgreSQL / Supabase via Npgsql)
            // Accepts either an Npgsql key-value connection string or a Supabase postgresql:// URI.
            string? rawConnectionString = builder.Configuration.GetConnectionString("DefaultConnection")
                ?? builder.Configuration["DATABASE_URL"];
            string connectionString = PostgresConnectionHelper.NormalizeConnectionString(rawConnectionString ?? string.Empty);

            builder.Services.AddDbContext<AppDbContext>(options =>
                options.UseNpgsql(connectionString, npgsql =>
                    npgsql.EnableRetryOnFailure(
                        maxRetryCount: 3,
                        maxRetryDelay: TimeSpan.FromSeconds(5),
                        errorCodesToAdd: null)));

            // FR-001, FR-002: cookie session authentication (30-minute inactivity timeout)
            builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
                .AddCookie(options =>
                {
                    options.Cookie.Name = "cylog_session";
                    options.Cookie.HttpOnly = true;
                    options.Cookie.SameSite = SameSiteMode.Lax;
                    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                    options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
                    options.SlidingExpiration = true;
                    options.Events.OnRedirectToLogin = context =>
                    {
                        if (context.Request.Path.StartsWithSegments("/api"))
                        {
                            context.Response.StatusCode = 401;
                            ErrorResponse body = new ErrorResponse();
                            body.Error.Code = "UNAUTHENTICATED";
                            body.Error.Message = "You must be logged in.";
                            return context.Response.WriteAsJsonAsync(body);
                        }
                        context.Response.Redirect(context.RedirectUri);
                        return Task.CompletedTask;
                    };
                    options.Events.OnRedirectToAccessDenied = context =>
                    {
                        if (context.Request.Path.StartsWithSegments("/api"))
                        {
                            context.Response.StatusCode = 403;
                            ErrorResponse body = new ErrorResponse();
                            body.Error.Code = "FORBIDDEN";
                            body.Error.Message = "You do not have permission to view this page.";
                            return context.Response.WriteAsJsonAsync(body);
                        }
                        context.Response.Redirect(context.RedirectUri);
                        return Task.CompletedTask;
                    };
                });

            // FR-001, FR-002, FR-003
            builder.Services.AddScoped<CurrentUserService>();
            builder.Services.AddScoped<AuthService>();
            builder.Services.AddScoped<UserService>();
            builder.Services.AddScoped<IncidentService>();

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

            // FR-014: Reporter fix confirmation
            builder.Services.AddScoped<ReporterFeedbackService>();

            // FR-017: Response checklists per incident type
            builder.Services.AddScoped<ChecklistService>();

            // FR-019: Response targets & overdue tracking
            builder.Services.AddScoped<ResponseTargetCalculator>();

            var app = builder.Build();

            // Apply pending EF Core migrations automatically on startup,
            // and seed sample users/incidents only in Development (or when explicitly enabled).
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                db.Database.Migrate();

                bool seedSampleData = app.Environment.IsDevelopment() ||
                    builder.Configuration.GetValue<bool>("Database:SeedSampleData");

                if (seedSampleData)
                {
                    DbSeeder.Seed(db);
                    AuthSeeder.SeedPasswords(db);
                }
            }

            // Configure the HTTP request pipeline.
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Home/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseHttpsRedirection();
            // JS modules (ui.js, pages/*.js) are imported without a ?v= hash, so force the browser
            // to revalidate scripts/styles (cheap 304 via ETag) instead of reusing stale cached copies.
            app.UseStaticFiles(new StaticFileOptions
            {
                OnPrepareResponse = ctx =>
                {
                    string path = ctx.File.Name;
                    if (path.EndsWith(".js", StringComparison.OrdinalIgnoreCase) ||
                        path.EndsWith(".css", StringComparison.OrdinalIgnoreCase))
                    {
                        ctx.Context.Response.Headers["Cache-Control"] = "no-cache";
                    }
                }
            });
            app.UseRouting();

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapStaticAssets();
            app.MapControllers();
            app.MapControllerRoute(
                name: "default",
                pattern: "{controller}/{action}/{id?}")
                .WithStaticAssets();

            app.Run();
        }
    }
}
