namespace SharpQLite.CLI.Models;

/// <summary>
/// Enums for integration and compatibility features.
/// </summary>

public enum CompatibilityMode
{
    SQLite3,
    SQLServer,
    PostgreSQL,
    MySQL
}

public enum MigrationType
{
    Full,
    Schema,
    Data,
    Incremental
}

public enum TestResult
{
    Passed,
    Failed,
    Skipped,
    Warning
}

public enum LogLevel
{
    Trace,
    Debug,
    Information,
    Warning,
    Error,
    Critical
}

public enum NotificationType
{
    Email,
    Slack,
    Teams,
    Webhook
}

public enum ScheduleType
{
    Once,
    Daily,
    Weekly,
    Monthly,
    Cron
}

public enum ExportFormat
{
    Csv,
    Json,
    Xml,
    Excel,
    Sql,
    Parquet
}

public enum ImportFormat
{
    Csv,
    Json,
    Xml,
    Excel,
    Sql
}

public enum CompressionType
{
    None,
    Gzip,
    Zip,
    Tar
}

public enum EncryptionType
{
    None,
    Aes,
    Rsa
}