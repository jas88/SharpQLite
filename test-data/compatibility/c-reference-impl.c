/*
 * Reference implementation in C for compatibility testing
 * This file provides the expected behavior for SQLite operations
 * that should be matched by the C# implementation
 */

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sqlite3.h>

// Test structure for compatibility validation
typedef struct {
    int success;
    int error_code;
    char* error_message;
    void* result_data;
    int result_size;
} test_result_t;

// Initialize a test result
test_result_t* init_test_result() {
    test_result_t* result = malloc(sizeof(test_result_t));
    if (result) {
        memset(result, 0, sizeof(test_result_t));
    }
    return result;
}

// Free test result
void free_test_result(test_result_t* result) {
    if (result) {
        if (result->error_message) {
            free(result->error_message);
        }
        if (result->result_data) {
            free(result->result_data);
        }
        free(result);
    }
}

// Execute SQL and capture result
test_result_t* execute_sql(sqlite3* db, const char* sql) {
    test_result_t* result = init_test_result();
    if (!result) {
        return NULL;
    }

    char* error_msg = NULL;
    int rc = sqlite3_exec(db, sql, NULL, NULL, &error_msg);

    result->success = (rc == SQLITE_OK);
    result->error_code = rc;

    if (error_msg) {
        result->error_message = strdup(error_msg);
        sqlite3_free(error_msg);
    }

    return result;
}

// Test basic operations
int test_basic_operations() {
    sqlite3* db;
    int rc;
    test_result_t* result;

    printf("Testing basic SQLite operations...\n");

    // Open database
    rc = sqlite3_open(":memory:", &db);
    if (rc != SQLITE_OK) {
        printf("Cannot open database: %s\n", sqlite3_errmsg(db));
        sqlite3_close(db);
        return 0;
    }

    // Create table
    result = execute_sql(db,
        "CREATE TABLE test ("
        "id INTEGER PRIMARY KEY,"
        "name TEXT NOT NULL,"
        "value REAL"
        ");");

    if (!result->success) {
        printf("CREATE TABLE failed: %s\n", result->error_message);
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }
    free_test_result(result);

    // Insert data
    result = execute_sql(db,
        "INSERT INTO test (name, value) VALUES "
        "('test1', 1.23),"
        "('test2', 4.56),"
        "('test3', 7.89);");

    if (!result->success) {
        printf("INSERT failed: %s\n", result->error_message);
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }
    free_test_result(result);

    // Query data
    sqlite3_stmt* stmt;
    rc = sqlite3_prepare_v2(db, "SELECT COUNT(*) FROM test", -1, &stmt, NULL);
    if (rc != SQLITE_OK) {
        printf("PREPARE failed: %s\n", sqlite3_errmsg(db));
        sqlite3_close(db);
        return 0;
    }

    rc = sqlite3_step(stmt);
    if (rc == SQLITE_ROW) {
        int count = sqlite3_column_int(stmt, 0);
        printf("Found %d rows in test table\n", count);

        if (count != 3) {
            printf("Expected 3 rows, found %d\n", count);
            sqlite3_finalize(stmt);
            sqlite3_close(db);
            return 0;
        }
    }

    sqlite3_finalize(stmt);
    sqlite3_close(db);

    printf("Basic operations test: PASSED\n");
    return 1;
}

