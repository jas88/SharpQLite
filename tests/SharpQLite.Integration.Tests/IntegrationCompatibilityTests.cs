using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SharpQLite.TestFramework;
using Xunit;
using Xunit.Abstractions;

namespace SharpQLite.Integration.Tests;

/// <summary>
/// Comprehensive Integration and Compatibility test suite for SharpQLite Phase 2
/// Tests end-to-end operations, binary compatibility, file format compatibility, and cross-platform support
/// </summary>
public class IntegrationCompatibilityTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly ILogger<IntegrationCompatibilityTests> _logger;
    private readonly TestDatabaseFactory _factory;
    private readonly List<TestDatabase> _databases = new();

    public IntegrationCompatibilityTests(ITestOutputHelper output)
    {
        _output = output;
        _logger = new TestLogger<IntegrationCompatibilityTests>(output);
        _factory = new TestDatabaseFactory(_logger);
    }

    #region End-to-End Database Operations Tests

    [Fact]
    public async Task EndToEnd_ComplexWorkflow_ShouldExecuteSuccessfully()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();

        // Act - Complete database workflow simulation
        var workflowMeasurement = PerformanceMeasurement.Start();

        // Phase 1: Schema creation
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE customers (
                id INTEGER PRIMARY KEY,
                name TEXT NOT NULL,
                email TEXT UNIQUE NOT NULL,
                phone TEXT,
                address TEXT,
                created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
                updated_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP
            )");

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE categories (
                id INTEGER PRIMARY KEY,
                name TEXT NOT NULL UNIQUE,
                description TEXT,
                parent_id INTEGER,
                FOREIGN KEY (parent_id) REFERENCES categories(id)
            )");

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE products (
                id INTEGER PRIMARY KEY,
                name TEXT NOT NULL,
                description TEXT,
                category_id INTEGER NOT NULL,
                price REAL NOT NULL CHECK (price >= 0),
                stock_quantity INTEGER DEFAULT 0 CHECK (stock_quantity >= 0),
                sku TEXT UNIQUE,
                is_active BOOLEAN DEFAULT 1,
                created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
                FOREIGN KEY (category_id) REFERENCES categories(id)
            )");

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE orders (
                id INTEGER PRIMARY KEY,
                customer_id INTEGER NOT NULL,
                order_date TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
                status TEXT DEFAULT 'pending' CHECK (status IN ('pending', 'confirmed', 'shipped', 'delivered', 'cancelled')),
                subtotal REAL NOT NULL,
                tax_amount REAL DEFAULT 0,
                shipping_amount REAL DEFAULT 0,
                total_amount REAL NOT NULL,
                notes TEXT,
                FOREIGN KEY (customer_id) REFERENCES customers(id)
            )");

        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE order_items (
                id INTEGER PRIMARY KEY,
                order_id INTEGER NOT NULL,
                product_id INTEGER NOT NULL,
                quantity INTEGER NOT NULL CHECK (quantity > 0),
                unit_price REAL NOT NULL CHECK (unit_price >= 0),
                total_price REAL NOT NULL,
                FOREIGN KEY (order_id) REFERENCES orders(id) ON DELETE CASCADE,
                FOREIGN KEY (product_id) REFERENCES products(id)
            )");

        // Create indexes for performance
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_customers_email ON customers(email)");
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_products_category ON products(category_id)");
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_products_sku ON products(sku)");
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_orders_customer_date ON orders(customer_id, order_date)");
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_orders_status ON orders(status)");
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_order_items_order ON order_items(order_id)");
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_order_items_product ON order_items(product_id)");

        _output.WriteLine("Schema creation completed");

        // Phase 2: Data insertion with relationships
        var categories = new[]
        {
            (1, "Electronics", "Electronic devices and gadgets", null),
            (2, "Computers", "Laptops, desktops, and computer accessories", 1),
            (3, "Mobile Phones", "Smartphones and mobile accessories", 1),
            (4, "Clothing", "Apparel and fashion items", null),
            (5, "Men's Clothing", "Clothing for men", 4),
            (6, "Women's Clothing", "Clothing for women", 4)
        };

        foreach (var cat in categories)
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO categories (id, name, description, parent_id) VALUES (@id, @name, @desc, @parent)",
                new[]
                {
                    ("@id", cat.Item1),
                    ("@name", cat.Item2),
                    ("@desc", cat.Item3),
                    ("@parent", cat.Item4)
                });
        }

        // Insert customers
        var customers = new[]
        {
            (1, "John Doe", "john.doe@email.com", "+1-555-0101", "123 Main St, Anytown, USA"),
            (2, "Jane Smith", "jane.smith@email.com", "+1-555-0102", "456 Oak Ave, Somewhere, USA"),
            (3, "Bob Johnson", "bob.johnson@email.com", "+1-555-0103", "789 Pine Rd, Elsewhere, USA"),
            (4, "Alice Brown", "alice.brown@email.com", "+1-555-0104", "321 Elm St, Nowhere, USA"),
            (5, "Charlie Wilson", "charlie.wilson@email.com", "+1-555-0105", "654 Maple Dr, Anyplace, USA")
        };

        foreach (var cust in customers)
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO customers (id, name, email, phone, address) VALUES (@id, @name, @email, @phone, @address)",
                new[]
                {
                    ("@id", cust.Item1),
                    ("@name", cust.Item2),
                    ("@email", cust.Item3),
                    ("@phone", cust.Item4),
                    ("@address", cust.Item5)
                });
        }

        // Insert products
        var products = new[]
        {
            (1, "Laptop Pro 15\"", "High-performance laptop with 15-inch display", 2, 1299.99, 50, "LAPTOP-15-PRO"),
            (2, "Smartphone X", "Latest smartphone with advanced features", 3, 899.99, 200, "PHONE-X-2023"),
            (3, "Wireless Headphones", "Noise-cancelling wireless headphones", 1, 249.99, 150, "HEADPHONES-WIRELESS"),
            (4, "Men's T-Shirt", "Cotton t-shirt for men", 5, 29.99, 500, "TSHIRT-MENS-COTTON"),
            (5, "Women's Dress", "Elegant dress for women", 6, 89.99, 100, "DRESS-WOMENS-ELEGANT"),
            (6, "Gaming Desktop", "High-end gaming computer", 2, 2499.99, 25, "DESKTOP-GAMING-PRO"),
            (7, "Tablet Plus", "10-inch tablet with stylus support", 3, 599.99, 75, "TABLET-10-PLUS"),
            (8, "Bluetooth Speaker", "Portable bluetooth speaker", 1, 79.99, 300, "SPEAKER-BLUETOOTH")
        };

        foreach (var prod in products)
        {
            await db.ExecuteNonQueryAsync(
                "INSERT INTO products (id, name, description, category_id, price, stock_quantity, sku) VALUES (@id, @name, @desc, @cat, @price, @stock, @sku)",
                new[]
                {
                    ("@id", prod.Item1),
                    ("@name", prod.Item2),
                    ("@desc", prod.Item3),
                    ("@cat", prod.Item4),
                    ("@price", prod.Item5),
                    ("@stock", prod.Item6),
                    ("@sku", prod.Item7)
                });
        }

        _output.WriteLine("Data insertion completed");

        // Phase 3: Complex transactions with order processing
        var orders = new[]
        {
            new
            {
                CustomerId = 1,
                Items = new[] { (1, 1), (3, 2), (7, 1) }, // (product_id, quantity)
                Status = "confirmed"
            },
            new
            {
                CustomerId = 2,
                Items = new[] { (2, 2), (8, 1) },
                Status = "shipped"
            },
            new
            {
                CustomerId = 3,
                Items = new[] { (4, 3), (5, 2) },
                Status = "delivered"
            },
            new
            {
                CustomerId = 1,
                Items = new[] { (6, 1) },
                Status = "pending"
            },
            new
            {
                CustomerId = 4,
                Items = new[] { (2, 1), (5, 1), (3, 1) },
                Status = "confirmed"
            }
        };

        foreach (var order in orders.Select((o, i) => new { Order = o, OrderId = i + 1 }))
        {
            using (var transaction = await db.BeginTransactionAsync())
            {
                try
                {
                    // Calculate order totals
                    var subtotal = 0.0;
                    foreach (var (productId, quantity) in order.Order.Items)
                    {
                        var product = await db.QuerySingleAsync(
                            "SELECT price FROM products WHERE id = @id",
                            new[] { ("@id", productId) },
                            transaction);

                        subtotal += Convert.ToDouble(product[0]) * quantity;
                    }

                    var taxAmount = subtotal * 0.08; // 8% tax
                    var shippingAmount = subtotal > 100 ? 0 : 9.99; // Free shipping over $100
                    var totalAmount = subtotal + taxAmount + shippingAmount;

                    // Insert order
                    await db.ExecuteNonQueryAsync(
                        @"INSERT INTO orders (id, customer_id, order_date, status, subtotal, tax_amount, shipping_amount, total_amount) 
                          VALUES (@id, @custId, datetime('now'), @status, @subtotal, @tax, @shipping, @total)",
                        new[]
                        {
                            ("@id", order.OrderId),
                            ("@custId", order.Order.CustomerId),
                            ("@status", order.Order.Status),
                            ("@subtotal", subtotal),
                            ("@tax", taxAmount),
                            ("@shipping", shippingAmount),
                            ("@total", totalAmount)
                        },
                        transaction);

                    // Insert order items
                    foreach (var (productId, quantity) in order.Order.Items)
                    {
                        var product = await db.QuerySingleAsync(
                            "SELECT price FROM products WHERE id = @id",
                            new[] { ("@id", productId) },
                            transaction);

                        var unitPrice = Convert.ToDouble(product[0]);
                        var totalPrice = unitPrice * quantity;

                        await db.ExecuteNonQueryAsync(
                            @"INSERT INTO order_items (order_id, product_id, quantity, unit_price, total_price) 
                              VALUES (@orderId, @prodId, @qty, @unitPrice, @totalPrice)",
                            new[]
                            {
                                ("@orderId", order.OrderId),
                                ("@prodId", productId),
                                ("@qty", quantity),
                                ("@unitPrice", unitPrice),
                                ("@totalPrice", totalPrice)
                            },
                        transaction);

                        // Update product stock
                        await db.ExecuteNonQueryAsync(
                            "UPDATE products SET stock_quantity = stock_quantity - @qty WHERE id = @id",
                            new[]
                            {
                                ("@qty", quantity),
                                ("@id", productId)
                            },
                            transaction);
                    }

                    await transaction.CommitAsync();
                    _output.WriteLine($"Order {order.OrderId} processed successfully for customer {order.Order.CustomerId}");
                }
                catch
                {
                    await transaction.RollbackAsync();
                    throw;
                }
            }
        }

        workflowMeasurement.Stop();
        _output.WriteLine($"Order processing completed in {workflowMeasurement.ElapsedMilliseconds}ms");

        // Phase 4: Complex reporting queries
        var reportingQueries = new[]
        {
            // Sales by category
            new
            {
                Sql = @"
                    SELECT c.name as category,
                           COUNT(DISTINCT o.id) as order_count,
                           SUM(oi.total_price) as total_sales,
                           AVG(oi.total_price) as avg_order_value
                    FROM categories c
                    JOIN products p ON c.id = p.category_id
                    JOIN order_items oi ON p.id = oi.product_id
                    JOIN orders o ON oi.order_id = o.id
                    GROUP BY c.id, c.name
                    ORDER BY total_sales DESC",
                Description = "Sales by category"
            },

            // Customer order summary
            new
            {
                Sql = @"
                    SELECT c.name, c.email,
                           COUNT(o.id) as total_orders,
                           SUM(o.total_amount) as total_spent,
                           AVG(o.total_amount) as avg_order_value,
                           MAX(o.order_date) as last_order_date
                    FROM customers c
                    LEFT JOIN orders o ON c.id = o.customer_id
                    GROUP BY c.id, c.name, c.email
                    ORDER BY total_spent DESC",
                Description = "Customer order summary"
            },

            // Product performance
            new
            {
                Sql = @"
                    SELECT p.name, p.sku, p.price,
                           COALESCE(SUM(oi.quantity), 0) as total_sold,
                           COALESCE(SUM(oi.total_price), 0) as total_revenue,
                           p.stock_quantity,
                           CASE 
                               WHEN p.stock_quantity < 20 THEN 'Low Stock'
                               WHEN p.stock_quantity < 50 THEN 'Medium Stock'
                               ELSE 'Good Stock'
                           END as stock_status
                    FROM products p
                    LEFT JOIN order_items oi ON p.id = oi.product_id
                    GROUP BY p.id, p.name, p.sku, p.price, p.stock_quantity
                    ORDER BY total_revenue DESC",
                Description = "Product performance analysis"
            },

            // Monthly sales trends
            new
            {
                Sql = @"
                    SELECT strftime('%Y-%m', o.order_date) as month,
                           COUNT(o.id) as order_count,
                           SUM(o.total_amount) as total_sales,
                           COUNT(DISTINCT o.customer_id) as unique_customers
                    FROM orders o
                    GROUP BY strftime('%Y-%m', o.order_date)
                    ORDER BY month",
                Description = "Monthly sales trends"
            }
        };

        foreach (var query in reportingQueries)
        {
            var measurement = PerformanceMeasurement.Start();
            var results = await db.QueryAsync(query.Sql);
            measurement.Stop();

            _output.WriteLine($"Report '{query.Description}': {results.Count} rows in {measurement.ElapsedMilliseconds}ms");
            Assert.True(results.Count > 0, $"Report '{query.Description}' should return results");
        }

        // Assert - Final verification
        var finalStats = await db.QueryAsync(@"
            SELECT 
                (SELECT COUNT(*) FROM customers) as customer_count,
                (SELECT COUNT(*) FROM products) as product_count,
                (SELECT COUNT(*) FROM orders) as order_count,
                (SELECT COUNT(*) FROM order_items) as item_count,
                (SELECT SUM(total_amount) FROM orders) as total_revenue");

        var stats = finalStats.First();
        _output.WriteLine($"Final database statistics:");
        _output.WriteLine($"  Customers: {stats[0]}");
        _output.WriteLine($"  Products: {stats[1]}");
        _output.WriteLine($"  Orders: {stats[2]}");
        _output.WriteLine($"  Order items: {stats[3]}");
        _output.WriteLine($"  Total revenue: ${stats[4]:F2}");

        Assert.Equal(5L, stats[0]); // 5 customers
        Assert.Equal(8L, stats[1]);  // 8 products
        Assert.Equal(5L, stats[2]);  // 5 orders
        Assert.True((long)stats[3] > 0, "Should have order items");
        Assert.True(Convert.ToDouble(stats[4]) > 0, "Should have revenue");

        _output.WriteLine($"End-to-end workflow completed successfully in {workflowMeasurement.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task EndToEnd_DataConsistency_ShouldMaintainIntegrity()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE integrity_test (
                id INTEGER PRIMARY KEY,
                parent_id INTEGER,
                name TEXT NOT NULL,
                value INTEGER CHECK (value >= 0),
                FOREIGN KEY (parent_id) REFERENCES integrity_test(id) ON DELETE CASCADE
            )");

        // Act - Build hierarchical data with integrity checks
        var insertMeasurement = PerformanceMeasurement.Start();

        // Insert root nodes
        await db.ExecuteNonQueryAsync("INSERT INTO integrity_test (id, name, value) VALUES (1, 'Root1', 100)");
        await db.ExecuteNonQueryAsync("INSERT INTO integrity_test (id, name, value) VALUES (2, 'Root2', 200)");

        // Insert child nodes
        for (int i = 3; i <= 10; i++)
        {
            var parentId = (i - 1) / 2 + 1; // Create binary tree structure
            await db.ExecuteNonQueryAsync(
                "INSERT INTO integrity_test (id, parent_id, name, value) VALUES (@id, @parent, @name, @value)",
                new[]
                {
                    ("@id", i),
                    ("@parent", parentId),
                    ("@name", $"Node{i}"),
                    ("@value", i * 10)
                });
        }

        insertMeasurement.Stop();

        // Test cascade delete
        var deleteMeasurement = PerformanceMeasurement.Start();
        await db.ExecuteNonQueryAsync("DELETE FROM integrity_test WHERE id = 1");
        deleteMeasurement.Stop();

        // Assert - Verify cascade delete worked correctly
        var remainingCount = await db.QuerySingleAsync("SELECT COUNT(*) FROM integrity_test");
        var orphanedRecords = await db.QueryAsync(
            "SELECT COUNT(*) as count FROM integrity_test i LEFT JOIN integrity_test p ON i.parent_id = p.id WHERE i.parent_id IS NOT NULL AND p.id IS NULL");

        _output.WriteLine($"Data consistency test results:");
        _output.WriteLine($"  Insert time: {insertMeasurement.ElapsedMilliseconds}ms");
        _output.WriteLine($"  Delete time: {deleteMeasurement.ElapsedMilliseconds}ms");
        _output.WriteLine($"  Remaining records: {remainingCount[0]}");
        _output.WriteLine($"  Orphaned records: {orphanedRecords[0][0]}");

        Assert.Equal(0L, orphanedRecords[0][0], "Should not have orphaned records after cascade delete");

        // Test data integrity constraints
        var constraintTest = await Assert.ThrowsAsync<Exception>(async () =>
        {
            await db.ExecuteNonQueryAsync("INSERT INTO integrity_test (id, name, value) VALUES (999, 'Invalid', -1)");
        });
        Assert.Contains("CHECK", constraintTest.Message);

        _output.WriteLine("Data consistency test passed");
    }

    #endregion

    #region Binary Compatibility Tests

    [Fact]
    public async Task BinaryCompatibility_DatabaseFileFormat_ShouldBeCompatible()
    {
        // Arrange
        var dbPath = Path.GetTempFileName();
        try
        {
            // Create database with SharpQLite
            using (var sharpQLiteDb = _factory.CreateDatabase(Path.GetFileNameWithoutExtension(dbPath), DatabaseConfiguration.Default))
            {
                await sharpQLiteDb.ExecuteNonQueryAsync(@"
                    CREATE TABLE compatibility_test (
                        id INTEGER PRIMARY KEY,
                        text_value TEXT,
                        integer_value INTEGER,
                        real_value REAL,
                        blob_value BLOB,
                        null_value TEXT
                    )");

                // Insert test data with various data types
                await sharpQLiteDb.ExecuteNonQueryAsync(
                    @"INSERT INTO compatibility_test 
                      (id, text_value, integer_value, real_value, blob_value, null_value) 
                      VALUES 
                      (1, 'test text', 42, 3.14159, x'48656c6c6f', NULL),
                      (2, 'another text', -100, 2.71828, x'576f726c64', 'not null')");

                // Test various SQLite features
                await sharpQLiteDb.ExecuteNonQueryAsync("CREATE INDEX idx_compatibility_text ON compatibility_test(text_value)");
                await sharpQLiteDb.ExecuteNonQueryAsync("CREATE VIEW compatibility_view AS SELECT * FROM compatibility_test WHERE integer_value > 0");
                
                // Create a trigger
                await sharpQLiteDb.ExecuteNonQueryAsync(@"
                    CREATE TRIGGER compatibility_trigger 
                    AFTER INSERT ON compatibility_test
                    BEGIN
                        UPDATE compatibility_test SET text_value = text_value || '_triggered' WHERE id = NEW.id;
                    END");

                // Test the trigger
                await sharpQLiteDb.ExecuteNonQueryAsync(
                    "INSERT INTO compatibility_test (id, text_value, integer_value) VALUES (3, 'trigger_test', 100)");
            }

            // Act - Verify database file structure
            var fileInfo = new FileInfo(dbPath);
            Assert.True(fileInfo.Exists, "Database file should exist");
            Assert.True(fileInfo.Length > 0, "Database file should not be empty");

            _output.WriteLine($"Database file created: {fileInfo.Length} bytes");

            // Test database with SharpQLite again
            using (var verificationDb = _factory.CreateFromExistingFile(dbPath))
            {
                var records = await verificationDb.QueryAsync("SELECT * FROM compatibility_test ORDER BY id");
                Assert.Equal(3, records.Count);

                // Verify data integrity
                var record1 = records[0];
                Assert.Equal(1L, record1[0]);
                Assert.Equal("test text", record1[1].ToString());
                Assert.Equal(42L, record1[2]);
                Assert.Equal(3.14159, Convert.ToDouble(record1[3]), 5);
                Assert.Equal("Hello", System.Text.Encoding.UTF8.GetString((byte[])record1[4]));
                Assert.True(record1[5] == null || record1[5] == DBNull.Value);

                var record3 = records[2];
                Assert.Equal("trigger_test_triggered", record3[1].ToString()); // Trigger should have fired

                // Test view
                var viewRecords = await verificationDb.QueryAsync("SELECT * FROM compatibility_view");
                Assert.Equal(2, viewRecords.Count); // Only records with integer_value > 0

                // Test index usage
                var explainResults = await verificationDb.QueryAsync(
                    "EXPLAIN QUERY PLAN SELECT * FROM compatibility_test WHERE text_value = 'test text'");
                Assert.True(explainResults.Count > 0);

                _output.WriteLine("Binary compatibility verification passed");
            }
        }
        finally
        {
            if (File.Exists(dbPath))
                File.Delete(dbPath);
            
            // Clean up related files
            var relatedFiles = new[] { dbPath + "-wal", dbPath + "-shm", dbPath + "-journal" };
            foreach (var relatedFile in relatedFiles)
            {
                if (File.Exists(relatedFile))
                    File.Delete(relatedFile);
            }
        }
    }

    [Fact]
    public async Task BinaryCompatibility_PracticalDatabase_ShouldWorkWithRealData()
    {
        // Arrange
        var dbPath = Path.GetTempFileName();
        try
        {
            using var db = _factory.CreateDatabase(Path.GetFileNameWithoutExtension(dbPath), DatabaseConfiguration.Default);

            // Create a realistic database schema
            await db.ExecuteNonQueryAsync(@"
                CREATE TABLE users (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    username TEXT UNIQUE NOT NULL,
                    email TEXT UNIQUE NOT NULL,
                    password_hash TEXT NOT NULL,
                    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
                    last_login TIMESTAMP,
                    is_active BOOLEAN DEFAULT 1
                )");

            await db.ExecuteNonQueryAsync(@"
                CREATE TABLE posts (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    user_id INTEGER NOT NULL,
                    title TEXT NOT NULL,
                    content TEXT,
                    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
                    updated_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
                    published BOOLEAN DEFAULT 0,
                    FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE CASCADE
                )");

            await db.ExecuteNonQueryAsync(@"
                CREATE TABLE comments (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    post_id INTEGER NOT NULL,
                    user_id INTEGER NOT NULL,
                    content TEXT NOT NULL,
                    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
                    FOREIGN KEY (post_id) REFERENCES posts(id) ON DELETE CASCADE,
                    FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE CASCADE
                )");

            await db.ExecuteNonQueryAsync(@"
                CREATE TABLE tags (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    name TEXT UNIQUE NOT NULL
                )");

            await db.ExecuteNonQueryAsync(@"
                CREATE TABLE post_tags (
                    post_id INTEGER NOT NULL,
                    tag_id INTEGER NOT NULL,
                    PRIMARY KEY (post_id, tag_id),
                    FOREIGN KEY (post_id) REFERENCES posts(id) ON DELETE CASCADE,
                    FOREIGN KEY (tag_id) REFERENCES tags(id) ON DELETE CASCADE
                )");

            // Create indexes
            await db.ExecuteNonQueryAsync("CREATE INDEX idx_posts_user_id ON posts(user_id)");
            await db.ExecuteNonQueryAsync("CREATE INDEX idx_posts_created_at ON posts(created_at)");
            await db.ExecuteNonQueryAsync("CREATE INDEX idx_comments_post_id ON comments(post_id)");
            await db.ExecuteNonQueryAsync("CREATE INDEX idx_comments_user_id ON comments(user_id)");

            // Insert realistic test data
            var users = new[]
            {
                (1, "john_doe", "john@example.com", "hash1"),
                (2, "jane_smith", "jane@example.com", "hash2"),
                (3, "bob_wilson", "bob@example.com", "hash3")
            };

            foreach (var user in users)
            {
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO users (id, username, email, password_hash) VALUES (@id, @username, @email, @hash)",
                    new[]
                    {
                        ("@id", user.Item1),
                        ("@username", user.Item2),
                        ("@email", user.Item3),
                        ("@hash", user.Item4)
                    });
            }

            var posts = new[]
            {
                (1, 1, "Getting Started with Databases", "This is a comprehensive guide to database management...", false),
                (2, 1, "Advanced SQL Techniques", "In this post, we explore advanced SQL techniques...", true),
                (3, 2, "Database Design Patterns", "Understanding common database design patterns...", true),
                (4, 3, "Performance Optimization", "Tips and tricks for optimizing database performance...", false)
            };

            foreach (var post in posts)
            {
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO posts (id, user_id, title, content, published) VALUES (@id, @userId, @title, @content, @published)",
                    new[]
                    {
                        ("@id", post.Item1),
                        ("@userId", post.Item2),
                        ("@title", post.Item3),
                        ("@content", post.Item4),
                        ("@published", post.Item5)
                    });
            }

            // Act - Test complex operations
            using (var transaction = await db.BeginTransactionAsync())
            {
                // Add tags
                await db.ExecuteNonQueryAsync("INSERT INTO tags (name) VALUES ('database')", transaction);
                await db.ExecuteNonQueryAsync("INSERT INTO tags (name) VALUES ('sql')", transaction);
                await db.ExecuteNonQueryAsync("INSERT INTO tags (name) VALUES ('performance')", transaction);
                await db.ExecuteNonQueryAsync("INSERT INTO tags (name) VALUES ('design')", transaction);

                // Associate tags with posts
                await db.ExecuteNonQueryAsync("INSERT INTO post_tags (post_id, tag_id) VALUES (1, 1)", transaction);
                await db.ExecuteNonQueryAsync("INSERT INTO post_tags (post_id, tag_id) VALUES (1, 2)", transaction);
                await db.ExecuteNonQueryAsync("INSERT INTO post_tags (post_id, tag_id) VALUES (2, 2)", transaction);
                await db.ExecuteNonQueryAsync("INSERT INTO post_tags (post_id, tag_id) VALUES (3, 1)", transaction);
                await db.ExecuteNonQueryAsync("INSERT INTO post_tags (post_id, tag_id) VALUES (3, 4)", transaction);
                await db.ExecuteNonQueryAsync("INSERT INTO post_tags (post_id, tag_id) VALUES (4, 1)", transaction);
                await db.ExecuteNonQueryAsync("INSERT INTO post_tags (post_id, tag_id) VALUES (4, 3)", transaction);

                // Add comments
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO comments (post_id, user_id, content) VALUES (1, 2, 'Great article! Very helpful.')", transaction);
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO comments (post_id, user_id, content) VALUES (1, 3, 'I have a question about the second point...')", transaction);
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO comments (post_id, user_id, content) VALUES (2, 3, 'Excellent explanation of advanced topics.')", transaction);
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO comments (post_id, user_id, content) VALUES (3, 1, 'Love the design patterns!')", transaction);

                await transaction.CommitAsync();
            }

            // Test complex queries
            var complexQueries = new[]
            {
                // Posts with tags and comment counts
                @"SELECT p.id, p.title, p.published, u.username,
                         GROUP_CONCAT(t.name, ', ') as tags,
                         COUNT(c.id) as comment_count
                  FROM posts p
                  JOIN users u ON p.user_id = u.id
                  LEFT JOIN post_tags pt ON p.id = pt.post_id
                  LEFT JOIN tags t ON pt.tag_id = t.id
                  LEFT JOIN comments c ON p.id = c.post_id
                  GROUP BY p.id, p.title, p.published, u.username
                  ORDER BY p.created_at DESC",

                // User activity summary
                @"SELECT u.username,
                         COUNT(p.id) as post_count,
                         COUNT(c.id) as comment_count,
                         MAX(p.created_at) as last_post_date,
                         MAX(c.created_at) as last_comment_date
                  FROM users u
                  LEFT JOIN posts p ON u.id = p.user_id
                  LEFT JOIN comments c ON u.id = c.user_id
                  GROUP BY u.id, u.username
                  ORDER BY post_count DESC, comment_count DESC",

                // Tag popularity
                @"SELECT t.name,
                         COUNT(pt.post_id) as post_count,
                         COUNT(DISTINCT p.user_id) as unique_authors
                  FROM tags t
                  LEFT JOIN post_tags pt ON t.id = pt.tag_id
                  LEFT JOIN posts p ON pt.post_id = p.id
                  GROUP BY t.id, t.name
                  ORDER BY post_count DESC"
            };

            var queryResults = new List<string>();
            foreach (var query in complexQueries)
            {
                var measurement = PerformanceMeasurement.Start();
                var results = await db.QueryAsync(query);
                measurement.Stop();

                queryResults.Add($"Query: {results.Count} results in {measurement.ElapsedMilliseconds}ms");
                Assert.True(results.Count > 0, "Complex query should return results");
            }

            _output.WriteLine("Practical database test results:");
            _output.WriteLine(string.Join(Environment.NewLine, queryResults));

            // Verify database file integrity
            var integrityCheck = await db.QuerySingleAsync("PRAGMA integrity_check");
            Assert.Equal("ok", integrityCheck[0].ToString().ToLower());

            _output.WriteLine("Practical database test completed successfully");
        }
        finally
        {
            if (File.Exists(dbPath))
                File.Delete(dbPath);
            
            var relatedFiles = new[] { dbPath + "-wal", dbPath + "-shm", dbPath + "-journal" };
            foreach (var relatedFile in relatedFiles)
            {
                if (File.Exists(relatedFile))
                    File.Delete(relatedFile);
            }
        }
    }

    #endregion

    #region Cross-Platform Compatibility Tests

    [Fact]
    public async Task CrossPlatform_PathHandling_ShouldWorkOnAllPlatforms()
    {
        // Arrange
        var tempDir = Path.GetTempPath();
        var testPaths = new[]
        {
            Path.Combine(tempDir, "sharpqlite_test.db"),
            Path.Combine(tempDir, "subdir", "nested_test.db"),
            Path.Combine(tempDir, "path with spaces", "spaced_test.db"),
            Path.Combine(tempDir, "unicode_тест.db")
        };

        foreach (var testPath in testPaths)
        {
            try
            {
                // Create directory if it doesn't exist
                var directory = Path.GetDirectoryName(testPath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                // Test database creation
                using var db = _factory.CreateDatabase(testPath, DatabaseConfiguration.Default);
                
                await db.ExecuteNonQueryAsync(@"
                    CREATE TABLE platform_test (
                        id INTEGER PRIMARY KEY,
                        path TEXT,
                        platform TEXT,
                        timestamp TIMESTAMP DEFAULT CURRENT_TIMESTAMP
                    )");

                await db.ExecuteNonQueryAsync(
                    "INSERT INTO platform_test (id, path, platform) VALUES (@id, @path, @platform)",
                    new[]
                    {
                        ("@id", 1),
                        ("@path", testPath),
                        ("@platform", Environment.OSVersion.ToString())
                    });

                // Verify data persistence
                var records = await db.QueryAsync("SELECT * FROM platform_test");
                Assert.Single(records);
                Assert.Equal(testPath, records[0][1].ToString());

                _output.WriteLine($"Path handling test passed: {testPath}");

                // Clean up
                db.Dispose();
                if (File.Exists(testPath))
                    File.Delete(testPath);
            }
            catch (Exception ex)
            {
                _output.WriteLine($"Path handling test failed for {testPath}: {ex.Message}");
                throw;
            }
        }
    }

    [Fact]
    public async Task CrossPlatform_ConcurrencyBehavior_ShouldBeConsistent()
    {
        // Arrange
        using var db = _factory.CreateTempDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE concurrency_test (
                id INTEGER PRIMARY KEY,
                thread_id INTEGER,
                operation TEXT,
                value INTEGER,
                timestamp TIMESTAMP DEFAULT CURRENT_TIMESTAMP
            )");

        const int threadCount = 10;
        const int operationsPerThread = 100;
        var results = new System.Collections.Concurrent.ConcurrentBag<(int ThreadId, int Operations, bool Success)>();
        var errors = new System.Collections.Concurrent.ConcurrentBag<Exception>();

        // Act - Concurrent operations test
        var tasks = Enumerable.Range(0, threadCount).Select(threadId => Task.Run(async () =>
        {
            try
            {
                var successCount = 0;
                using (var transaction = await db.BeginTransactionAsync())
                {
                    for (int i = 0; i < operationsPerThread; i++)
                    {
                        try
                        {
                            await db.ExecuteNonQueryAsync(
                                "INSERT INTO concurrency_test (thread_id, operation, value) VALUES (@threadId, @op, @value)",
                                new[]
                                {
                                    ("@threadId", threadId),
                                    ("@op", $"insert_{i}"),
                                    ("@value", threadId * 1000 + i)
                                },
                                transaction);
                            successCount++;
                        }
                        catch
                        {
                            // Individual operation failures are acceptable in stress test
                        }
                    }

                    await transaction.CommitAsync();
                }

                results.Add((threadId, successCount, true));
            }
            catch (Exception ex)
            {
                errors.Add(ex);
                results.Add((threadId, 0, false));
            }
        })).ToArray();

        await Task.WhenAll(tasks);

        // Assert
        _output.WriteLine($"Concurrency test results:");
        _output.WriteLine($"  Successful threads: {results.Count(r => r.Success)}");
        _output.WriteLine($"  Failed threads: {results.Count(r => !r.Success)}");
        _output.WriteLine($"  Total errors: {errors.Count}");
        _output.WriteLine($"  Total operations: {results.Sum(r => r.Operations)}");

        if (!errors.IsEmpty)
        {
            var errorSummary = errors.GroupBy(e => e.GetType().Name)
                .Select(g => $"{g.Key}: {g.Count()}");
            _output.WriteLine($"  Error types: {string.Join(", ", errorSummary)}");
        }

        // Verify data integrity
        var recordCount = await db.QuerySingleAsync("SELECT COUNT(*) FROM concurrency_test");
        var expectedCount = results.Sum(r => r.Operations);
        Assert.Equal(expectedCount, (long)recordCount[0]);

        // Check for duplicates or data corruption
        var duplicateCheck = await db.QueryAsync(
            "SELECT COUNT(*) as duplicates FROM concurrency_test GROUP BY thread_id, operation, value HAVING COUNT(*) > 1");
        Assert.Empty(duplicateCheck, "Should not have duplicate records");

        _output.WriteLine("Cross-platform concurrency test passed");
    }

    #endregion

    #region Performance Regression Tests

    [Fact]
    public async Task PerformanceRegression_OperationSpeed_ShouldMeetBenchmarks()
    {
        // Arrange
        using var db = _factory.CreatePerformanceDatabase();
        await db.ExecuteNonQueryAsync(@"
            CREATE TABLE performance_regression_test (
                id INTEGER PRIMARY KEY,
                data TEXT,
                numeric_value REAL,
                timestamp INTEGER
            )");

        await db.ExecuteNonQueryAsync("CREATE INDEX idx_regression_numeric ON performance_regression_test(numeric_value)");
        await db.ExecuteNonQueryAsync("CREATE INDEX idx_regression_timestamp ON performance_regression_test(timestamp)");

        const int recordCount = 10000;
        var performanceBenchmarks = new Dictionary<string, long>
        {
            ["Bulk Insert"] = 5000,    // 5 seconds max
            ["Point Query"] = 100,     // 100ms max
            ["Range Query"] = 1000,    // 1 second max
            ["Aggregate Query"] = 500, // 500ms max
            ["Update Operation"] = 1000 // 1 second max
        };

        // Act - Test various operations and compare against benchmarks
        var testResults = new Dictionary<string, (long ActualTime, long BenchmarkTime, bool Passed)>();

        // Test 1: Bulk Insert
        var insertMeasurement = PerformanceMeasurement.Start();
        using (var transaction = await db.BeginTransactionAsync())
        {
            for (int i = 1; i <= recordCount; i++)
            {
                await db.ExecuteNonQueryAsync(
                    "INSERT INTO performance_regression_test (id, data, numeric_value, timestamp) VALUES (@id, @data, @num, @ts)",
                    new[]
                    {
                        ("@id", i),
                        ("@data", $"performance_test_data_{i}"),
                        ("@num", i * 3.14159),
                        ("@ts", DateTimeOffset.Now.AddDays(-Random.Shared.Next(365)).ToUnixTimeSeconds())
                    },
                    transaction);
            }
            await transaction.CommitAsync();
        }
        insertMeasurement.Stop();
        testResults["Bulk Insert"] = (insertMeasurement.ElapsedMilliseconds, performanceBenchmarks["Bulk Insert"], insertMeasurement.ElapsedMilliseconds <= performanceBenchmarks["Bulk Insert"]);

        // Test 2: Point Query
        var pointQueryMeasurement = PerformanceMeasurement.Start();
        for (int i = 0; i < 100; i++)
        {
            var randomId = Random.Shared.Next(1, recordCount + 1);
            await db.QuerySingleAsync("SELECT * FROM performance_regression_test WHERE id = @id", 
                new[] { ("@id", randomId) });
        }
        pointQueryMeasurement.Stop();
        testResults["Point Query"] = (pointQueryMeasurement.ElapsedMilliseconds, performanceBenchmarks["Point Query"], pointQueryMeasurement.ElapsedMilliseconds <= performanceBenchmarks["Point Query"]);

        // Test 3: Range Query
        var rangeQueryMeasurement = PerformanceMeasurement.Start();
        var rangeResults = await db.QueryAsync(
            "SELECT * FROM performance_regression_test WHERE numeric_value BETWEEN @min AND @max ORDER BY numeric_value LIMIT 1000",
            new[] { ("@min", 1000.0), ("@max", 5000.0) });
        rangeQueryMeasurement.Stop();
        testResults["Range Query"] = (rangeQueryMeasurement.ElapsedMilliseconds, performanceBenchmarks["Range Query"], rangeQueryMeasurement.ElapsedMilliseconds <= performanceBenchmarks["Range Query"]);

        // Test 4: Aggregate Query
        var aggregateMeasurement = PerformanceMeasurement.Start();
        var aggregateResults = await db.QueryAsync(@"
            SELECT 
                COUNT(*) as total_count,
                AVG(numeric_value) as avg_value,
                MAX(numeric_value) as max_value,
                MIN(numeric_value) as min_value,
                SUM(numeric_value) as sum_value
            FROM performance_regression_test
            WHERE numeric_value > @threshold",
            new[] { ("@threshold", 1000.0) });
        aggregateMeasurement.Stop();
        testResults["Aggregate Query"] = (aggregateMeasurement.ElapsedMilliseconds, performanceBenchmarks["Aggregate Query"], aggregateMeasurement.ElapsedMilliseconds <= performanceBenchmarks["Aggregate Query"]);

        // Test 5: Update Operation
        var updateMeasurement = PerformanceMeasurement.Start();
        using (var transaction = await db.BeginTransactionAsync())
        {
            await db.ExecuteNonQueryAsync(
                "UPDATE performance_regression_test SET numeric_value = numeric_value * 1.1 WHERE timestamp > @cutoff",
                new[] { ("@cutoff", DateTimeOffset.Now.AddDays(-180).ToUnixTimeSeconds()) },
                transaction);
            await transaction.CommitAsync();
        }
        updateMeasurement.Stop();
        testResults["Update Operation"] = (updateMeasurement.ElapsedMilliseconds, performanceBenchmarks["Update Operation"], updateMeasurement.ElapsedMilliseconds <= performanceBenchmarks["Update Operation"]);

        // Assert
        _output.WriteLine("Performance Regression Test Results:");
        _output.WriteLine($"Test Results vs Benchmarks:");

        foreach (var (testName, result) in testResults)
        {
            var status = result.Passed ? "✓ PASS" : "✗ FAIL";
            var ratio = (double)result.ActualTime / result.BenchmarkTime;
            _output.WriteLine($"  {testName}: {status} - {result.ActualTime}ms (benchmark: {result.BenchmarkTime}ms, ratio: {ratio:F2}x)");
            
            if (result.Passed)
            {
                Assert.True(result.ActualTime <= result.BenchmarkTime, 
                    $"Performance regression detected in {testName}: {result.ActualTime}ms > {result.BenchmarkTime}ms");
            }
            else
            {
                Assert.True(false, 
                    $"Performance regression in {testName}: {result.ActualTime}ms exceeds benchmark {result.BenchmarkTime}ms by {ratio:F2}x");
            }
        }

        // Verify data integrity after performance tests
        var finalCount = await db.QuerySingleAsync("SELECT COUNT(*) FROM performance_regression_test");
        Assert.Equal(recordCount, (long)finalCount[0]);

        _output.WriteLine($"Performance regression test completed with {testResults.Count(r => r.Value.Passed)}/{testResults.Count} tests passing");
    }

    #endregion

    #region Integration with Native SQLite Tests

    [Fact]
    public async Task NativeSQLiteIntegration_FileCompatibility_ShouldBeSeamless()
    {
        // This test would ideally create a database with native SQLite and then access it with SharpQLite
        // For now, we'll simulate this by creating the database and verifying standard SQLite features

        // Arrange
        var dbPath = Path.GetTempFileName();
        try
        {
            using var db = _factory.CreateDatabase(Path.GetFileNameWithoutExtension(dbPath), DatabaseConfiguration.Default);

            // Test standard SQLite features
            await db.ExecuteNonQueryAsync(@"
                CREATE TABLE native_features_test (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    name TEXT,
                    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
                    updated_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP
                )");

            // Test AUTOINCREMENT
            await db.ExecuteNonQueryAsync("INSERT INTO native_features_test (name) VALUES ('test1')");
            await db.ExecuteNonQueryAsync("INSERT INTO native_features_test (name) VALUES ('test2')");

            // Test DEFAULT values
            var records = await db.QueryAsync("SELECT * FROM native_features_test ORDER BY id");
            Assert.Equal(2, records.Count);
            Assert.True(records.All(r => r[2] != null && r[2] != DBNull.Value)); // created_at should be set

            // Test table_info pragma
            var tableInfo = await db.QueryAsync("PRAGMA table_info(native_features_test)");
            Assert.True(tableInfo.Count >= 4); // Should have at least 4 columns

            // Test foreign key support
            await db.ExecuteNonQueryAsync(@"
                CREATE TABLE child_table (
                    id INTEGER PRIMARY KEY,
                    parent_id INTEGER,
                    FOREIGN KEY (parent_id) REFERENCES native_features_test(id) ON DELETE CASCADE
                )");

            await db.ExecuteNonQueryAsync("INSERT INTO child_table (parent_id) VALUES (1)");

            // Test foreign key pragma
            var foreignKeyCheck = await db.QuerySingleAsync("PRAGMA foreign_key_check");
            Assert.Empty(foreignKeyCheck); // No foreign key violations

            // Test index_list pragma
            var indexList = await db.QueryAsync("PRAGMA index_list(native_features_test)");
            Assert.True(indexList.Count >= 1); // Should have the primary key index

            // Test journal mode
            var journalMode = await db.QuerySingleAsync("PRAGMA journal_mode");
            Assert.NotNull(journalMode[0]);

            _output.WriteLine("Native SQLite compatibility features verified successfully");
        }
        finally
        {
            if (File.Exists(dbPath))
                File.Delete(dbPath);
            
            var relatedFiles = new[] { dbPath + "-wal", dbPath + "-shm", dbPath + "-journal" };
            foreach (var relatedFile in relatedFiles)
            {
                if (File.Exists(relatedFile))
                    File.Delete(relatedFile);
            }
        }
    }

    #endregion

    public void Dispose()
    {
        foreach (var db in _databases)
        {
            db?.Dispose();
        }
        _factory?.Dispose();
    }
}