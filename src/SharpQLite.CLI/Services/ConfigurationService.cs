using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SharpQLite.CLI.Models;
using System.Text.Json;

namespace SharpQLite.CLI.Services;

/// <summary>
/// Service for managing CLI configuration and settings.
/// </summary>
public class ConfigurationService
{
    private readonly ILogger<ConfigurationService> _logger;
    private readonly IConfiguration _configuration;
    private readonly string _configPath;
    private SharpQLiteCliConfiguration _currentConfig;

    public ConfigurationService(ILogger<ConfigurationService> logger, IConfiguration configuration)
    {
        _logger = logger;
        _configuration = configuration;

        var configDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SharpQLite");

        if (!Directory.Exists(configDir))
        {
            Directory.CreateDirectory(configDir);
        }

        _configPath = Path.Combine(configDir, "config.json");
        _currentConfig = LoadConfiguration();
    }

    /// <summary>
    /// Gets the current CLI configuration.
    /// </summary>
    public SharpQLiteCliConfiguration GetCurrentConfiguration() => _currentConfig;

    /// <summary>
    /// Updates the CLI configuration.
    /// </summary>
    public async Task UpdateConfigurationAsync(SharpQLiteCliConfiguration config)
    {
        _currentConfig = config;
        await SaveConfigurationAsync(config);
    }

    /// <summary>
    /// Gets configuration for a specific database.
    /// </summary>
    public DatabaseConfiguration GetDatabaseConfiguration(string? databasePath = null)
    {
        var config = new DatabaseConfiguration();

        // Apply default settings
        config.JournalMode = _currentConfig.DefaultSettings.JournalMode;
        config.SynchronousMode = _currentConfig.DefaultSettings.SynchronousMode;
        config.ForeignKeysEnabled = _currentConfig.DefaultSettings.ForeignKeysEnabled;
        config.PageSize = _currentConfig.DefaultSettings.PageSize;
        config.CacheSize = _currentConfig.DefaultSettings.CacheSize;
        config.Encoding = _currentConfig.DefaultSettings.Encoding;

        // Apply database-specific settings if available
        if (!string.IsNullOrEmpty(databasePath) && _currentConfig.DatabaseSettings.TryGetValue(databasePath, out var dbConfig))
        {
            config.JournalMode = dbConfig.JournalMode ?? config.JournalMode;
            config.SynchronousMode = dbConfig.SynchronousMode ?? config.SynchronousMode;
            config.ForeignKeysEnabled = dbConfig.ForeignKeysEnabled ?? config.ForeignKeysEnabled;
            config.PageSize = dbConfig.PageSize ?? config.PageSize;
            config.CacheSize = dbConfig.CacheSize ?? config.CacheSize;
            config.Encoding = dbConfig.Encoding ?? config.Encoding;
        }

        return config;
    }

    /// <summary>
    /// Sets configuration for a specific database.
    /// </summary>
    public async Task SetDatabaseConfigurationAsync(string databasePath, DatabaseConfiguration config)
    {
        var dbConfig = new DatabaseConfigurationSettings
        {
            JournalMode = config.JournalMode,
            SynchronousMode = config.SynchronousMode,
            ForeignKeysEnabled = config.ForeignKeysEnabled,
            PageSize = config.PageSize,
            CacheSize = config.CacheSize,
            Encoding = config.Encoding
        };

        _currentConfig.DatabaseSettings[databasePath] = dbConfig;
        await SaveConfigurationAsync(_currentConfig);
    }

    /// <summary>
    /// Gets connection configuration.
    /// </summary>
    public DatabaseConnectionConfig GetConnectionConfiguration()
    {
        return new DatabaseConnectionConfig
        {
            Timeout = _currentConfig.ConnectionSettings.Timeout,
            BusyTimeout = _currentConfig.ConnectionSettings.BusyTimeout,
            CreateIfMissing = _currentConfig.ConnectionSettings.CreateIfMissing,
            Mode = _currentConfig.ConnectionSettings.DefaultMode
        };
    }

    /// <summary>
    /// Gets backup configuration.
    /// </summary>
    public BackupConfiguration GetBackupConfiguration()
    {
        return new BackupConfiguration
        {
            DefaultFormat = _currentConfig.BackupSettings.DefaultFormat,
            DefaultCompression = _currentConfig.BackupSettings.DefaultCompression,
            AutoVerify = _currentConfig.BackupSettings.AutoVerify,
            BackupDirectory = _currentConfig.BackupSettings.BackupDirectory,
            RetentionPolicy = _currentConfig.BackupSettings.RetentionPolicy,
            EncryptionEnabled = _currentConfig.BackupSettings.EncryptionEnabled
        };
    }