// Test data types
int test_data_types() {
    sqlite3* db;
    int rc;
    test_result_t* result;

    printf("Testing data types...\n");

    rc = sqlite3_open(":memory:", &db);
    if (rc != SQLITE_OK) {
        printf("Cannot open database: %s\n", sqlite3_errmsg(db));
        sqlite3_close(db);
        return 0;
    }

    // Create table with various data types
    result = execute_sql(db,
        "CREATE TABLE types ("
        "id INTEGER PRIMARY KEY,"
        "text_val TEXT,"
        "int_val INTEGER,"
        "real_val REAL,"
        "blob_val BLOB,"
        "null_val TEXT"
        ");");

    if (!result->success) {
        printf("CREATE TABLE failed: %s\n", result->error_message);
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }
    free_test_result(result);

    // Insert various data types
    const unsigned char blob_data[] = {0x48, 0x65, 0x6c, 0x6c, 0x6f}; // "Hello"
    sqlite3_stmt* stmt;
    rc = sqlite3_prepare_v2(db,
        "INSERT INTO types (text_val, int_val, real_val, blob_val, null_val) "
        "VALUES (?, ?, ?, ?, ?)", -1, &stmt, NULL);

    if (rc != SQLITE_OK) {
        printf("PREPARE failed: %s\n", sqlite3_errmsg(db));
        sqlite3_close(db);
        return 0;
    }

    // Bind values
    sqlite3_bind_text(stmt, 1, "Hello World", -1, SQLITE_STATIC);
    sqlite3_bind_int(stmt, 2, 42);
    sqlite3_bind_double(stmt, 3, 3.14159);
    sqlite3_bind_blob(stmt, 4, blob_data, sizeof(blob_data), SQLITE_STATIC);
    sqlite3_bind_null(stmt, 5);

    rc = sqlite3_step(stmt);
    if (rc != SQLITE_DONE) {
        printf("INSERT failed: %s\n", sqlite3_errmsg(db));
        sqlite3_finalize(stmt);
        sqlite3_close(db);
        return 0;
    }

    sqlite3_finalize(stmt);
    sqlite3_close(db);

    printf("Data types test: PASSED\n");
    return 1;
}

// Test transactions
int test_transactions() {
    sqlite3* db;
    int rc;
    test_result_t* result;

    printf("Testing transactions...\n");

    rc = sqlite3_open(":memory:", &db);
    if (rc != SQLITE_OK) {
        printf("Cannot open database: %s\n", sqlite3_errmsg(db));
        sqlite3_close(db);
        return 0;
    }

    // Enable foreign keys
    result = execute_sql(db, "PRAGMA foreign_keys = ON");
    free_test_result(result);

    // Create tables
    result = execute_sql(db,
        "CREATE TABLE parent (id INTEGER PRIMARY KEY, name TEXT);"
        "CREATE TABLE child (id INTEGER PRIMARY KEY, parent_id INTEGER, "
        "FOREIGN KEY(parent_id) REFERENCES parent(id));");

    if (!result->success) {
        printf("CREATE TABLE failed: %s\n", result->error_message);
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }
    free_test_result(result);

    // Start transaction
    result = execute_sql(db, "BEGIN TRANSACTION");
    if (!result->success) {
        printf("BEGIN TRANSACTION failed: %s\n", result->error_message);
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }
    free_test_result(result);

    // Insert parent
    result = execute_sql(db, "INSERT INTO parent (name) VALUES ('test parent')");
    if (!result->success) {
        printf("INSERT parent failed: %s\n", result->error_message);
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }
    free_test_result(result);

    // Insert child (should succeed)
    result = execute_sql(db, "INSERT INTO child (parent_id) VALUES (1)");
    if (!result->success) {
        printf("INSERT child failed: %s\n", result->error_message);
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }
    free_test_result(result);

    // Commit transaction
    result = execute_sql(db, "COMMIT");
    if (!result->success) {
        printf("COMMIT failed: %s\n", result->error_message);
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }
    free_test_result(result);

    // Test rollback
    result = execute_sql(db, "BEGIN TRANSACTION");
    free_test_result(result);

    // Try to insert invalid child (should fail)
    result = execute_sql(db, "INSERT INTO child (parent_id) VALUES (999)");
    if (result->success) {
        printf("Expected INSERT to fail but it succeeded\n");
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }
    free_test_result(result);

    // Rollback
    result = execute_sql(db, "ROLLBACK");
    if (!result->success) {
        printf("ROLLBACK failed: %s\n", result->error_message);
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }
    free_test_result(result);

    sqlite3_close(db);

    printf("Transactions test: PASSED\n");
    return 1;
}

