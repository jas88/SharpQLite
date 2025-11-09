using System;
using System.Collections.Generic;
using System.Globalization;
using SharpQLite.Parser;

namespace SharpQLite.TypeSystem
{
    /// <summary>
    /// SQLite's dynamic type system with type affinity and conversion rules.
    /// Implements SQLite's flexible typing system while maintaining type safety where possible.
    /// </summary>
    public static class SqlTypeSystem
    {
        /// <summary>
        /// Determines the type affinity for a given type declaration
        /// </summary>
        /// <param name="typeDeclaration">The type declaration from CREATE TABLE</param>
        /// <returns>The type affinity</returns>
        public static TypeAffinity GetTypeAffinity(string typeDeclaration)
        {
            if (string.IsNullOrEmpty(typeDeclaration))
                return TypeAffinity.None;

            var normalized = typeDeclaration.ToUpperInvariant().Trim();

            // Check for BLOB affinity
            if (normalized.Contains("BLOB") || normalized.Contains("BINARY") || 
                normalized.Contains("VARBINARY") || normalized.Contains("IMAGE"))
            {
                return TypeAffinity.Blob;
            }

            // Check for TEXT affinity
            if (normalized.Contains("TEXT") || normalized.Contains("CHAR") || 
                normalized.Contains("CLOB") || normalized.Contains("STRING") ||
                normalized.Contains("VARCHAR") || normalized.Contains("NVARCHAR") ||
                normalized.Contains("NCHAR") || normalized.Contains("NTEXT"))
            {
                return TypeAffinity.Text;
            }

            // Check for INTEGER affinity
            if (normalized.Contains("INT") && !normalized.Contains("POINT") ||
                normalized.Contains("INTEGER") || normalized.Contains("TINYINT") ||
                normalized.Contains("SMALLINT") || normalized.Contains("MEDIUMINT") ||
                normalized.Contains("BIGINT") || normalized.Contains("INT2") ||
                normalized.Contains("INT8") || normalized.Contains("BOOLEAN") ||
                normalized.Contains("DATE") || normalized.Contains("DATETIME") ||
                normalized.Contains("TIMESTAMP"))
            {
                return TypeAffinity.Integer;
            }

            // Check for REAL affinity
            if (normalized.Contains("REAL") || normalized.Contains("FLOAT") ||
                normalized.Contains("DOUBLE") || normalized.Contains("DECIMAL") ||
                normalized.Contains("NUMERIC") && normalized.Contains("POINT") ||
                normalized.Contains("MONEY") || normalized.Contains("CURRENCY") ||
                normalized.Contains("SMALLMONEY"))
            {
                return TypeAffinity.Real;
            }

            // Check for NUMERIC affinity (default for unrecognizable types)
            if (normalized.Contains("NUMERIC") || normalized.Contains("NUMBER") ||
                normalized.Contains("DECIMAL") || normalized.Contains("DECFLOAT"))
            {
                return TypeAffinity.Numeric;
            }

            // Default to NUMERIC affinity for unknown types
            return TypeAffinity.Numeric;
        }

        /// <summary>
        /// Applies type affinity to convert a value to the appropriate type
        /// </summary>
        /// <param name="value">The value to convert</param>
        /// <param name="affinity">The type affinity to apply</param>
        /// <returns>The converted value with proper type</returns>
        public static object ApplyTypeAffinity(object value, TypeAffinity affinity)
        {
            if (value == null || value is DBNull)
                return null;

            // For BLOB affinity, return as byte array if possible
            if (affinity == TypeAffinity.Blob)
            {
                return value as byte[] ?? ConvertToBlob(value);
            }

            // For TEXT affinity, convert to string
            if (affinity == TypeAffinity.Text)
            {
                return ConvertToString(value);
            }

            // For INTEGER affinity, try to convert to integer
            if (affinity == TypeAffinity.Integer)
            {
                return ConvertToInteger(value);
            }

            // For REAL affinity, try to convert to double
            if (affinity == TypeAffinity.Real)
            {
                return ConvertToReal(value);
            }

            // For NUMERIC affinity, try numeric conversion in order: integer -> real -> text
            if (affinity == TypeAffinity.Numeric)
            {
                var intResult = ConvertToInteger(value);
                if (intResult != null)
                    return intResult;

                var realResult = ConvertToReal(value);
                if (realResult != null)
                    return realResult;

                return ConvertToString(value);
            }

            // No affinity, return as-is
            return value;
        }