    /// <summary>
    /// Gets display configuration.
    /// </summary>
    public DisplayConfiguration GetDisplayConfiguration()
    {
        return new DisplayConfiguration
        {
            UseColors = _currentConfig.DisplaySettings.UseColors,
            TableFormat = _currentConfig.DisplaySettings.TableFormat,
            MaxRows = _currentConfig.DisplaySettings.MaxRows,
            ShowLineNumbers = _currentConfig.DisplaySettings.ShowLineNumbers,
            DateTimeFormat = _currentConfig.DisplaySettings.DateTimeFormat,
            NumberFormat = _currentConfig.DisplaySettings.NumberFormat
        };
    }

    /// <summary>
    /// Gets performance configuration.
    /// </summary>
    public PerformanceConfiguration GetPerformanceConfiguration()
    {
        return new PerformanceConfiguration
        {
            EnableProfiling = _currentConfig.PerformanceSettings.EnableProfiling,
            SlowQueryThreshold = _currentConfig.PerformanceSettings.SlowQueryThreshold,
            MaxConcurrentConnections = _currentConfig.PerformanceSettings.MaxConcurrentConnections,
            ConnectionPoolSize = _currentConfig.PerformanceSettings.ConnectionPoolSize,
            QueryTimeout = _currentConfig.PerformanceSettings.QueryTimeout
        };
    }

    /// <summary>
    /// Gets a list of recent databases.
    /// </summary>
    public List<RecentDatabase> GetRecentDatabases()
    {
        return _currentConfig.RecentDatabases.OrderByDescending(d => d.LastAccessed).ToList();
    }

    /// <summary>
    /// Adds a database to the recent databases list.
    /// </summary>
    public async Task AddRecentDatabaseAsync(string databasePath)
    {
        // Remove existing entry if present
        _currentConfig.RecentDatabases.RemoveAll(d => d.Path == databasePath);

        // Add new entry
        var recentDb = new RecentDatabase
        {
            Path = databasePath,
            Name = Path.GetFileNameWithoutExtension(databasePath),
            LastAccessed = DateTime.UtcNow
        };

        _currentConfig.RecentDatabases.Insert(0, recentDb);

        // Keep only the most recent entries
        while (_currentConfig.RecentDatabases.Count > 10)
        {
            _currentConfig.RecentDatabases.RemoveAt(_currentConfig.RecentDatabases.Count - 1);
        }

        await SaveConfigurationAsync(_currentConfig);
    }

    /// <summary>
    /// Clears the recent databases list.
    /// </summary>
    public async Task ClearRecentDatabasesAsync()
    {
        _currentConfig.RecentDatabases.Clear();
        await SaveConfigurationAsync(_currentConfig);
    }

    /// <summary>
    /// Gets custom aliases.
    /// </summary>
    public Dictionary<string, string> GetAliases()
    {
        return _currentConfig.Aliases.ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
    }

    /// <summary>
    /// Adds or updates an alias.
    /// </summary>
    public async Task SetAliasAsync(string name, string command)
    {
        _currentConfig.Aliases[name] = command;
        await SaveConfigurationAsync(_currentConfig);
    }

    /// <summary>
    /// Removes an alias.
    /// </summary>
    public async Task RemoveAliasAsync(string name)
    {
        _currentConfig.Aliases.Remove(name);
        await SaveConfigurationAsync(_currentConfig);
    }

    /// <summary>
    /// Gets configuration for a specific command.
    /// </summary>
    public CommandConfiguration GetCommandConfiguration(string commandName)
    {
        _currentConfig.CommandSettings.TryGetValue(commandName, out var config);
        return config ?? new CommandConfiguration();
    }

    /// <summary>
    /// Sets configuration for a specific command.
    /// </summary>
    public async Task SetCommandConfigurationAsync(string commandName, CommandConfiguration config)
    {
        _currentConfig.CommandSettings[commandName] = config;
        await SaveConfigurationAsync(_currentConfig);
    }

