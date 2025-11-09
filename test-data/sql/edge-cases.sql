-- Edge cases and boundary conditions for SQLite testing
-- Used to ensure comprehensive compatibility testing

-- Test NULL handling
CREATE TABLE null_tests (
    id INTEGER PRIMARY KEY,
    null_text TEXT,
    empty_text TEXT,
    null_int INTEGER,
    null_real REAL,
    null_blob BLOB
);

INSERT INTO null_tests VALUES
    (1, NULL, '', NULL, NULL, NULL),
    (2, '', NULL, 0, 0.0, x''),
    (3, 'not null', 'not empty', 42, 3.14, x'48656c6c6f'),
    (4, NULL, NULL, NULL, NULL, NULL);

-- Test NULL comparisons
SELECT * FROM null_tests WHERE null_text IS NULL;
SELECT * FROM null_tests WHERE null_text IS NOT NULL;
SELECT * FROM null_tests WHERE empty_text = '';
SELECT * FROM null_tests WHERE null_int IS NULL;
SELECT * FROM null_tests WHERE null_int = 0;

-- Test string edge cases
CREATE TABLE string_tests (
    id INTEGER PRIMARY KEY,
    normal_string TEXT,
    empty_string TEXT,
    long_string TEXT,
    unicode_string TEXT,
    special_chars TEXT
);

INSERT INTO string_tests VALUES
    (1, 'Normal string', '', 'This is a normal length string', 'Normal ASCII: Hello World', 'Normal: abc123'),
    (2, '', 'Empty string', '', 'Unicode: 中文 русский العربية', 'Special: !@#$%^&*()'),
    (3, NULL, '', '', 'Mixed: Hello 世界 🌟', 'Quotes: "single" and ''double'''),
    (4, 'Very long string that exceeds normal buffer sizes and tests how the implementation handles large text values without causing overflow or truncation issues', '', '', 'Emoji: 😀😎🚀💻📚', 'Newlines:\nLine1\nLine2\nLine3');

-- Test numeric edge cases
CREATE TABLE numeric_tests (
    id INTEGER PRIMARY KEY,
    min_int INTEGER,
    max_int INTEGER,
    zero_int INTEGER,
    negative_int INTEGER,
    min_real REAL,
    max_real REAL,
    inf_real REAL,
    nan_real REAL,
    very_small_real REAL,
    very_large_real REAL
);

INSERT INTO numeric_tests VALUES
    (1, -2147483648, 2147483647, 0, -42, -1.79e+308, 1.79e+308, NULL, NULL, 1e-10, 1e+20),
    (2, NULL, NULL, NULL, NULL, NULL, NULL, 1e+308, 0.0/0.0, 1e-100, 1e+100),
    (3, 0, 0, 0, 0, 0.0, 0.0, NULL, NULL, 0.0, 0.0);

-- Test date/time edge cases
CREATE TABLE datetime_tests (
    id INTEGER PRIMARY KEY,
    min_date DATE,
    max_date DATE,
    null_date DATE,
    invalid_date TEXT,
    timestamp_with_time TEXT,
    timestamp_without_time TEXT
);

INSERT INTO datetime_tests VALUES
    (1, '0001-01-01', '9999-12-31', NULL, 'invalid-date', '2023-12-31 23:59:59', '2023-12-31'),
    (2, '1970-01-01', '2038-01-19', '', '', '', ''),
    (3, NULL, NULL, NULL, 'not-a-date', 'current_timestamp', 'date');

-- Test BLOB edge cases
CREATE TABLE blob_tests (
    id INTEGER PRIMARY KEY,
    empty_blob BLOB,
    small_blob BLOB,
    large_blob BLOB,
    null_blob BLOB,
    binary_data BLOB
);

INSERT INTO blob_tests VALUES
    (1, x'', x'48656c6c6f', x'48656c6c6f20576f726c6421', NULL, x'00fffe7f8081'),
    (2, NULL, NULL, NULL, NULL, x'ffffffffffffffff'),
    (3, x'00', x'ff', x'8081feff', x'', x'0000000000000000');

-- Test transaction edge cases
BEGIN TRANSACTION;
CREATE TABLE transaction_test (
    id INTEGER PRIMARY KEY,
    value TEXT
);

INSERT INTO transaction_test (value) VALUES ('before_savepoint');
SAVEPOINT sp1;
INSERT INTO transaction_test (value) VALUES ('after_savepoint');
SAVEPOINT sp2;
INSERT INTO transaction_test (value) VALUES ('before_rollback');
ROLLBACK TO sp2;
INSERT INTO transaction_test (value) VALUES ('after_rollback');
COMMIT;

SELECT * FROM transaction_test;

-- Test constraint violations
CREATE TABLE constraint_tests (
    id INTEGER PRIMARY KEY,
    unique_value TEXT UNIQUE,
    not_null_value TEXT NOT NULL,
    check_value INTEGER CHECK (check_value > 0),
    default_value TEXT DEFAULT 'default'
);

INSERT INTO constraint_tests (unique_value, not_null_value, check_value)
VALUES ('unique1', 'not null', 10);

-- Test duplicate unique constraint (should fail)
-- INSERT INTO constraint_tests (unique_value, not_null_value, check_value)
-- VALUES ('unique1', 'different', 20);

