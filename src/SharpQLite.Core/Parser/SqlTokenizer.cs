using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SharpQLite.Parser
{
    /// <summary>
    /// High-performance SQL tokenizer that handles all SQLite keywords, operators, and literals.
    /// Uses Memory&lt;T&gt; and Span&lt;T&gt; for optimal performance with large SQL statements.
    /// </summary>
    public sealed class SqlTokenizer : IDisposable
    {
        private readonly List<SqlToken> _tokens;
        private readonly List<SqlParseError> _errors;
        private readonly Dictionary<string, TokenType> _keywords;
        private bool _disposed;

        // Performance optimization: reusable StringBuilder
        private readonly StringBuilder _stringBuilder;

        /// <summary>
        /// Gets the tokens produced by the tokenizer
        /// </summary>
        public IReadOnlyList<SqlToken> Tokens => _tokens.AsReadOnly();

        /// <summary>
        /// Gets the errors encountered during tokenization
        /// </summary>
        public IReadOnlyList<SqlParseError> Errors => _errors.AsReadOnly();

        /// <summary>
        /// Gets whether tokenization succeeded (no errors)
        /// </summary>
        public bool IsSuccess => _errors.Count == 0;

        /// <summary>
        /// Initializes a new SQL tokenizer
        /// </summary>
        public SqlTokenizer()
        {
            _tokens = new List<SqlToken>();
            _errors = new List<SqlParseError>();
            _stringBuilder = new StringBuilder(256);
            _keywords = InitializeKeywords();
        }

        /// <summary>
        /// Tokenizes a SQL statement
        /// </summary>
        /// <param name="sql">The SQL statement to tokenize</param>
        /// <returns>True if tokenization succeeded, false otherwise</returns>
        public bool Tokenize(ReadOnlySpan<char> sql)
        {
            ThrowIfDisposed();

            _tokens.Clear();
            _errors.Clear();
            _stringBuilder.Clear();

            var position = 0;
            var line = 1;
            var column = 1;

            while (position < sql.Length)
            {
                var c = sql[position];

                // Skip whitespace but track line/column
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

                // Handle comments first
                if (TryTokenizeComment(sql, ref position, ref line, ref column))
                    continue;

                // Handle string literals
                if (c == '\'' || c == '"')
                {
                    if (!TryTokenizeString(sql, ref position, ref line, ref column))
                        return false;
                    continue;
                }

                // Handle numeric literals
                if (char.IsDigit(c) || (c == '.' && position + 1 < sql.Length && char.IsDigit(sql[position + 1])))
                {
                    if (!TryTokenizeNumber(sql, ref position, ref line, ref column))
                        return false;
                    continue;
                }

                // Handle identifiers and keywords
                if (IsIdentifierStart(c))
                {
                    if (!TryTokenizeIdentifier(sql, ref position, ref line, ref column))
                        return false;
                    continue;
                }

                // Handle operators and punctuation
                if (!TryTokenizeOperator(sql, ref position, ref line, ref column))
                    return false;
            }

            // Add EOF token
            _tokens.Add(new SqlToken(TokenType.Eof, string.Empty, line, column, position));

            return IsSuccess;
        }

        /// <summary>
        /// Tokenizes a SQL statement (string overload for convenience)
        /// </summary>
        /// <param name="sql">The SQL statement to tokenize</param>
        /// <returns>True if tokenization succeeded, false otherwise</returns>
        public bool Tokenize(string sql)
        {
            return Tokenize(sql.AsSpan());
        }

        /// <summary>
        /// Attempts to tokenize a comment
        /// </summary>
        private bool TryTokenizeComment(ReadOnlySpan<char> sql, ref int position, ref int line, ref int column)
        {
            if (position + 1 >= sql.Length)
                return false;

            var c1 = sql[position];
            var c2 = sql[position + 1];

            // Single line comment: --
            if (c1 == '-' && c2 == '-')
            {
                var startLine = line;
                var startColumn = column;
                position += 2;
                column += 2;

                // Skip until end of line
                while (position < sql.Length && sql[position] != '\n')
                {
                    position++;
                    column++;
                }

                var commentText = sql.Slice(position - (column - startColumn), column - startColumn).ToString();
                _tokens.Add(new SqlToken(TokenType.LineComment, commentText, startLine, startColumn, position));
                return true;
            }

            // Multi-line comment: /* */
            if (c1 == '/' && c2 == '*')
            {
                var startLine = line;
                var startColumn = column;
                position += 2;
                column += 2;

                var commentStart = position;
                var foundEnd = false;

                while (position + 1 < sql.Length)
                {
                    if (sql[position] == '*' && sql[position + 1] == '/')
                    {
                        foundEnd = true;
                        break;
                    }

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

                if (!foundEnd)
                {
                    _errors.Add(new SqlParseError(
                        ParseErrorType.UnterminatedComment,
                        "Unterminated multi-line comment",
                        startLine,
                        startColumn,
                        position));
                    return false;
                }

                var commentText = sql.Slice(commentStart, position - commentStart).ToString();
                _tokens.Add(new SqlToken(TokenType.BlockComment, commentText, startLine, startColumn, position));
                position += 2; // Skip */
                column += 2;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Attempts to tokenize a string literal
        /// </summary>
        private bool TryTokenizeString(ReadOnlySpan<char> sql, ref int position, ref int line, ref int column)
        {
            var startLine = line;
            var startColumn = column;
            var quote = sql[position];
            position++;
            column++;

            _stringBuilder.Clear();

            while (position < sql.Length)
            {
                var c = sql[position];

                if (c == quote)
                {
                    // Check for escaped quote (double quote)
                    if (position + 1 < sql.Length && sql[position + 1] == quote)
                    {
                        _stringBuilder.Append(quote);
                        position += 2;
                        column += 2;
                        continue;
                    }
                    else
                    {
                        // End of string
                        break;
                    }
                }

                if (c == '\n')
                {
                    line++;
                    column = 1;
                    _stringBuilder.Append(c);
                    position++;
                    continue;
                }

                if (c == '\\' && position + 1 < sql.Length)
                {
                    // Handle escape sequences
                    var nextChar = sql[position + 1];
                    switch (nextChar)
                    {
                        case 'n': _stringBuilder.Append('\n'); break;
                        case 't': _stringBuilder.Append('\t'); break;
                        case 'r': _stringBuilder.Append('\r'); break;
                        case '\\': _stringBuilder.Append('\\'); break;
                        case '\'': _stringBuilder.Append('\''); break;
                        case '"': _stringBuilder.Append('"'); break;
                        default:
                            _stringBuilder.Append(nextChar);
                            break;
                    }
                    position += 2;
                    column += 2;
                    continue;
                }

                _stringBuilder.Append(c);
                position++;
                column++;
            }

            if (position >= sql.Length)
            {
                _errors.Add(new SqlParseError(
                    ParseErrorType.UnterminatedString,
                    $"Unterminated string literal starting at line {startLine}, column {startColumn}",
                    startLine,
                    startColumn,
                    position));
                return false;
            }

            _tokens.Add(new SqlToken(TokenType.String, _stringBuilder.ToString(), startLine, startColumn, position));
            position++; // Skip closing quote
            column++;
            return true;
        }

        /// <summary>
        /// Attempts to tokenize a numeric literal
        /// </summary>
        private bool TryTokenizeNumber(ReadOnlySpan<char> sql, ref int position, ref int line, ref int column)
        {
            var startLine = line;
            var startColumn = column;
            var start = position;

            // Parse sign
            if (sql[position] == '+' || sql[position] == '-')
            {
                position++;
                column++;
            }

            // Parse integer part
            while (position < sql.Length && char.IsDigit(sql[position]))
            {
                position++;
                column++;
            }

            // Parse fractional part
            if (position < sql.Length && sql[position] == '.')
            {
                position++;
                column++;
                while (position < sql.Length && char.IsDigit(sql[position]))
                {
                    position++;
                    column++;
                }
            }

            // Parse exponent
            if (position < sql.Length && (sql[position] == 'e' || sql[position] == 'E'))
            {
                position++;
                column++;

                // Parse exponent sign
                if (position < sql.Length && (sql[position] == '+' || sql[position] == '-'))
                {
                    position++;
                    column++;
                }

                // Parse exponent digits
                var exponentDigits = 0;
                while (position < sql.Length && char.IsDigit(sql[position]))
                {
                    position++;
                    column++;
                    exponentDigits++;
                }

                if (exponentDigits == 0)
                {
                    _errors.Add(new SqlParseError(
                        ParseErrorType.InvalidNumber,
                        "Invalid exponent in numeric literal",
                        line,
                        column,
                        position));
                    return false;
                }
            }

            var numberText = sql.Slice(start, position - start).ToString();
            _tokens.Add(new SqlToken(TokenType.Number, numberText, startLine, startColumn, start));
            return true;
        }

        /// <summary>
        /// Attempts to tokenize an identifier or keyword
        /// </summary>
        private bool TryTokenizeIdentifier(ReadOnlySpan<char> sql, ref int position, ref int line, ref int column)
        {
            var startLine = line;
            var startColumn = column;
            var start = position;

            while (position < sql.Length && IsIdentifierChar(sql[position]))
            {
                position++;
                column++;
            }

            var text = sql.Slice(start, position - start).ToString();

            // Check if it's a keyword
            var tokenType = _keywords.TryGetValue(text, out var type) ? type : TokenType.Identifier;

            _tokens.Add(new SqlToken(tokenType, text, startLine, startColumn, start));
            return true;
        }

        /// <summary>
        /// Attempts to tokenize an operator or punctuation
        /// </summary>
        private bool TryTokenizeOperator(ReadOnlySpan<char> sql, ref int position, ref int line, ref int column)
        {
            var startLine = line;
            var startColumn = column;
            var start = position;

            // Try multi-character operators first
            if (position + 1 < sql.Length)
            {
                var twoChar = sql.Slice(position, 2).ToString();
                if (TryGetTwoCharOperator(twoChar, out var tokenType))
                {
                    _tokens.Add(new SqlToken(tokenType, twoChar, startLine, startColumn, start));
                    position += 2;
                    column += 2;
                    return true;
                }
            }

            // Single character operators
            var c = sql[position];
            if (TryGetSingleCharOperator(c, out var singleTokenType))
            {
                _tokens.Add(new SqlToken(singleTokenType, c.ToString(), startLine, startColumn, start));
                position++;
                column++;
                return true;
            }

            // Unknown character
            _errors.Add(new SqlParseError(
                ParseErrorType.UnexpectedCharacter,
                $"Unexpected character: '{c}'",
                line,
                column,
                position));
            return false;
        }

        /// <summary>
        /// Checks if a character can start an identifier
        /// </summary>
        private static bool IsIdentifierStart(char c) => char.IsLetter(c) || c == '_';

        /// <summary>
        /// Checks if a character can be part of an identifier
        /// </summary>
        private static bool IsIdentifierChar(char c) => char.IsLetterOrDigit(c) || c == '_';

        /// <summary>
        /// Attempts to get a two-character operator token type
        /// </summary>
﻿      private static bool TryGetTwoCharOperator(string op, out TokenType tokenType)
        {
            switch (op)
            {
                case "!=": tokenType = TokenType.NotEqual; return true;
                case "<>": tokenType = TokenType.NotEqual; return true;
                case "<=": tokenType = TokenType.LessThanOrEqual; return true;
                case ">=": tokenType = TokenType.GreaterThanOrEqual; return true;
                case "==": tokenType = TokenType.Equal; return true;
                case "||": tokenType = TokenType.Concat; return true;
                case "->": tokenType = TokenType.Arrow; return true;
                default: tokenType = default; return false;
            }
        }        /// Attempts to get a single-character operator token type
        /// </summary>
﻿      private static bool TryGetSingleCharOperator(char c, out TokenType tokenType)
        {
            switch (c)
            {
                case '=': tokenType = TokenType.Equal; return true;
                case '<': tokenType = TokenType.LessThan; return true;
                case '>': tokenType = TokenType.GreaterThan; return true;
                case '+': tokenType = TokenType.Plus; return true;
                case '-': tokenType = TokenType.Minus; return true;
                case '*': tokenType = TokenType.Asterisk; return true;
                case '/': tokenType = TokenType.Slash; return true;
                case '%': tokenType = TokenType.Percent; return true;
                case '(': tokenType = TokenType.LeftParen; return true;
                case ')': tokenType = TokenType.RightParen; return true;
                case ',': tokenType = TokenType.Comma; return true;
                case ';': tokenType = TokenType.Semicolon; return true;
                case '.': tokenType = TokenType.Dot; return true;
                case ':': tokenType = TokenType.Colon; return true;
                case '?': tokenType = TokenType.Question; return true;
                case '!': tokenType = TokenType.Bang; return true;
                case '&': tokenType = TokenType.Ampersand; return true;
                case '|': tokenType = TokenType.Pipe; return true;
                case '^': tokenType = TokenType.Caret; return true;
                case '~': tokenType = TokenType.Tilde; return true;
                case '[': tokenType = TokenType.LeftBracket; return true;
                case ']': tokenType = TokenType.RightBracket; return true;
                case '{': tokenType = TokenType.LeftBrace; return true;
                case '}': tokenType = TokenType.RightBrace; return true;
                default: tokenType = default; return false;
            }
        }
        /// <summary>
        /// Initializes the SQLite keywords dictionary
        /// </summary>
        private static Dictionary<string, TokenType> InitializeKeywords()
        {
            return new Dictionary<string, TokenType>(StringComparer.OrdinalIgnoreCase)
            {
                // DDL keywords
                ["CREATE"] = TokenType.Create,
                ["TABLE"] = TokenType.Table,
                ["INDEX"] = TokenType.Index,
                ["VIEW"] = TokenType.View,
                ["TRIGGER"] = TokenType.Trigger,
                ["DROP"] = TokenType.Drop,
                ["ALTER"] = TokenType.Alter,
                ["RENAME"] = TokenType.Rename,
                ["ADD"] = TokenType.Add,
                ["COLUMN"] = TokenType.Column,
                ["TO"] = TokenType.To,

                // DML keywords
                ["SELECT"] = TokenType.Select,
                ["FROM"] = TokenType.From,
                ["WHERE"] = TokenType.Where,
                ["INSERT"] = TokenType.Insert,
                ["INTO"] = TokenType.Into,
                ["VALUES"] = TokenType.Values,
                ["UPDATE"] = TokenType.Update,
                ["SET"] = TokenType.Set,
                ["DELETE"] = TokenType.Delete,
                ["JOIN"] = TokenType.Join,
                ["INNER"] = TokenType.Inner,
                ["LEFT"] = TokenType.Left,
                ["RIGHT"] = TokenType.Right,
                ["FULL"] = TokenType.Full,
                ["OUTER"] = TokenType.Outer,
                ["ON"] = TokenType.On,
                ["USING"] = TokenType.Using,

                // Query clauses
                ["GROUP"] = TokenType.Group,
                ["BY"] = TokenType.By,
                ["HAVING"] = TokenType.Having,
                ["ORDER"] = TokenType.Order,
                ["LIMIT"] = TokenType.Limit,
                ["OFFSET"] = TokenType.Offset,
                ["UNION"] = TokenType.Union,
                ["ALL"] = TokenType.All,
                ["DISTINCT"] = TokenType.Distinct,
                ["AS"] = TokenType.As,

                // Data types
                ["INTEGER"] = TokenType.Integer,
                ["INT"] = TokenType.Int,
                ["SMALLINT"] = TokenType.SmallInt,
                ["BIGINT"] = TokenType.BigInt,
                ["TEXT"] = TokenType.Text,
                ["REAL"] = TokenType.Real,
                ["NUMERIC"] = TokenType.Numeric,
                ["BLOB"] = TokenType.Blob,
                ["NULL"] = TokenType.Null,
                ["NOT"] = TokenType.Not,
                ["PRIMARY"] = TokenType.Primary,
                ["KEY"] = TokenType.Key,
                ["FOREIGN"] = TokenType.Foreign,
                ["REFERENCES"] = TokenType.References,
                ["CHECK"] = TokenType.Check,
                ["DEFAULT"] = TokenType.Default,
                ["UNIQUE"] = TokenType.Unique,
                ["AUTOINCREMENT"] = TokenType.AutoIncrement,

                // Transaction control
                ["BEGIN"] = TokenType.Begin,
                ["TRANSACTION"] = TokenType.Transaction,
                ["COMMIT"] = TokenType.Commit,
                ["ROLLBACK"] = TokenType.Rollback,
                ["SAVEPOINT"] = TokenType.Savepoint,
                ["RELEASE"] = TokenType.Release,

                // Pragmas and utilities
                ["PRAGMA"] = TokenType.Pragma,
                ["EXPLAIN"] = TokenType.Explain,
                ["ANALYZE"] = TokenType.Analyze,
                ["VACUUM"] = TokenType.Vacuum,
                ["ATTACH"] = TokenType.Attach,
                ["DETACH"] = TokenType.Detach,
                ["REINDEX"] = TokenType.Reindex,

                // Logical operators
                ["AND"] = TokenType.And,
                ["OR"] = TokenType.Or,
                ["IN"] = TokenType.In,
                ["EXISTS"] = TokenType.Exists,
                ["BETWEEN"] = TokenType.Between,
                ["LIKE"] = TokenType.Like,
                ["GLOB"] = TokenType.Glob,
                ["REGEXP"] = TokenType.Regexp,
                ["MATCH"] = TokenType.Match,
                ["IS"] = TokenType.Is,
                ["CASE"] = TokenType.Case,
                ["WHEN"] = TokenType.When,
                ["THEN"] = TokenType.Then,
                ["ELSE"] = TokenType.Else,
                ["END"] = TokenType.End,
                ["IF"] = TokenType.If,
                ["NULLS"] = TokenType.Nulls,
                ["FIRST"] = TokenType.First,
                ["LAST"] = TokenType.Last,

                // Aggregate functions
                ["COUNT"] = TokenType.Count,
                ["SUM"] = TokenType.Sum,
                ["AVG"] = TokenType.Avg,
                ["MIN"] = TokenType.Min,
                ["MAX"] = TokenType.Max,
                ["TOTAL"] = TokenType.Total,
                ["GROUP_CONCAT"] = TokenType.GroupConcat,

                // Other functions
                ["ABS"] = TokenType.Abs,
                ["LENGTH"] = TokenType.Length,
                ["LOWER"] = TokenType.Lower,
                ["UPPER"] = TokenType.Upper,
                ["SUBSTR"] = TokenType.Substr,
                ["COALESCE"] = TokenType.Coalesce,
                ["IFNULL"] = TokenType.IfNull,
                ["NULLIF"] = TokenType.NullIf,
                ["RANDOM"] = TokenType.Random,
                ["ROUND"] = TokenType.Round,

                // Window functions
                ["OVER"] = TokenType.Over,
                ["PARTITION"] = TokenType.Partition,
                ["WINDOW"] = TokenType.Window,
                ["ROWS"] = TokenType.Rows,
                ["RANGE"] = TokenType.Range,
                ["UNBOUNDED"] = TokenType.Unbounded,
                ["PRECEDING"] = TokenType.Preceding,
                ["FOLLOWING"] = TokenType.Following,
                ["CURRENT"] = TokenType.Current,
                ["ROW"] = TokenType.Row
            };
        }

        /// <summary>
        /// Throws if the tokenizer has been disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(SqlTokenizer));
        }

        /// <summary>
        /// Disposes the tokenizer resources
        /// </summary>
        public void Dispose()
        {
            if (!_disposed)
            {
                _tokens.Clear();
                _errors.Clear();
                _stringBuilder.Clear();
                _disposed = true;
            }
        }
    }
}