        /// <summary>
        /// Gets the SQLite data type of a value
        /// </summary>
        /// <param name="value">The value to check</param>
        /// <returns>The SQLite data type</returns>
        public static DataType GetSqlDataType(object value)
        {
            if (value == null || value is DBNull)
                return DataType.Null;

            return value switch
            {
                byte[] => DataType.Blob,
                string => DataType.Text,
                long or int or short or byte or uint or ulong or ushort or sbyte => DataType.Integer,
                double or float or decimal => DataType.Real,
                bool => DataType.Integer, // SQLite stores booleans as integers (0/1)
                DateTime or DateTimeOffset or TimeSpan => DataType.Text, // Stored as TEXT in SQLite
                Guid => DataType.Text, // Stored as TEXT in SQLite
                _ => DataType.Text // Default to TEXT for unknown types
            };
        }

        /// <summary>
        /// Compares two values according to SQLite's comparison rules
        /// </summary>
        /// <param name="left">Left value</param>
        /// <param name="right">Right value</param>
        /// <returns>Comparison result</returns>
        public static int CompareValues(object left, object right)
        {
            // NULL comparison rules in SQLite
            if (left == null || left is DBNull)
            {
                return right == null || right is DBNull ? 0 : -1;
            }

            if (right == null || right is DBNull)
            {
                return 1;
            }

            // Get SQLite data types
            var leftType = GetSqlDataType(left);
            var rightType = GetSqlDataType(right);

            // If either is BLOB, use binary comparison
            if (leftType == DataType.Blob || rightType == DataType.Blob)
            {
                var leftBytes = left as byte[] ?? ConvertToBlob(left);
                var rightBytes = right as byte[] ?? ConvertToBlob(right);
                return CompareByteArrays(leftBytes, rightBytes);
            }

            // If either is TEXT, use text comparison
            if (leftType == DataType.Text || rightType == DataType.Text)
            {
                var leftText = ConvertToString(left);
                var rightText = ConvertToString(right);
                return string.CompareOrdinal(leftText, rightText);
            }

            // For numeric types, convert to double and compare
            var leftReal = ConvertToReal(left) ?? 0.0;
            var rightReal = ConvertToReal(right) ?? 0.0;
            return leftReal.CompareTo(rightReal);
        }

        /// <summary>
        /// Applies collation to string comparison
        /// </summary>
        /// <param name="left">Left string</param>
        /// <param name="right">Right string</param>
        /// <param name="collation">Collation sequence</param>
        /// <returns>Comparison result</returns>
        public static int ApplyCollation(string left, string right, string collation = "BINARY")
        {
            if (left == null && right == null) return 0;
            if (left == null) return -1;
            if (right == null) return 1;

            return collation.ToUpperInvariant() switch
            {
                "BINARY" or "NOCASE" => string.Compare(left, right, StringComparison.OrdinalIgnoreCase),
                "RTRIM" => string.Compare(left.TrimEnd(), right.TrimEnd(), StringComparison.Ordinal),
                _ => string.Compare(left, right, StringComparison.Ordinal)
            };
        }