// Test error conditions
int test_error_conditions() {
    sqlite3* db;
    int rc;
    test_result_t* result;

    printf("Testing error conditions...\n");

    rc = sqlite3_open(":memory:", &db);
    if (rc != SQLITE_OK) {
        printf("Cannot open database: %s\n", sqlite3_errmsg(db));
        sqlite3_close(db);
        return 0;
    }

    // Test invalid SQL
    result = execute_sql(db, "INVALID SQL STATEMENT");
    if (result->success) {
        printf("Expected INVALID SQL to fail but it succeeded\n");
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }

    if (result->error_code != SQLITE_ERROR) {
        printf("Expected error code %d, got %d\n", SQLITE_ERROR, result->error_code);
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }

    printf("Invalid SQL error: %s (code: %d)\n",
           result->error_message ? result->error_message : "no message",
           result->error_code);

    free_test_result(result);

    // Test constraint violation
    result = execute_sql(db,
        "CREATE TABLE constraint_test (id INTEGER PRIMARY KEY, value TEXT UNIQUE);"
        "INSERT INTO constraint_test (value) VALUES ('unique_value');");

    if (!result->success) {
        printf("Setup failed: %s\n", result->error_message);
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }
    free_test_result(result);

    // Try to insert duplicate
    result = execute_sql(db, "INSERT INTO constraint_test (value) VALUES ('unique_value')");
    if (result->success) {
        printf("Expected constraint violation to fail but it succeeded\n");
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }

    if (result->error_code != SQLITE_CONSTRAINT) {
        printf("Expected constraint error code %d, got %d\n", SQLITE_CONSTRAINT, result->error_code);
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }

    printf("Constraint violation error: %s (code: %d)\n",
           result->error_message ? result->error_message : "no message",
           result->error_code);

    free_test_result(result);
    sqlite3_close(db);

    printf("Error conditions test: PASSED\n");
    return 1;
}

// Test PRAGMA settings
int test_pragmas() {
    sqlite3* db;
    int rc;
    test_result_t* result;

    printf("Testing PRAGMA settings...\n");

    rc = sqlite3_open(":memory:", &db);
    if (rc != SQLITE_OK) {
        printf("Cannot open database: %s\n", sqlite3_errmsg(db));
        sqlite3_close(db);
        return 0;
    }

    // Test foreign_keys pragma
    result = execute_sql(db, "PRAGMA foreign_keys = ON");
    if (!result->success) {
        printf("PRAGMA foreign_keys failed: %s\n", result->error_message);
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }
    free_test_result(result);

    // Test journal_mode pragma
    result = execute_sql(db, "PRAGMA journal_mode = WAL");
    if (!result->success) {
        printf("PRAGMA journal_mode failed: %s\n", result->error_message);
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }
    free_test_result(result);

    // Test synchronous pragma
    result = execute_sql(db, "PRAGMA synchronous = NORMAL");
    if (!result->success) {
        printf("PRAGMA synchronous failed: %s\n", result->error_message);
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }
    free_test_result(result);

    // Test cache_size pragma
    result = execute_sql(db, "PRAGMA cache_size = 2000");
    if (!result->success) {
        printf("PRAGMA cache_size failed: %s\n", result->error_message);
        free_test_result(result);
        sqlite3_close(db);
        return 0;
    }
    free_test_result(result);

    sqlite3_close(db);

    printf("PRAGMA settings test: PASSED\n");
    return 1;
}

// Main test runner
int main() {
    printf("SQLite C Reference Implementation Compatibility Tests\n");
    printf("===================================================\n\n");

    int passed = 0;
    int total = 5;

    if (test_basic_operations()) passed++;
    if (test_data_types()) passed++;
    if (test_transactions()) passed++;
    if (test_error_conditions()) passed++;
    if (test_pragmas()) passed++;

    printf("\n===================================================\n");
    printf("Test Results: %d/%d tests passed\n", passed, total);

    if (passed == total) {
        printf("All tests PASSED!\n");
        return 0;
    } else {
        printf("Some tests FAILED!\n");
        return 1;
    }
}