    /// <summary>
    /// Exports configuration to a file.
    /// </summary>
    public async Task ExportConfigurationAsync(string filePath)
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        var json = JsonSerializer.Serialize(_currentConfig, options);
        await File.WriteAllTextAsync(filePath, json);
    }

    /// <summary>
    /// Imports configuration from a file.
    /// </summary>
    public async Task ImportConfigurationAsync(string filePath)
    {
        var json = await File.ReadAllTextAsync(filePath);
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        var importedConfig = JsonSerializer.Deserialize<SharpQLiteCliConfiguration>(json, options);
        if (importedConfig != null)
        {
            _currentConfig = importedConfig;
            await SaveConfigurationAsync(_currentConfig);
        }
    }

    /// <summary>
    /// Resets configuration to defaults.
    /// </summary>
    public async Task ResetConfigurationAsync()
    {
        _currentConfig = CreateDefaultConfiguration();
        await SaveConfigurationAsync(_currentConfig);
    }

    #region Private Methods

    private SharpQLiteCliConfiguration LoadConfiguration()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                var json = File.ReadAllText(_configPath);
                var options = new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
                };

                var config = JsonSerializer.Deserialize<SharpQLiteCliConfiguration>(json, options);
                return config ?? CreateDefaultConfiguration();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load configuration file. Using defaults.");
        }

        return CreateDefaultConfiguration();
    }

    private async Task SaveConfigurationAsync(SharpQLiteCliConfiguration config)
    {
        try
        {
            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            };

            var json = JsonSerializer.Serialize(config, options);
            await File.WriteAllTextAsync(_configPath, json);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save configuration file.");
        }
    }

    private SharpQLiteCliConfiguration CreateDefaultConfiguration()
    {
        return new SharpQLiteCliConfiguration
        {
            Version = "1.0.0",
            DefaultSettings = new DefaultDatabaseSettings
            {
                JournalMode = JournalMode.Wal,
                SynchronousMode = SynchronousMode.Normal,
                ForeignKeysEnabled = true,
                PageSize = 4096,
                CacheSize = 2000,
                Encoding = "UTF-8"
            },
            ConnectionSettings = new ConnectionSettings
            {
                Timeout = 5000,
                BusyTimeout = true,
                CreateIfMissing = false,
                DefaultMode = ConnectionMode.ReadWrite
            },
            BackupSettings = new BackupSettings
            {
                DefaultFormat = BackupFormat.Native,
                DefaultCompression = CompressionType.None,
                AutoVerify = true,
                BackupDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "SharpQLite", "Backups"),
                RetentionPolicy = new RetentionPolicy
                {
                    KeepDaily = 7,
                    KeepWeekly = 4,
                    KeepMonthly = 12
                },
                EncryptionEnabled = false
            },
            DisplaySettings = new DisplaySettings
            {
                UseColors = true,
                TableFormat = "table",
                MaxRows = 1000,
                ShowLineNumbers = false,
                DateTimeFormat = "yyyy-MM-dd HH:mm:ss",
                NumberFormat = "N2"
            },
            PerformanceSettings = new PerformanceSettings
            {
                EnableProfiling = false,
                SlowQueryThreshold = 1000,
                MaxConcurrentConnections = 5,
                ConnectionPoolSize = 10,
                QueryTimeout = 30000
            },
            DatabaseSettings = new Dictionary<string, DatabaseConfigurationSettings>(),
            RecentDatabases = new List<RecentDatabase>(),
            Aliases = new Dictionary<string, string>(),
            CommandSettings = new Dictionary<string, CommandConfiguration>()
        };
    }

    #endregion
}

/// <summary>
/// Main CLI configuration class.
/// </summary>
public class SharpQLiteCliConfiguration
{
    public string Version { get; set; } = "1.0.0";
    public DefaultDatabaseSettings DefaultSettings { get; set; } = new();
    public ConnectionSettings ConnectionSettings { get; set; } = new();
    public BackupSettings BackupSettings { get; set; } = new();
    public DisplaySettings DisplaySettings { get; set; } = new();
    public PerformanceSettings PerformanceSettings { get; set; } = new();
    public Dictionary<string, DatabaseConfigurationSettings> DatabaseSettings { get; set; } = new();
    public List<RecentDatabase> RecentDatabases { get; set; } = new();
    public Dictionary<string, string> Aliases { get; set; } = new();
    public Dictionary<string, CommandConfiguration> CommandSettings { get; set; } = new();
}

