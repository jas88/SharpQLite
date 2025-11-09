using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SharpQLite.Parser
{
    /// <summary>
    /// SQL statement parser that tokenizes and parses SQL statements into AST structures.
    /// This provides a foundation for SQL compilation and execution in SharpQLite.
    /// </summary>
    public sealed class SqlParser : IDisposable
    {
        private readonly List<SqlParseError> _errors;
        private readonly List<SqlToken> _tokens;
        private int _currentTokenIndex;
        private bool _disposed;

        /// <summary>
        /// Gets the parser errors
        /// </summary>
        public IReadOnlyList<SqlParseError> Errors => _errors.AsReadOnly();

        /// <summary>
        /// Gets the parser tokens
        /// </summary>
        public IReadOnlyList<SqlToken> Tokens => _tokens.AsReadOnly();

        /// <summary>
        /// Gets whether parsing succeeded (no errors)
        /// </summary>
        public bool IsSuccess => _errors.Count == 0;

        /// <summary>
        /// Gets the current token
        /// </summary>
        public SqlToken CurrentToken => _currentTokenIndex < _tokens.Count ? _tokens[_currentTokenIndex] : SqlToken.Eof();

        /// <summary>
        /// Gets whether we're at the end of input
        /// </summary>
        public bool IsAtEnd => _currentTokenIndex >= _tokens.Count || CurrentToken.Type == TokenType.Eof;

        /// <summary>
        /// Initializes a new SQL parser
        /// </summary>
        public SqlParser()
        {
            _errors = new List<SqlParseError>();
            _tokens = new List<SqlToken>();
            _currentTokenIndex = 0;
        }

        /// <summary>
        /// Parses a SQL statement
        /// </summary>
        /// <param name="sql">The SQL statement to parse</param>
        /// <returns>The parsed AST node</returns>
        public SqlStatement Parse(string sql)
        {
            ThrowIfDisposed();

            if (string.IsNullOrEmpty(sql))
                throw new ArgumentException("SQL statement cannot be null or empty", nameof(sql));

            // Reset parser state
            _errors.Clear();
            _tokens.Clear();
            _currentTokenIndex = 0;

            // Tokenize the input
            Tokenize(sql);

            if (!IsSuccess)
                return new SqlStatement(StatementType.Unknown);

            // Parse the statement
            return ParseStatement();
        }

        /// <summary>
        /// Tokenizes the SQL input
        /// </summary>
        /// <param name="sql">The SQL input to tokenize</param>
        private void Tokenize(string sql)
        {
            var position = 0;
            var line = 1;
            var column = 1;

            while (position < sql.Length)
            {
                var c = sql[position];

                // Skip whitespace
                if (char.IsWhiteSpace(c))
                {
                    if (c == '\n')
                    {
                        line++;
                        column = 1;
                    }
                    else
                    {
                        column++;
                    }
                    position++;
                    continue;
                }

                // Check for comments
                if (c == '-' && position + 1 < sql.Length && sql[position + 1] == '-')
                {
                    position = SkipLineComment(sql, position, ref line, ref column);
                    continue;
                }

                if (c == '/' && position + 1 < sql.Length && sql[position + 1] == '*')
                {
                    position = SkipBlockComment(sql, position, ref line, ref column);
                    continue;
                }

                // Tokenize based on character type
                var token = c switch
                {
                    '\'' or '\"' => TokenizeString(sql, position, line, column),
                    >= '0' and <= '9' => TokenizeNumber(sql, position, line, column),
                    ':' or '@' or '$' or '?' => TokenizeParameter(sql, position, line, column),
                    '(' or ')' or ',' or ';' or '.' => TokenizePunctuation(sql, position, line, column),
                    '=' or '!' or '<' or '>' or '|' or '&' or '+' or '-' or '*' or '/' or '%' => TokenizeOperator(sql, position, line, column),
                    _ => TokenizeIdentifierOrKeyword(sql, position, line, column)
                };

                if (token.Type != TokenType.Unknown)
                {
                    _tokens.Add(token);
                    position += token.Length;
                    column += token.Length;
                }
                else
                {
                    _errors.Add(new SqlParseError($"Unexpected character: {c}", position, line, column));
                    position++;
                    column++;
                }
            }

            // Add EOF token
            _tokens.Add(SqlToken.Eof(position, line, column));
        }

        /// <summary>
        /// Skips a line comment
        /// </summary>
        private static int SkipLineComment(string sql, int position, ref int line, ref int column)
        {
            position += 2; // Skip the two dashes
            column += 2;

            while (position < sql.Length && sql[position] != '\n')
            {
                position++;
                column++;
            }

            return position;
        }

        /// <summary>
        /// Skips a block comment
        /// </summary>
        private static int SkipBlockComment(string sql, int position, ref int line, ref int column)
        {
            position += 2; // Skip /*
            column += 2;

            while (position + 1 < sql.Length && !(sql[position] == '*' && sql[position + 1] == '/'))
            {
                if (sql[position] == '\n')
                {
                    line++;
                    column = 1;
                }
                else
                {
                    column++;
                }
                position++;
            }

            if (position + 1 < sql.Length)
            {
                position += 2; // Skip */
                column += 2;
            }

            return position;
        }

        /// <summary>
        /// Tokenizes a string literal
        /// </summary>
        private static SqlToken TokenizeString(string sql, int position, int line, int column)
        {
            var quote = sql[position];
            var start = position;
            position++; // Skip opening quote

            while (position < sql.Length)
            {
                var c = sql[position];
                
                if (c == quote)
                {
                    // Check if escaped
                    if (position == 0 || sql[position - 1] != '\\')
                    {
                        position++; // Include closing quote
                        break;
                    }
                }
                
                position++;
            }

            var length = position - start;
            var value = sql.Substring(start, length);
            return SqlToken.String(value, start, line, column);
        }

        /// <summary>
        /// Tokenizes a numeric literal
        /// </summary>
        private static SqlToken TokenizeNumber(string sql, int position, int line, int column)
        {
            var start = position;
            
            // Handle sign
            if (sql[position] == '+' || sql[position] == '-')
                position++;

            // Handle digits before decimal
            while (position < sql.Length && char.IsDigit(sql[position]))
                position++;

            // Handle decimal point
            if (position < sql.Length && sql[position] == '.')
            {
                position++;
                while (position < sql.Length && char.IsDigit(sql[position]))
                    position++;
            }

            // Handle exponent
            if (position < sql.Length && (sql[position] == 'e' || sql[position] == 'E'))
            {
                position++;
                if (position < sql.Length && (sql[position] == '+' || sql[position] == '-'))
                    position++;
                
                while (position < sql.Length && char.IsDigit(sql[position]))
                    position++;
            }

            var length = position - start;
            var value = sql.Substring(start, length);
            return SqlToken.Number(value, start, line, column);
        }

        /// <summary>
        /// Tokenizes a parameter
        /// </summary>
        private static SqlToken TokenizeParameter(string sql, int position, int line, int column)
        {
            var start = position;
            var paramType = sql[position];
            position++;

            if (paramType == '?')
            {
                // Positional parameter
                return SqlToken.Parameter("?", start, line, column);
            }

            // Named parameter (:name, @name, $name)
            while (position < sql.Length && (char.IsLetterOrDigit(sql[position]) || sql[position] == '_'))
                position++;

            var length = position - start;
            var value = sql.Substring(start, length);
            return SqlToken.Parameter(value, start, line, column);
        }

        /// <summary>
        /// Tokenizes punctuation
        /// </summary>
        private static SqlToken TokenizePunctuation(string sql, int position, int line, int column)
        {
            var c = sql[position];
            var value = c.ToString();
            return SqlToken.Punctuation(value, position, line, column);
        }

        /// <summary>
        /// Tokenizes an operator
        /// </summary>
        private static SqlToken TokenizeOperator(string sql, int position, int line, int column)
        {
            var start = position;
            var c = sql[position];
            position++;

            // Check for multi-character operators
            if (position < sql.Length)
            {
                var next = sql[position];
                var potentialOp = c.ToString() + next;
                
                if (IsMultiCharOperator(potentialOp))
                {
                    position++;
                    return SqlToken.Operator(potentialOp, start, line, column);
                }
            }

            var value = c.ToString();
            return SqlToken.Operator(value, start, line, column);
        }

        /// <summary>
        /// Tokenizes an identifier or keyword
        /// </summary>
        private static SqlToken TokenizeIdentifierOrKeyword(string sql, int position, int line, int column)
        {
            var start = position;

            while (position < sql.Length && (char.IsLetterOrDigit(sql[position]) || sql[position] == '_'))
                position++;

            var length = position - start;
            var value = sql.Substring(start, length);

            // Check if it's a keyword
            var type = SqlParserHelper.IsKeyword(value.AsSpan()) ? TokenType.Keyword : TokenType.Identifier;
            
            return type == TokenType.Keyword 
                ? SqlToken.Keyword(value, start, line, column)
                : SqlToken.Identifier(value, start, line, column);
        }

        /// <summary>
        /// Checks if a string is a multi-character operator
        /// </summary>
        private static bool IsMultiCharOperator(string value)
        {
            var operators = new HashSet<string>
            {
                "!=", "<>", "<=", ">=", "==", "||", "&&", "<<", ">>"
            };

            return operators.Contains(value);
        }

        /// <summary>
        /// Parses a statement
        /// </summary>
        private SqlStatement ParseStatement()
        {
            if (IsAtEnd) return new SqlStatement(StatementType.Unknown);

            var firstToken = CurrentToken;

            // Determine statement type based on first keyword
            var statementType = firstToken.StringValue.ToUpperInvariant() switch
            {
                "SELECT" => StatementType.Select,
                "INSERT" => StatementType.Insert,
                "UPDATE" => StatementType.Update,
                "DELETE" => StatementType.Delete,
                "CREATE" => ParseCreateStatementType(),
                "DROP" => ParseDropStatementType(),
                "ALTER" => StatementType.AlterTable,
                "BEGIN" => StatementType.BeginTransaction,
                "COMMIT" => StatementType.Commit,
                "ROLLBACK" => StatementType.Rollback,
                "PRAGMA" => StatementType.Pragma,
                "EXPLAIN" => StatementType.Explain,
                "ANALYZE" => StatementType.Analyze,
                "VACUUM" => StatementType.Vacuum,
                "ATTACH" => StatementType.Attach,
                "DETACH" => StatementType.Detach,
                "REINDEX" => StatementType.Reindex,
                _ => StatementType.Unknown
            };

            return new SqlStatement(statementType);
        }

        /// <summary>
        /// Determines the CREATE statement type
        /// </summary>
        private StatementType ParseCreateStatementType()
        {
            var nextToken = PeekToken(1);
            if (nextToken.Type == TokenType.Keyword)
            {
                return nextToken.StringValue.ToUpperInvariant() switch
                {
                    "TABLE" => StatementType.CreateTable,
                    "INDEX" => StatementType.CreateIndex,
                    "VIEW" => StatementType.CreateView,
                    "TRIGGER" => StatementType.CreateTrigger,
                    _ => StatementType.Unknown
                };
            }
            return StatementType.Unknown;
        }

        /// <summary>
        /// Determines the DROP statement type
        /// </summary>
        private StatementType ParseDropStatementType()
        {
            var nextToken = PeekToken(1);
            if (nextToken.Type == TokenType.Keyword)
            {
                return nextToken.StringValue.ToUpperInvariant() switch
                {
                    "TABLE" => StatementType.DropTable,
                    "INDEX" => StatementType.DropIndex,
                    "VIEW" => StatementType.DropView,
                    "TRIGGER" => StatementType.DropTrigger,
                    _ => StatementType.Unknown
                };
            }
            return StatementType.Unknown;
        }

        /// <summary>
        /// Peeks at a token ahead in the token stream
        /// </summary>
        private SqlToken PeekToken(int ahead = 1)
        {
            var index = _currentTokenIndex + ahead;
            return index < _tokens.Count ? _tokens[index] : SqlToken.Eof();
        }

        /// <summary>
        /// Advances to the next token
        /// </summary>
        private void AdvanceToken()
        {
            if (_currentTokenIndex < _tokens.Count)
            {
                _currentTokenIndex++;
            }
        }

        /// <summary>
        /// Throws if the parser is disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(SqlParser));
        }

        /// <summary>
        /// Disposes the parser
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            _errors.Clear();
            _tokens.Clear();
            _disposed = true;
        }
    }

    /// <summary>
    /// Represents a parsed SQL statement
    /// </summary>
    public class ParsedSqlStatement
    {
        /// <summary>
        /// Gets the statement type
        /// </summary>
        public StatementType StatementType { get; }

        /// <summary>
        /// Gets the statement text
        /// </summary>
        public string Text { get; init; } = string.Empty;

        /// <summary>
        /// Gets the statement parameters
        /// </summary>
        public IReadOnlyList<string> Parameters { get; init; } = Array.Empty<string>();

        /// <summary>
        /// Gets the statement tables
        /// </summary>
        public IReadOnlyList<string> Tables { get; init; } = Array.Empty<string>();

        /// <summary>
        /// Gets the statement columns
        /// </summary>
        public IReadOnlyList<string> Columns { get; init; } = Array.Empty<string>();

        /// <summary>
        /// Gets whether the statement is read-only
        /// </summary>
        public bool IsReadOnly => StatementType switch
        {
            StatementType.Select => true,
            StatementType.Explain => true,
            StatementType.Pragma => true,
            StatementType.Analyze => true,
            StatementType.BeginTransaction => true,
            StatementType.Commit => true,
            StatementType.Rollback => true,
            _ => false
        };

        /// <summary>
        /// Gets whether the statement modifies data
        /// </summary>
        public bool IsDataModification => !IsReadOnly && StatementType != StatementType.Unknown;

        /// <summary>
        /// Gets whether the statement is a DDL statement
        /// </summary>
        public bool IsDdl => StatementType switch
        {
            StatementType.CreateTable => true,
            StatementType.CreateIndex => true,
            StatementType.CreateView => true,
            StatementType.CreateTrigger => true,
            StatementType.DropTable => true,
            StatementType.DropIndex => true,
            StatementType.DropView => true,
            StatementType.DropTrigger => true,
            StatementType.AlterTable => true,
            _ => false
        };

        /// <summary>
        /// Gets whether the statement is a DML statement
        /// </summary>
        public bool IsDml => StatementType switch
        {
            StatementType.Select => true,
            StatementType.Insert => true,
            StatementType.Update => true,
            StatementType.Delete => true,
            _ => false
        };

        /// <summary>
        /// Gets whether the statement is a transaction control statement
        /// </summary>
        public bool IsTransactionControl => StatementType switch
        {
            StatementType.BeginTransaction => true,
            StatementType.Commit => true,
            StatementType.Rollback => true,
            _ => false
        };

        /// <summary>
        /// Initializes a new SQL statement
        /// </summary>
        /// <param name="statementType">The statement type</param>
        public ParsedSqlStatement(StatementType statementType)
        {
            StatementType = statementType;
        }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            var category = StatementType switch
            {
                StatementType.Select => "SELECT",
                StatementType.Insert => "INSERT",
                StatementType.Update => "UPDATE",
                StatementType.Delete => "DELETE",
                StatementType.CreateTable => "CREATE TABLE",
                StatementType.CreateIndex => "CREATE INDEX",
                StatementType.CreateView => "CREATE VIEW",
                StatementType.CreateTrigger => "CREATE TRIGGER",
                StatementType.DropTable => "DROP TABLE",
                StatementType.DropIndex => "DROP INDEX",
                StatementType.DropView => "DROP VIEW",
                StatementType.DropTrigger => "DROP TRIGGER",
                StatementType.AlterTable => "ALTER TABLE",
                StatementType.BeginTransaction => "BEGIN TRANSACTION",
                StatementType.Commit => "COMMIT",
                StatementType.Rollback => "ROLLBACK",
                StatementType.Pragma => "PRAGMA",
                StatementType.Explain => "EXPLAIN",
                StatementType.Analyze => "ANALYZE",
                StatementType.Vacuum => "VACUUM",
                StatementType.Attach => "ATTACH",
                StatementType.Detach => "DETACH",
                StatementType.Reindex => "REINDEX",
                _ => "UNKNOWN"
            };

            return $"{category}{(IsReadOnly ? " (read-only)" : IsDataModification ? " (data modification)" : "")}";
        }
    }

    /// <summary>
    /// SQL parser statistics
    /// </summary>
    public sealed class SqlParserStatistics
    {
        /// <summary>
        /// Gets the number of tokens parsed
        /// </summary>
        public int TokenCount { get; init; }

        /// <summary>
        /// Gets the number of errors encountered
        /// </summary>
        public int ErrorCount { get; init; }

        /// <summary>
        /// Gets the parsing time in milliseconds
        /// </summary>
        public double ParseTimeMs { get; init; }

        /// <summary>
        /// Gets the statement type
        /// </summary>
        public StatementType StatementType { get; init; }

        /// <summary>
        /// Gets whether parsing succeeded
        /// </summary>
        public bool Success { get; init; }

        /// <summary>
        /// String representation
        /// </summary>
        public override string ToString()
        {
            return $"Parser Stats: {TokenCount} tokens, {ErrorCount} errors, {StatementType}, {(Success ? "SUCCESS" : "FAILED")} ({ParseTimeMs:F1}ms)";
        }
    }
}