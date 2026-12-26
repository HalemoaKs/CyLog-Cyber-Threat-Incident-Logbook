using CyLog.Data;
using CyLog.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace CyLog.Tests;

internal static class TestNotifications
{
    internal static NotificationService Create(AppDbContext db) =>
        new(db, new ConfigurationBuilder().Build(), NullLogger<NotificationService>.Instance);
}
