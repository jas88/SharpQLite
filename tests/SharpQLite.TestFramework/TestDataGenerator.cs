using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace SharpQLite.TestFramework;

/// <summary>
/// Generates test data for various testing scenarios
/// </summary>
public class TestDataGenerator
{
    private readonly ILogger<TestDataGenerator>? _logger;
    private readonly Random _random = new();

    public TestDataGenerator(ILogger<TestDataGenerator>? logger = null)
    {
        _logger = logger;
    }

    /// <summary>
    /// Generate sample data for testing
    /// </summary>
    public async Task<DataSet> GenerateSampleDataSet(int rowCount = 1000)
    {
        var dataSet = new DataSet("TestData");

        // Users table
        var usersTable = GenerateUsersTable(rowCount);
        dataSet.Tables.Add(usersTable);

        // Orders table
        var ordersTable = GenerateOrdersTable(rowCount * 2, usersTable);
        dataSet.Tables.Add(ordersTable);

        // Products table
        var productsTable = GenerateProductsTable(100);
        dataSet.Tables.Add(productsTable);

        // OrderItems table
        var orderItemsTable = GenerateOrderItemsTable(rowCount * 3, ordersTable, productsTable);
        dataSet.Tables.Add(orderItemsTable);

        _logger?.LogInformation("Generated sample dataset with {UserCount} users, {OrderCount} orders, {ProductCount} products",
            usersTable.Rows.Count, ordersTable.Rows.Count, productsTable.Rows.Count);

        return dataSet;
    }

    /// <summary>
    /// Generate edge case test data
    /// </summary>
    public async Task<DataSet> GenerateEdgeCaseDataSet()
    {
        var dataSet = new DataSet("EdgeCaseData");

        // Table with various data types
        var typesTable = GenerateDataTypeTestTable();
        dataSet.Tables.Add(typesTable);

        // Table with NULL values
        var nullTable = GenerateNullTestTable();
        dataSet.Tables.Add(nullTable);

        // Table with Unicode data
        var unicodeTable = GenerateUnicodeTestTable();
        dataSet.Tables.Add(unicodeTable);

        // Table with large values
        var largeValueTable = GenerateLargeValueTestTable();
        dataSet.Tables.Add(largeValueTable);

        _logger?.LogInformation("Generated edge case dataset with {TableCount} tables", dataSet.Tables.Count);

        return dataSet;
    }

    /// <summary>
    /// Generate performance test data
    /// </summary>
    public async Task<DataSet> GeneratePerformanceDataSet(int sizeMB = 100)
    {
        var dataSet = new DataSet("PerformanceData");
        var targetBytes = sizeMB * 1024 * 1024;
        long currentBytes = 0;

        // Large table with random data
        var largeTable = new DataTable("LargeTable");
        largeTable.Columns.Add("id", typeof(int));
        largeTable.Columns.Add("data", typeof(string));
        largeTable.Columns.Add("timestamp", typeof(DateTime));
        largeTable.Columns.Add("value", typeof(double));

        int id = 1;
        while (currentBytes < targetBytes)
        {
            var data = GenerateRandomString(100, 1000);
            var row = largeTable.NewRow();
            row["id"] = id++;
            row["data"] = data;
            row["timestamp"] = DateTime.UtcNow.AddMinutes(-_random.Next(0, 525600)); // Random time in last year
            row["value"] = _random.NextDouble() * 1000;

            largeTable.Rows.Add(row);
            currentBytes += EstimateRowSize(row);
        }

        dataSet.Tables.Add(largeTable);

        // Index table for performance testing
        var indexTable = new DataTable("IndexTable");
        indexTable.Columns.Add("id", typeof(int));
        indexTable.Columns.Add("category", typeof(string));
        indexTable.Columns.Add("subcategory", typeof(string));
        indexTable.Columns.Add("value", typeof(decimal));

        for (int i = 1; i <= 10000; i++)
        {
            var row = indexTable.NewRow();
            row["id"] = i;
            row["category"] = $"Category_{i % 100}";
            row["subcategory"] = $"SubCategory_{i % 500}";
            row["value"] = (decimal)(_random.NextDouble() * 10000);

            indexTable.Rows.Add(row);
        }

        dataSet.Tables.Add(indexTable);

        _logger?.LogInformation("Generated performance dataset (~{SizeMB}MB) with {LargeRowCount} and {IndexRowCount} rows",
            sizeMB, largeTable.Rows.Count, indexTable.Rows.Count);

        return dataSet;
    }

