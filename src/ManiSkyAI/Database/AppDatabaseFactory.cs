using System.IO;
using ManiSkyAI.Core.Database;
using ManiSkyAI.Services;

namespace ManiSkyAI.Database;

public static class AppDatabaseFactory
{
    public static ChatDatabase CreateDefault()
    {
        var dbPath = Path.Combine(SettingsService.DataDirectory, "history.db");
        return new ChatDatabase(dbPath);
    }
}