/// <summary>
/// Default database settings.
/// </summary>
public class DefaultDatabaseSettings
{
    public JournalMode JournalMode { get; set; } = JournalMode.Wal;
    public SynchronousMode SynchronousMode { get; set; } = SynchronousMode.Normal;
    public bool ForeignKeysEnabled { get; set; } = true;
    public int PageSize { get; set; } = 4096;
    public int CacheSize { get; set; } = 2000;
    public string Encoding { get; set; } = "UTF-8";
}

/// <summary>
/// Database configuration settings.
/// </summary>
public class DatabaseConfigurationSettings
{
    public JournalMode? JournalMode { get; set; }
    public SynchronousMode? SynchronousMode { get; set; }
    public bool? ForeignKeysEnabled { get; set; }
    public int? PageSize { get; set; }
    public int? CacheSize { get; set; }
    public string? Encoding { get; set; }
}

/// <summary>
/// Connection settings.
/// </summary>
public class ConnectionSettings
{
    public int Timeout { get; set; } = 5000;
    public bool BusyTimeout { get; set; } = true;
    public bool CreateIfMissing { get; set; } = false;
    public ConnectionMode DefaultMode { get; set; } = ConnectionMode.ReadWrite;
}

/// <summary>
/// Backup settings.
/// </summary>
public class BackupSettings
{
    public BackupFormat DefaultFormat { get; set; } = BackupFormat.Native;
    public CompressionType DefaultCompression { get; set; } = CompressionType.None;
    public bool AutoVerify { get; set; } = true;
    public string BackupDirectory { get; set; } = string.Empty;
    public RetentionPolicy RetentionPolicy { get; set; } = new();
    public bool EncryptionEnabled { get; set; }
}

/// <summary>
/// Retention policy for backups.
/// </summary>
public class RetentionPolicy
{
    public int KeepDaily { get; set; } = 7;
    public int KeepWeekly { get; set; } = 4;
    public int KeepMonthly { get; set; } = 12;
}

/// <summary>
/// Display settings.
/// </summary>
public class DisplaySettings
{
    public bool UseColors { get; set; } = true;
    public string TableFormat { get; set; } = "table";
    public int MaxRows { get; set; } = 1000;
    public bool ShowLineNumbers { get; set; }
    public string DateTimeFormat { get; set; } = "yyyy-MM-dd HH:mm:ss";
    public string NumberFormat { get; set; } = "N2";
}

/// <summary>
/// Performance settings.
/// </summary>
public class PerformanceSettings
{
    public bool EnableProfiling { get; set; }
    public int SlowQueryThreshold { get; set; } = 1000;
    public int MaxConcurrentConnections { get; set; } = 5;
    public int ConnectionPoolSize { get; set; } = 10;
    public int QueryTimeout { get; set; } = 30000;
}

/// <summary>
/// Recent database entry.
/// </summary>
public class RecentDatabase
{
    public string Path { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DateTime LastAccessed { get; set; }
}

/// <summary>
/// Command-specific configuration.
/// </summary>
public class CommandConfiguration
{
    public Dictionary<string, object> Settings { get; set; } = new();
    public List<string> DefaultArguments { get; set; } = new();
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Backup configuration.
/// </summary>
public class BackupConfiguration
{
    public BackupFormat DefaultFormat { get; set; }
    public CompressionType DefaultCompression { get; set; }
    public bool AutoVerify { get; set; }
    public string BackupDirectory { get; set; } = string.Empty;
    public RetentionPolicy RetentionPolicy { get; set; } = new();
    public bool EncryptionEnabled { get; set; }
}

/// <summary>
/// Display configuration.
/// </summary>
public class DisplayConfiguration
{
    public bool UseColors { get; set; }
    public string TableFormat { get; set; } = string.Empty;
    public int MaxRows { get; set; }
    public bool ShowLineNumbers { get; set; }
    public string DateTimeFormat { get; set; } = string.Empty;
    public string NumberFormat { get; set; } = string.Empty;
}

/// <summary>
/// Performance configuration.
/// </summary>
public class PerformanceConfiguration
{
    public bool EnableProfiling { get; set; }
    public int SlowQueryThreshold { get; set; }
    public int MaxConcurrentConnections { get; set; }
    public int ConnectionPoolSize { get; set; }
    public int QueryTimeout { get; set; }
}