    /// <summary>
    /// Generate SQL scripts for testing
    /// </summary>
    public async Task<string> GenerateTestScript(string scriptType)
    {
        return scriptType.ToLower() switch
        {
            "basic" => await GenerateBasicTestScript(),
            "transaction" => await GenerateTransactionTestScript(),
            "performance" => await GeneratePerformanceTestScript(),
            "edge_case" => await GenerateEdgeCaseTestScript(),
            "compatibility" => await GenerateCompatibilityTestScript(),
            _ => throw new ArgumentException($"Unknown script type: {scriptType}")
        };
    }

    /// <summary>
    /// Save generated data to SQL files
    /// </summary>
    public async Task SaveToSqlFilesAsync(DataSet dataSet, string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);

        foreach (DataTable table in dataSet.Tables)
        {
            var sqlFile = Path.Combine(outputDirectory, $"{table.TableName.ToLower()}.sql");
            var sql = GenerateCreateTableScript(table) + "\n" + GenerateInsertScript(table);
            await File.WriteAllTextAsync(sqlFile, sql);
        }

        _logger?.LogInformation("Saved {TableCount} tables to SQL files in {Directory}",
            dataSet.Tables.Count, outputDirectory);
    }

    private DataTable GenerateUsersTable(int rowCount)
    {
        var table = new DataTable("Users");
        table.Columns.Add("id", typeof(int));
        table.Columns.Add("username", typeof(string));
        table.Columns.Add("email", typeof(string));
        table.Columns.Add("first_name", typeof(string));
        table.Columns.Add("last_name", typeof(string));
        table.Columns.Add("birth_date", typeof(DateTime));
        table.Columns.Add("is_active", typeof(bool));
        table.Columns.Add("balance", typeof(decimal));
        table.Columns.Add("created_at", typeof(DateTime));

        var firstNames = new[] { "John", "Jane", "Michael", "Sarah", "Robert", "Emily", "David", "Jessica", "William", "Ashley" };
        var lastNames = new[] { "Smith", "Johnson", "Williams", "Brown", "Jones", "Garcia", "Miller", "Davis", "Rodriguez", "Martinez" };

        for (int i = 1; i <= rowCount; i++)
        {
            var row = table.NewRow();
            row["id"] = i;
            row["username"] = $"user{i}_{GenerateRandomString(5, 10)}";
            row["email"] = $"user{i}@example.com";
            row["first_name"] = firstNames[_random.Next(firstNames.Length)];
            row["last_name"] = lastNames[_random.Next(lastNames.Length)];
            row["birth_date"] = DateTime.UtcNow.AddYears(-(_random.Next(18, 80) * 365));
            row["is_active"] = _random.NextDouble() > 0.1;
            row["balance"] = (decimal)(_random.NextDouble() * 10000 - 5000);
            row["created_at"] = DateTime.UtcNow.AddDays(-_random.Next(0, 365));

            table.Rows.Add(row);
        }

        return table;
    }

    private DataTable GenerateOrdersTable(int orderCount, DataTable usersTable)
    {
        var table = new DataTable("Orders");
        table.Columns.Add("id", typeof(int));
        table.Columns.Add("user_id", typeof(int));
        table.Columns.Add("order_date", typeof(DateTime));
        table.Columns.Add("total_amount", typeof(decimal));
        table.Columns.Add("status", typeof(string));
        table.Columns.Add("shipping_address", typeof(string));

        var statuses = new[] { "pending", "processing", "shipped", "delivered", "cancelled" };

        for (int i = 1; i <= orderCount; i++)
        {
            var userId = _random.Next(1, usersTable.Rows.Count + 1);
            var row = table.NewRow();
            row["id"] = i;
            row["user_id"] = userId;
            row["order_date"] = DateTime.UtcNow.AddDays(-_random.Next(0, 365));
            row["total_amount"] = (decimal)(_random.NextDouble() * 1000 + 10);
            row["status"] = statuses[_random.Next(statuses.Length)];
            row["shipping_address"] = $"{GenerateRandomString(10, 20)} Street, City {_random.Next(1, 100)}";

            table.Rows.Add(row);
        }

        return table;
    }

    private DataTable GenerateProductsTable(int productCount)
    {
        var table = new DataTable("Products");
        table.Columns.Add("id", typeof(int));
        table.Columns.Add("name", typeof(string));
        table.Columns.Add("description", typeof(string));
        table.Columns.Add("price", typeof(decimal));
        table.Columns.Add("category", typeof(string));
        table.Columns.Add("stock_quantity", typeof(int));
        table.Columns.Add("is_active", typeof(bool));

        var categories = new[] { "Electronics", "Clothing", "Books", "Home", "Sports", "Toys", "Food", "Beauty" };
        var productNames = new[]
        {
            "Premium Widget", "Ultra Gadget", "Super Device", "Mega Product", "Elite Item",
            "Pro Tool", "Max Equipment", "Ultra Gear", "Super Tool", "Power Device"
        };

        for (int i = 1; i <= productCount; i++)
        {
            var row = table.NewRow();
            row["id"] = i;
            row["name"] = $"{productNames[_random.Next(productNames.Length)]} {i}";
            row["description"] = GenerateRandomString(50, 200);
            row["price"] = (decimal)(_random.NextDouble() * 500 + 5);
            row["category"] = categories[_random.Next(categories.Length)];
            row["stock_quantity"] = _random.Next(0, 1000);
            row["is_active"] = _random.NextDouble() > 0.05;

            table.Rows.Add(row);
        }

        return table;
    }

    private DataTable GenerateOrderItemsTable(int itemCount, DataTable ordersTable, DataTable productsTable)
    {
        var table = new DataTable("OrderItems");
        table.Columns.Add("id", typeof(int));
        table.Columns.Add("order_id", typeof(int));
        table.Columns.Add("product_id", typeof(int));
        table.Columns.Add("quantity", typeof(int));
        table.Columns.Add("unit_price", typeof(decimal));

        for (int i = 1; i <= itemCount; i++)
        {
            var orderId = _random.Next(1, ordersTable.Rows.Count + 1);
            var productId = _random.Next(1, productsTable.Rows.Count + 1);
            var row = table.NewRow();
            row["id"] = i;
            row["order_id"] = orderId;
            row["product_id"] = productId;
            row["quantity"] = _random.Next(1, 10);
            row["unit_price"] = (decimal)(_random.NextDouble() * 100 + 1);

            table.Rows.Add(row);
        }

        return table;
    }

    private DataTable GenerateDataTypeTestTable()
    {
        var table = new DataTable("DataTypeTest");
        table.Columns.Add("id", typeof(int));
        table.Columns.Add("text_value", typeof(string));
        table.Columns.Add("integer_value", typeof(int));
        table.Columns.Add("bigint_value", typeof(long));
        table.Columns.Add("real_value", typeof(double));
        table.Columns.Add("decimal_value", typeof(decimal));
        table.Columns.Add("boolean_value", typeof(bool));
        table.Columns.Add("date_value", typeof(DateTime));
        table.Columns.Add("binary_value", typeof(byte[]));
        table.Columns.Add("null_value", typeof(string));

        var data = new[]
        {
            new { Text = "normal", Int = 42, BigInt = 9223372036854775807L, Real = 3.14159, Decimal = 123.45m, Bool = true, Date = DateTime.Now, Binary = new byte[] { 1, 2, 3 }, Null = (string?)null },
            new { Text = "", Int = -42, BigInt = -9223372036854775808L, Real = -3.14159, Decimal = -123.45m, Bool = false, Date = DateTime.MinValue, Binary = Array.Empty<byte>(), Null = "" },
            new { Text = "special chars: !@#$%^&*()", Int = 0, BigInt = 0L, Real = 0.0, Decimal = 0m, Bool = true, Date = DateTime.MaxValue, Binary = (byte[]?)null, Null = "not null" }
        };

        int id = 1;
        foreach (var item in data)
        {
            var row = table.NewRow();
            row["id"] = id++;
            row["text_value"] = item.Text;
            row["integer_value"] = item.Int;
            row["bigint_value"] = item.BigInt;
            row["real_value"] = item.Real;
            row["decimal_value"] = item.Decimal;
            row["boolean_value"] = item.Bool;
            row["date_value"] = item.Date;
            row["binary_value"] = item.Binary;
            row["null_value"] = item.Null;

            table.Rows.Add(row);
        }

        return table;
    }

    private DataTable GenerateNullTestTable()
    {
        var table = new DataTable("NullTest");
        table.Columns.Add("id", typeof(int));
        table.Columns.Add("null_string", typeof(string));
        table.Columns.Add("null_int", typeof(int));
        table.Columns.Add("null_decimal", typeof(decimal));
        table.Columns.Add("null_date", typeof(DateTime));
        table.Columns.Add("null_bool", typeof(bool));

        for (int i = 1; i <= 10; i++)
        {
            var row = table.NewRow();
            row["id"] = i;
            row["null_string"] = i % 3 == 0 ? null : $"value_{i}";
            row["null_int"] = i % 4 == 0 ? DBNull.Value : i;
            row["null_decimal"] = i % 5 == 0 ? DBNull.Value : (decimal)i * 1.1m;
            row["null_date"] = i % 2 == 0 ? DBNull.Value : DateTime.Now.AddDays(i);
            row["null_bool"] = i % 6 == 0 ? DBNull.Value : i % 2 == 0;

            table.Rows.Add(row);
        }

        return table;
    }

    private DataTable GenerateUnicodeTestTable()
    {
        var table = new DataTable("UnicodeTest");
        table.Columns.Add("id", typeof(int));
        table.Columns.Add("unicode_text", typeof(string));
        table.Columns.Add("emoji", typeof(string));
        table.Columns.Add("mixed_script", typeof(string));

        var unicodeTexts = new[]
        {
            "English text",
            "Русский текст", // Russian
            "中文文本", // Chinese
            "العربية النص", // Arabic
            "עברית טקסט", // Hebrew
            "テキスト日本語", // Japanese
            "한국어 텍스트", // Korean
            "Texte français", // French
            "Deutsch Text", // German
            "Texto español" // Spanish
        };

        var emojis = new[]
        {
            "😀", "🎉", "🚀", "💻", "📚", "🌟", "🔥", "💎", "🎨", "🎯"
        };

        int id = 1;
        foreach (var text in unicodeTexts)
        {
            var row = table.NewRow();
            row["id"] = id++;
            row["unicode_text"] = text;
            row["emoji"] = emojis[_random.Next(emojis.Length)];
            row["mixed_script"] = $"{text} {emojis[_random.Next(emojis.Length)]} Mixed content";

            table.Rows.Add(row);
        }

        return table;
    }

    private DataTable GenerateLargeValueTestTable()
    {
        var table = new DataTable("LargeValueTest");
        table.Columns.Add("id", typeof(int));
        table.Columns.Add("large_text", typeof(string));
        table.Columns.Add("large_binary", typeof(byte[]));

        var largeText = GenerateRandomString(10000, 50000);
        var largeBinary = GenerateRandomBytes(10000);

        for (int i = 1; i <= 5; i++)
        {
            var row = table.NewRow();
            row["id"] = i;
            row["large_text"] = largeText + $"_chunk_{i}";
            row["large_binary"] = largeBinary.Concat(BitConverter.GetBytes(i)).ToArray();

            table.Rows.Add(row);
        }

        return table;
    }

    private string GenerateRandomString(int minLength, int maxLength)
    {
        var length = _random.Next(minLength, maxLength + 1);
        var chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 ";
        var result = new char[length];

        for (int i = 0; i < length; i++)
        {
            result[i] = chars[_random.Next(chars.Length)];
        }

        return new string(result);
    }

    private byte[] GenerateRandomBytes(int length)
    {
        var bytes = new byte[length];
        _random.NextBytes(bytes);
        return bytes;
    }

    private long EstimateRowSize(DataRow row)
    {
        long size = 0;
        foreach (var item in row.ItemArray)
        {
            if (item == null || item == DBNull.Value)
                continue;

            if (item is string str)
                size += Encoding.UTF8.GetByteCount(str);
            else if (item is byte[] bytes)
                size += bytes.Length;
            else
                size += 8; // Estimate for other types
        }
        return size;
    }

    private string GenerateCreateTableScript(DataTable table)
    {
        var sql = new StringBuilder();
        sql.AppendLine($"CREATE TABLE {table.TableName} (");

        var columns = new List<string>();
        foreach (DataColumn column in table.Columns)
        {
            var columnType = GetSqlType(column.DataType);
            var nullable = column.AllowDBNull ? "" : " NOT NULL";
            columns.Add($"    {column.ColumnName} {columnType}{nullable}");
        }

        sql.AppendLine(string.Join(",\n", columns));
        sql.AppendLine(");");

        return sql.ToString();
    }

    private string GenerateInsertScript(DataTable table)
    {
        var sql = new StringBuilder();
        var columnNames = string.Join(", ", table.Columns.Cast<DataColumn>().Select(c => c.ColumnName));

        foreach (DataRow row in table.Rows)
        {
            var values = new List<string>();
            foreach (var item in row.ItemArray)
            {
                if (item == null || item == DBNull.Value)
                    values.Add("NULL");
                else if (item is string str)
                    values.Add($"'{str.Replace("'", "''")}'");
                else if (item is DateTime dt)
                    values.Add($"'{dt:yyyy-MM-dd HH:mm:ss}'");
                else if (item is bool b)
                    values.Add(b ? "1" : "0");
                else
                    values.Add(item.ToString() ?? "NULL");
            }

            sql.AppendLine($"INSERT INTO {table.TableName} ({columnNames}) VALUES ({string.Join(", ", values)});");
        }

        return sql.ToString();
    }

    private string GetSqlType(Type type)
    {
        if (type == typeof(int) || type == typeof(int?))
            return "INTEGER";
        if (type == typeof(long) || type == typeof(long?))
            return "INTEGER";
        if (type == typeof(string))
            return "TEXT";
        if (type == typeof(double) || type == typeof(double?))
            return "REAL";
        if (type == typeof(decimal) || type == typeof(decimal?))
            return "REAL";
        if (type == typeof(DateTime) || type == typeof(DateTime?))
            return "TEXT";
        if (type == typeof(bool) || type == typeof(bool?))
            return "INTEGER";
        if (type == typeof(byte[]))
            return "BLOB";

        return "TEXT"; // Default
    }

    private async Task<string> GenerateBasicTestScript()
    {
        return @"
-- Basic SQL functionality test
CREATE TABLE users (
    id INTEGER PRIMARY KEY,
    name TEXT NOT NULL,
    email TEXT UNIQUE,
    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP
);

INSERT INTO users (name, email) VALUES
    ('Alice', 'alice@example.com'),
    ('Bob', 'bob@example.com'),
    ('Charlie', 'charlie@example.com');

SELECT * FROM users ORDER BY name;
";
    }

    private async Task<string> GenerateTransactionTestScript()
    {
        return @"
-- Transaction test
BEGIN TRANSACTION;

CREATE TABLE counter (
    id INTEGER PRIMARY KEY,
    value INTEGER DEFAULT 0
);

INSERT INTO counter (id, value) VALUES (1, 0);

UPDATE counter SET value = value + 1 WHERE id = 1;
SELECT * FROM counter;

ROLLBACK;
SELECT * FROM counter;

BEGIN TRANSACTION;
UPDATE counter SET value = value + 1 WHERE id = 1;
COMMIT;
SELECT * FROM counter;
";
    }

    private async Task<string> GeneratePerformanceTestScript()
    {
        return @"
-- Performance test
CREATE TABLE performance_test (
    id INTEGER PRIMARY KEY,
    data TEXT,
    value REAL,
    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP
);

CREATE INDEX idx_performance_data ON performance_test(data);
CREATE INDEX idx_performance_value ON performance_test(value);

-- Insert test data
INSERT INTO performance_test (data, value)
SELECT 'data_' || (rowid), random() / 1000000.0
FROM generate_series(1, 10000);

-- Query test
SELECT COUNT(*) FROM performance_test WHERE value > 0.5;
SELECT data, AVG(value) FROM performance_test GROUP BY data LIMIT 10;
";
    }

    private async Task<string> GenerateEdgeCaseTestScript()
    {
        return @"
-- Edge case test
CREATE TABLE edge_cases (
    id INTEGER PRIMARY KEY,
    null_value TEXT,
    empty_string TEXT,
    large_text TEXT,
    unicode_text TEXT,
    special_chars TEXT
);

INSERT INTO edge_cases VALUES
    (1, NULL, '', 'Large text content...', 'Unicode: 中文 русский العربية', 'Special: !@#$%^&*()'),
    (2, '', NULL, '', '', ''),
    (3, 'not null', 'not empty', NULL, NULL, 'normal');

-- Test queries with NULL
SELECT * FROM edge_cases WHERE null_value IS NULL;
SELECT * FROM edge_cases WHERE null_value IS NOT NULL;
SELECT * FROM edge_cases WHERE empty_string = '';
";
    }

    private async Task<string> GenerateCompatibilityTestScript()
    {
        return @"
-- Compatibility test for C# vs C SQLite
-- Tests various SQLite features and edge cases

PRAGMA journal_mode = WAL;
PRAGMA synchronous = NORMAL;
PRAGMA foreign_keys = ON;

CREATE TABLE parent (
    id INTEGER PRIMARY KEY,
    name TEXT NOT NULL
);

CREATE TABLE child (
    id INTEGER PRIMARY KEY,
    parent_id INTEGER,
    name TEXT NOT NULL,
    FOREIGN KEY (parent_id) REFERENCES parent(id) ON DELETE CASCADE
);

INSERT INTO parent (name) VALUES ('Parent 1');
INSERT INTO child (parent_id, name) VALUES (1, 'Child 1');

-- Test foreign key constraint
INSERT INTO child (parent_id, name) VALUES (999, 'Orphan Child');

-- Test transactions with savepoints
BEGIN TRANSACTION;
INSERT INTO parent (name) VALUES ('Parent 2');
SAVEPOINT sp1;
INSERT INTO child (parent_id, name) VALUES (2, 'Child 2');
ROLLBACK TO sp1;
COMMIT;

-- Test various data types
CREATE TABLE types_test (
    id INTEGER PRIMARY KEY,
    int_val INTEGER,
    real_val REAL,
    text_val TEXT,
    blob_val BLOB,
    null_val TEXT
);

INSERT INTO types_test VALUES
    (1, 42, 3.14159, 'text', x'48656c6c6f', NULL),
    (2, -42, -3.14159, '', x'', '');

SELECT * FROM types_test;
";
    }
}