        /// <summary>
        /// Converts a value to a string representation
        /// </summary>
        /// <param name="value">The value to convert</param>
        /// <returns>String representation</returns>
        public static string ConvertToString(object value)
        {
            if (value == null || value is DBNull)
                return null;

            return value switch
            {
                string str => str,
                bool b => b ? "1" : "0",
                DateTime dt => dt.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture),
                DateTimeOffset dto => dto.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture),
                TimeSpan ts => ts.ToString(),
                Guid g => g.ToString(),
                byte[] bytes => Convert.ToBase64String(bytes),
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString()
            };
        }

        /// <summary>
        /// Converts a value to an integer (long)
        /// </summary>
        /// <param name="value">The value to convert</param>
        /// <returns>Integer value or null if conversion fails</returns>
        public static long? ConvertToInteger(object value)
        {
            if (value == null || value is DBNull)
                return null;

            return value switch
            {
                long l => l,
                int i => i,
                short s => s,
                byte b => b,
                uint ui => ui,
                ushort us => us,
                sbyte sb => sb,
                ulong ul => ul <= long.MaxValue ? (long)ul : null,
                bool b2 => b2 ? 1L : 0L,
                float f => (long)f,
                double d => (long)d,
                decimal dec => (long)dec,
                string str => long.TryParse(str, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : null,
                _ => null
            };
        }

        /// <summary>
        /// Converts a value to a real number (double)
        /// </summary>
        /// <param name="value">The value to convert</param>
        /// <returns>Real value or null if conversion fails</returns>
        public static double? ConvertToReal(object value)
        {
            if (value == null || value is DBNull)
                return null;

            return value switch
            {
                double d => d,
                float f => f,
                decimal dec => (double)dec,
                long l => l,
                int i => i,
                short s => s,
                byte b => b,
                uint ui => ui,
                ushort us => us,
                sbyte sb => sb,
                ulong ul => ul <= double.MaxValue ? (double)ul : null,
                bool b2 => b2 ? 1.0 : 0.0,
                string str => double.TryParse(str, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var result) ? result : null,
                _ => null
            };
        }

        /// <summary>
        /// Converts a value to a BLOB (byte array)
        /// </summary>
        /// <param name="value">The value to convert</param>
        /// <returns>Byte array representation</returns>
        public static byte[] ConvertToBlob(object value)
        {
            if (value == null || value is DBNull)
                return null;

            return value switch
            {
                byte[] bytes => bytes,
                string str => System.Text.Encoding.UTF8.GetBytes(str),
                Guid guid => guid.ToByteArray(),
                _ => System.Text.Encoding.UTF8.GetBytes(ConvertToString(value))
            };
        }

        /// <summary>
        /// Validates if a value matches the expected type affinity
        /// </summary>
        /// <param name="value">The value to validate</param>
        /// <param name="affinity">The expected type affinity</param>
        /// <returns>True if the value is compatible with the affinity</returns>
        public static bool IsAffinityCompatible(object value, TypeAffinity affinity)
        {
            if (value == null || value is DBNull)
                return true;

            var dataType = GetSqlDataType(value);

            return affinity switch
            {
                TypeAffinity.Integer => dataType == DataType.Integer,
                TypeAffinity.Text => dataType == DataType.Text,
                TypeAffinity.Real => dataType == DataType.Real,
                TypeAffinity.Blob => dataType == DataType.Blob,
                TypeAffinity.Numeric => true, // NUMERIC accepts any type
                TypeAffinity.None => true, // No affinity accepts any type
                _ => false
            };
        }

        /// <summary>
        /// Gets the storage size of a value in bytes
        /// </summary>
        /// <param name="value">The value to measure</param>
        /// <returns>Size in bytes</returns>
        public static int GetStorageSize(object value)
        {
            if (value == null || value is DBNull)
                return 0;

            return value switch
            {
                byte[] bytes => bytes.Length,
                string str => System.Text.Encoding.UTF8.GetByteCount(str),
                long => 8,
                int => 4,
                short => 2,
                byte => 1,
                double => 8,
                float => 4,
                decimal => 16,
                bool => 1,
                _ => ConvertToString(value).Length
            };
        }

        /// <summary>
        /// Validates a value against column constraints
        /// </summary>
        /// <param name="value">The value to validate</param>
        /// <param name="constraints">Column constraints</param>
        /// <returns>Validation result</returns>
        public static ValidationResult ValidateValue(object value, ColumnConstraints constraints)
        {
            var result = new ValidationResult();

            // Check NOT NULL constraint
            if (constraints.IsNotNull && (value == null || value is DBNull))
            {
                result.AddError("NOT NULL constraint violated");
                return result;
            }

            // Skip other validations for NULL values
            if (value == null || value is DBNull)
                return result;

            // Apply type affinity
            var convertedValue = ApplyTypeAffinity(value, constraints.TypeAffinity);

            // Check CHECK constraints
            if (constraints.CheckExpression != null)
            {
                // TODO: Implement CHECK constraint evaluation
                // This would require expression evaluation capability
            }

            // Validate data type-specific constraints
            ValidateDataTypeSpecific(convertedValue, constraints, result);

            return result;
        }

        /// <summary>
        /// Validates data type-specific constraints
        /// </summary>
        private static void ValidateDataTypeSpecific(object value, ColumnConstraints constraints, ValidationResult result)
        {
            if (constraints.TypeAffinity == TypeAffinity.Text && constraints.MaxLength.HasValue)
            {
                var stringValue = value as string ?? string.Empty;
                if (stringValue.Length > constraints.MaxLength.Value)
                {
                    result.AddError($"String length {stringValue.Length} exceeds maximum length {constraints.MaxLength.Value}");
                }
            }

            if (constraints.TypeAffinity == TypeAffinity.Integer || constraints.TypeAffinity == TypeAffinity.Numeric)
            {
                if (constraints.MinValue.HasValue || constraints.MaxValue.HasValue)
                {
                    var numericValue = ConvertToReal(value);
                    if (numericValue.HasValue)
                    {
                        if (constraints.MinValue.HasValue && numericValue.Value < constraints.MinValue.Value)
                        {
                            result.AddError($"Value {numericValue.Value} is less than minimum {constraints.MinValue.Value}");
                        }
                        if (constraints.MaxValue.HasValue && numericValue.Value > constraints.MaxValue.Value)
                        {
                            result.AddError($"Value {numericValue.Value} is greater than maximum {constraints.MaxValue.Value}");
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Compares two byte arrays
        /// </summary>
        private static int CompareByteArrays(byte[] left, byte[] right)
        {
            if (left == null && right == null) return 0;
            if (left == null) return -1;
            if (right == null) return 1;

            var minLength = Math.Min(left.Length, right.Length);
            for (int i = 0; i < minLength; i++)
            {
                var comparison = left[i].CompareTo(right[i]);
                if (comparison != 0)
                    return comparison;
            }

            return left.Length.CompareTo(right.Length);
        }
    }

    /// <summary>
    /// Represents column constraints for validation
    /// </summary>
    public class ColumnConstraints
    {
        /// <summary>
        /// Gets the type affinity
        /// </summary>
        public TypeAffinity TypeAffinity { get; set; }

        /// <summary>
        /// Gets whether the column is NOT NULL
        /// </summary>
        public bool IsNotNull { get; set; }

        /// <summary>
        /// Gets whether the column is UNIQUE
        /// </summary>
        public bool IsUnique { get; set; }

        /// <summary>
        /// Gets the default value
        /// </summary>
        public object DefaultValue { get; set; }

        /// <summary>
        /// Gets the CHECK constraint expression
        /// </summary>
        public string CheckExpression { get; set; }

        /// <summary>
        /// Gets the maximum length for TEXT columns
        /// </summary>
        public int? MaxLength { get; set; }

        /// <summary>
        /// Gets the minimum value for numeric columns
        /// </summary>
        public double? MinValue { get; set; }

        /// <summary>
        /// Gets the maximum value for numeric columns
        /// </summary>
        public double? MaxValue { get; set; }

        /// <summary>
        /// Gets the collation sequence
        /// </summary>
        public string Collation { get; set; } = "BINARY";

        /// <summary>
        /// Gets the conflict resolution action
        /// </summary>
        public ConflictAction ConflictAction { get; set; } = ConflictAction.Abort;
    }

    /// <summary>
    /// Represents the result of a validation operation
    /// </summary>
    public class ValidationResult
    {
        private readonly List<string> _errors = new List<string>();
        private readonly List<string> _warnings = new List<string>();

        /// <summary>
        /// Gets whether validation succeeded
        /// </summary>
        public bool IsValid => _errors.Count == 0;

        /// <summary>
        /// Gets the validation errors
        /// </summary>
        public IReadOnlyList<string> Errors => _errors.AsReadOnly();

        /// <summary>
        /// Gets the validation warnings
        /// </summary>
        public IReadOnlyList<string> Warnings => _warnings.AsReadOnly();

        /// <summary>
        /// Adds an error to the validation result
        /// </summary>
        /// <param name="error">The error message</param>
        public void AddError(string error)
        {
            if (!string.IsNullOrEmpty(error))
                _errors.Add(error);
        }

        /// <summary>
        /// Adds a warning to the validation result
        /// </summary>
        /// <param name="warning">The warning message</param>
        public void AddWarning(string warning)
        {
            if (!string.IsNullOrEmpty(warning))
                _warnings.Add(warning);
        }

        /// <summary>
        /// Returns a string representation of the validation result
        /// </summary>
        public override string ToString()
        {
            if (IsValid)
                return "Validation succeeded";

            return $"Validation failed: {string.Join("; ", _errors)}";
        }
    }

    /// <summary>
    /// Provides built-in collation sequences
    /// </summary>
    public static class SqlCollations
    {
        /// <summary>
        /// BINARY collation - compares strings byte by byte
        /// </summary>
        public static int Binary(string left, string right)
        {
            return string.Compare(left, right, StringComparison.Ordinal);
        }

        /// <summary>
        /// NOCASE collation - case-insensitive comparison
        /// </summary>
        public static int NoCase(string left, string right)
        {
            return string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// RTRIM collation - trims trailing spaces before comparison
        /// </summary>
        public static int RTrim(string left, string right)
        {
            return string.Compare(left?.TrimEnd(), right?.TrimEnd(), StringComparison.Ordinal);
        }

        /// <summary>
        /// Registers a custom collation
        /// </summary>
        /// <param name="name">The collation name</param>
        /// <param name="comparison">The comparison function</param>
        public static void RegisterCollation(string name, Comparison<string> comparison)
        {
            // TODO: Implement collation registration
            // This would integrate with the SQLite engine
        }
    }
}