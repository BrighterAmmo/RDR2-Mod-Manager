using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using Rdr2ModManager.Models;

namespace Rdr2ModManager.Services;

public static class ConfigService
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string ConfigPath => Path.Combine(AppContext.BaseDirectory, "manager_config.json");

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var cfg = JsonSerializer.Deserialize<AppConfig>(json, Options);
                if (cfg != null) return cfg;
            }
        }
        catch
        {
            // A broken config should never block the app from starting.
        }
        return new AppConfig();
    }

    public static void Save(AppConfig config)
    {
        try
        {
            var json = JsonSerializer.Serialize(config, Options);
            File.WriteAllText(ConfigPath, json);
        }
        catch
        {
            // Ignore config write failures (read-only folder, game running, etc.).
        }
    }
}