-- Test NOT NULL constraint (should fail)
-- INSERT INTO constraint_tests (unique_value, not_null_value, check_value)
-- VALUES ('unique2', NULL, 30);

-- Test CHECK constraint (should fail)
-- INSERT INTO constraint_tests (unique_value, not_null_value, check_value)
-- VALUES ('unique3', 'not null', -5);

-- Test default value
INSERT INTO constraint_tests (unique_value, not_null_value)
VALUES ('unique4', 'not null');

SELECT * FROM constraint_tests;

-- Test large query operations
CREATE TABLE large_test (
    id INTEGER PRIMARY KEY,
    data TEXT,
    value REAL
);

-- Insert many rows for performance testing
INSERT INTO large_test (data, value)
SELECT 'data_' || (rowid), random() / 1000000.0
FROM generate_series(1, 1000);

-- Test complex joins
SELECT
    a.id,
    a.data,
    b.data as joined_data,
    COUNT(*) as count
FROM large_test a
JOIN large_test b ON a.id != b.id
WHERE a.value > 0.5
GROUP BY a.id, a.data, b.data
HAVING COUNT(*) > 10
ORDER BY count DESC
LIMIT 100;

-- Test recursive CTE (Common Table Expression)
CREATE TABLE recursive_test (
    id INTEGER PRIMARY KEY,
    parent_id INTEGER,
    name TEXT,
    FOREIGN KEY (parent_id) REFERENCES recursive_test(id)
);

INSERT INTO recursive_test (id, parent_id, name) VALUES
    (1, NULL, 'Root'),
    (2, 1, 'Child 1'),
    (3, 1, 'Child 2'),
    (4, 2, 'Grandchild 1'),
    (5, 2, 'Grandchild 2'),
    (6, 3, 'Grandchild 3');

WITH RECURSIVE tree(id, parent_id, name, depth) AS (
    SELECT id, parent_id, name, 0 FROM recursive_test WHERE parent_id IS NULL
    UNION ALL
    SELECT r.id, r.parent_id, r.name, t.depth + 1
    FROM recursive_test r
    JOIN tree t ON r.parent_id = t.id
)
SELECT * FROM tree ORDER BY depth, id;

-- Test window functions
CREATE TABLE window_test (
    id INTEGER PRIMARY KEY,
    category TEXT,
    value REAL
);

INSERT INTO window_test (category, value) VALUES
    ('A', 10), ('A', 20), ('A', 30),
    ('B', 5), ('B', 15), ('B', 25),
    ('C', 100), ('C', 200), ('C', 300);

SELECT
    id,
    category,
    value,
    ROW_NUMBER() OVER (PARTITION BY category ORDER BY value) as row_num,
    RANK() OVER (PARTITION BY category ORDER BY value) as rank,
    LAG(value) OVER (PARTITION BY category ORDER BY value) as prev_value,
    SUM(value) OVER (PARTITION BY category ORDER BY value ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) as running_sum
FROM window_test
ORDER BY category, value;

-- Test JSON functions (if supported)
CREATE TABLE json_test (
    id INTEGER PRIMARY KEY,
    json_data TEXT
);

INSERT INTO json_test (json_data) VALUES
    ('{"name": "John", "age": 30, "city": "New York"}'),
    ('{"name": "Jane", "age": 25, "city": "Los Angeles"}'),
    ('{"items": [1, 2, 3, 4, 5], "nested": {"key": "value"}}');

-- Test error conditions with invalid SQL
-- These should be caught and tested for proper error handling

-- Test memory pressure with large operations
CREATE TEMPORARY TABLE temp_large AS
SELECT
    rowid as id,
    random() as rand_val,
    randomblob(1024) as blob_data,
    hex(randomblob(256)) as hex_data,
    printf('text_%d', rowid) as text_data
FROM generate_series(1, 10000);

SELECT COUNT(*) FROM temp_large;

-- Cleanup
DROP TABLE IF EXISTS temp_large;

-- Final validation queries
SELECT
    'null_tests' as table_name, COUNT(*) as row_count FROM null_tests
UNION ALL
SELECT
    'string_tests' as table_name, COUNT(*) as row_count FROM string_tests
UNION ALL
SELECT
    'numeric_tests' as table_name, COUNT(*) as row_count FROM numeric_tests
UNION ALL
SELECT
    'datetime_tests' as table_name, COUNT(*) as row_count FROM datetime_tests
UNION ALL
SELECT
    'blob_tests' as table_name, COUNT(*) as row_count FROM blob_tests
UNION ALL
SELECT
    'constraint_tests' as table_name, COUNT(*) as row_count FROM constraint_tests
UNION ALL
SELECT
    'transaction_test' as table_name, COUNT(*) as row_count FROM transaction_test
UNION ALL
SELECT
    'large_test' as table_name, COUNT(*) as row_count FROM large_test
UNION ALL
SELECT
    'recursive_test' as table_name, COUNT(*) as row_count FROM recursive_test
UNION ALL
SELECT
    'window_test' as table_name, COUNT(*) as row_count FROM window_test
UNION ALL
SELECT
    'json_test' as table_name, COUNT(*) as row_count FROM json_test;