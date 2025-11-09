using System;
using System.Collections.Generic;
using System.Linq;

namespace SharpQLite.Parser
{
    /// <summary>
    /// Complete SQL parser engine with expression parsing, operator precedence, and comprehensive error handling.
    /// Uses the tokenizer to parse SQL statements into abstract syntax trees.
    /// </summary>
    public sealed class SqlParserEngine : IDisposable
    {
        private readonly SqlTokenizer _tokenizer;
        private readonly List<SqlParseError> _errors;
        private readonly List<SqlToken> _tokens;
        private int _currentTokenIndex;
        private bool _disposed;

        // Lookahead cache for performance
        private readonly Dictionary<int, SqlToken> _lookaheadCache;
        private int _lookaheadPosition;

        /// <summary>
        /// Gets the parser errors
        /// </summary>
        public IReadOnlyList<SqlParseError> Errors => _errors.AsReadOnly();

        /// <summary>
        /// Gets whether parsing succeeded (no errors)
        /// </summary>
        public bool IsSuccess => _errors.Count == 0;

        /// <summary>
        /// Gets the current token
        /// </summary>
        public SqlToken CurrentToken => PeekToken(0);

        /// <summary>
        /// Gets whether we're at the end of input
        /// </summary>
        public bool IsAtEnd => CurrentToken.Type == TokenType.Eof;

        /// <summary>
        /// Initializes a new SQL parser engine
        /// </summary>
        public SqlParserEngine()
        {
            _tokenizer = new SqlTokenizer();
            _errors = new List<SqlParseError>();
            _tokens = new List<SqlToken>();
            _lookaheadCache = new Dictionary<int, SqlToken>();
            _currentTokenIndex = 0;
            _lookaheadPosition = 0;
        }

        /// <summary>
        /// Parses a SQL statement
        /// </summary>
        /// <param name="sql">The SQL statement to parse</param>
        /// <returns>The parsed statement</returns>
        public SqlStatement Parse(string sql)
        {
            if (string.IsNullOrEmpty(sql))
                throw new ArgumentException("SQL statement cannot be null or empty", nameof(sql));

            return Parse(sql.AsSpan());
        }

        /// <summary>
        /// Parses a SQL statement (Span overload for performance)
        /// </summary>
        /// <param name="sql">The SQL statement to parse</param>
        /// <returns>The parsed statement</returns>
        public SqlStatement Parse(ReadOnlySpan<char> sql)
        {
            ThrowIfDisposed();

            // Reset parser state
            Reset();

            // Tokenize the input
            if (!_tokenizer.Tokenize(sql))
            {
                _errors.AddRange(_tokenizer.Errors);
                return new SqlStatement(StatementType.Unknown, Array.Empty<SqlToken>(), 0, 0);
            }

            _tokens.AddRange(_tokenizer.Tokens);

            // Parse the statement
            return ParseStatement();
        }

        /// <summary>
        /// Parses multiple SQL statements separated by semicolons
        /// </summary>
        /// <param name="sql">The SQL script to parse</param>
        /// <returns>The list of parsed statements</returns>
        public IReadOnlyList<SqlStatement> ParseScript(string sql)
        {
            if (string.IsNullOrEmpty(sql))
                throw new ArgumentException("SQL script cannot be null or empty", nameof(sql));

            return ParseScript(sql.AsSpan());
        }

        /// <summary>
        /// Parses multiple SQL statements separated by semicolons (Span overload)
        /// </summary>
        /// <param name="sql">The SQL script to parse</param>
        /// <returns>The list of parsed statements</returns>
        public IReadOnlyList<SqlStatement> ParseScript(ReadOnlySpan<char> sql)
        {
            ThrowIfDisposed();

            // Reset parser state
            Reset();

            // Tokenize the input
            if (!_tokenizer.Tokenize(sql))
            {
                _errors.AddRange(_tokenizer.Errors);
                return Array.Empty<SqlStatement>();
            }

            _tokens.AddRange(_tokenizer.Tokens);

            var statements = new List<SqlStatement>();

            while (!IsAtEnd)
            {
                var statement = ParseStatement();
                statements.Add(statement);

                // Skip semicolon if present
                if (CurrentToken.Type == TokenType.Semicolon)
                {
                    Advance();
                }
            }

            return statements;
        }

        /// <summary>
        /// Resets the parser state
        /// </summary>
        private void Reset()
        {
            _errors.Clear();
            _tokens.Clear();
            _currentTokenIndex = 0;
            _lookaheadCache.Clear();
            _lookaheadPosition = 0;
        }

        /// <summary>
        /// Parses a single statement
        /// </summary>
        private SqlStatement ParseStatement()
        {
            var startPosition = CurrentToken.Position;

            // Handle EXPLAIN prefix
            var isExplain = Match(TokenType.Explain);
            var isQueryPlan = false;
            if (isExplain && Match(TokenType.Query) && Match(TokenType.Plan))
            {
                isQueryPlan = true;
            }

            SqlStatement statement = CurrentToken.Type switch
            {
                TokenType.Select => ParseSelectStatement(),
                TokenType.Insert => ParseInsertStatement(),
                TokenType.Update => ParseUpdateStatement(),
                TokenType.Delete => ParseDeleteStatement(),
                TokenType.Create => ParseCreateStatement(),
                TokenType.Drop => ParseDropStatement(),
                TokenType.Alter => ParseAlterStatement(),
                TokenType.Begin => ParseBeginTransactionStatement(),
                TokenType.Commit => ParseCommitStatement(),
                TokenType.Rollback => ParseRollbackStatement(),
                TokenType.Savepoint => ParseSavepointStatement(),
                TokenType.Release => ParseReleaseStatement(),
                TokenType.Pragma => ParsePragmaStatement(),
                TokenType.Analyze => ParseAnalyzeStatement(),
                TokenType.Vacuum => ParseVacuumStatement(),
                TokenType.Attach => ParseAttachStatement(),
                TokenType.Detach => ParseDetachStatement(),
                TokenType.Reindex => ParseReindexStatement(),
                _ => throw CreateError($"Unexpected token: {CurrentToken.Text}")
            };

            // Wrap in EXPLAIN if needed
            if (isExplain)
            {
                var endPosition = CurrentToken.Position;
                return new ExplainStatement(statement, isQueryPlan, _tokens.ToList(), startPosition, endPosition);
            }

            return statement;
        }

        /// <summary>
        /// Parses a SELECT statement
        /// </summary>
        private SqlStatement ParseSelectStatement()
        {
            var startPosition = CurrentToken.Position;
            
            // Parse WITH clause (CTEs)
            var commonTableExpressions = ParseWithClause();

            // Parse SELECT expression
            var selectExpression = ParseSelectExpression();

            // Parse compound operators (UNION, INTERSECT, EXCEPT)
            var compoundOperators = ParseCompoundOperators();

            var endPosition = CurrentToken.Position;

            if (commonTableExpressions.Count > 0 || compoundOperators.Count > 0)
            {
                return new SelectStatement(new SelectStatementWithCte(commonTableExpressions, selectExpression, compoundOperators));
            }

            return new SelectStatement(selectExpression, _tokens.ToList(), startPosition, endPosition);
        }

        /// <summary>
        /// Parses a SELECT expression
        /// </summary>
        private SelectExpression ParseSelectExpression()
        {
            Consume(TokenType.Select, "Expected SELECT");
            
            var isDistinct = Match(TokenType.Distinct);
            var isAll = !isDistinct && Match(TokenType.All);

            // Parse select list
            var selectItems = ParseSelectList();

            // Parse FROM clause
            FromClause from = null;
            if (Match(TokenType.From))
            {
                from = ParseFromClause();
            }

            // Parse WHERE clause
            Expression where = null;
            if (Match(TokenType.Where))
            {
                where = ParseExpression();
            }

            // Parse GROUP BY clause
            var groupBy = new List<Expression>();
            if (Match(TokenType.Group))
            {
                Consume(TokenType.By, "Expected BY after GROUP");
                do
                {
                    groupBy.Add(ParseExpression());
                } while (Match(TokenType.Comma));
            }

            // Parse HAVING clause
            Expression having = null;
            if (Match(TokenType.Having))
            {
                having = ParseExpression();
            }

            // Parse ORDER BY clause
            var orderBy = new List<OrderByExpression>();
            if (Match(TokenType.Order))
            {
                Consume(TokenType.By, "Expected BY after ORDER");
                do
                {
                    orderBy.Add(ParseOrderByExpression());
                } while (Match(TokenType.Comma));
            }

            // Parse LIMIT clause
            LimitClause limit = null;
            if (Match(TokenType.Limit))
            {
                var limitExpr = ParseExpression();
                Expression offset = null;
                if (Match(TokenType.Offset))
                {
                    offset = ParseExpression();
                }
                limit = new LimitClause(limitExpr, offset);
            }

            return new SelectExpression(selectItems, from, where, groupBy, having, orderBy, limit, isDistinct, isAll);
        }

        /// <summary>
        /// Parses a SELECT list
        /// </summary>
        private IReadOnlyList<SelectItem> ParseSelectList()
        {
            var selectItems = new List<SelectItem>();

            do
            {
                var expression = ParseExpression();
                string alias = null;

                // Check for alias
                if (Match(TokenType.As))
                {
                    alias = ConsumeIdentifier("Expected column alias");
                }
                else if (IsIdentifier(CurrentToken.Type) && !IsEndOfSelectList())
                {
                    alias = ConsumeIdentifier("Expected column alias");
                }

                selectItems.Add(new SelectItem(expression, alias));
            } while (Match(TokenType.Comma));

            return selectItems;
        }

        /// <summary>
        /// Checks if we're at the end of a SELECT list
        /// </summary>
        private bool IsEndOfSelectList()
        {
            return CurrentToken.Type switch
            {
                TokenType.From => true,
                TokenType.Where => true,
                TokenType.Group => true,
                TokenType.Having => true,
                TokenType.Order => true,
                TokenType.Limit => true,
                TokenType.Union => true,
                TokenType.Semicolon => true,
                TokenType.Eof => true,
                _ => false
            };
        }

        /// <summary>
        /// Parses a FROM clause
        /// </summary>
        private FromClause ParseFromClause()
        {
            var tableSources = new List<TableSource>();

            do
            {
                tableSources.Add(ParseTableSource());

                // Parse joins
                while (IsJoinKeyword(CurrentToken.Type))
                {
                    var join = ParseJoinClause();
                    tableSources.Add(join);
                }
            } while (Match(TokenType.Comma));

            return new FromClause(tableSources);
        }

        /// <summary>
        /// Parses a table source
        /// </summary>
        private TableSource ParseTableSource()
        {
            if (Match(TokenType.LeftParen))
            {
                // Subquery or table function
                if (IsSelectKeyword(PeekToken(1).Type))
                {
                    var subquery = ParseSelectExpression();
                    Consume(TokenType.RightParen, "Expected closing parenthesis");
                    var alias = ParseTableAlias();
                    return new SubqueryTableSource(subquery, alias);
                }
                else
                {
                    // Table function
                    var functionName = ConsumeIdentifier("Expected function name");
                    Consume(TokenType.LeftParen, "Expected opening parenthesis");
                    var args = ParseExpressionList();
                    Consume(TokenType.RightParen, "Expected closing parenthesis");
                    var alias = ParseTableAlias();
                    return new TableFunctionSource(functionName, args, alias);
                }
            }
            else
            {
                // Table reference
                var tableName = ConsumeIdentifier("Expected table name");
                string databaseName = null;
                string schemaName = null;

                // Handle qualified names (database.schema.table)
                if (Match(TokenType.Dot))
                {
                    schemaName = tableName;
                    tableName = ConsumeIdentifier("Expected table name");
                    
                    if (Match(TokenType.Dot))
                    {
                        databaseName = schemaName;
                        schemaName = tableName;
                        tableName = ConsumeIdentifier("Expected table name");
                    }
                }

                var alias = ParseTableAlias();
                return new TableReference(tableName, alias, databaseName, schemaName);
            }
        }

        /// <summary>
        /// Parses a table alias
        /// </summary>
        private string ParseTableAlias()
        {
            if (Match(TokenType.As))
            {
                return ConsumeIdentifier("Expected table alias");
            }
            else if (IsIdentifier(CurrentToken.Type) && !IsJoinKeyword(CurrentToken.Type))
            {
                return Advance().Text;
            }

            return null;
        }

        /// <summary>
        /// Checks if a token type is a join keyword
        /// </summary>
        private bool IsJoinKeyword(TokenType type)
        {
            return type switch
            {
                TokenType.Join => true,
                TokenType.Inner => true,
                TokenType.Left => true,
                TokenType.Right => true,
                TokenType.Full => true,
                TokenType.Cross => true,
                TokenType.Natural => true,
                TokenType.Outer => true,
                _ => false
            };
        }

        /// <summary>
        /// Checks if a token type is a SELECT keyword
        /// </summary>
        private bool IsSelectKeyword(TokenType type)
        {
            return type switch
            {
                TokenType.Select => true,
                TokenType.With => true,
                TokenType.Values => true,
                _ => false
            };
        }

        /// <summary>
        /// Parses a join clause
        /// </summary>
        private JoinTableSource ParseJoinClause()
        {
            var joinType = ParseJoinType();
            
            Consume(TokenType.Join, "Expected JOIN");
            var right = ParseTableSource();

            Expression onCondition = null;
            IReadOnlyList<string> usingColumns = null;

            if (Match(TokenType.On))
            {
                onCondition = ParseExpression();
            }
            else if (Match(TokenType.Using))
            {
                Consume(TokenType.LeftParen, "Expected opening parenthesis");
                usingColumns = ParseIdentifierList();
                Consume(TokenType.RightParen, "Expected closing parenthesis");
            }

            return new JoinTableSource(null, joinType, right, onCondition, usingColumns);
        }

        /// <summary>
        /// Parses join type
        /// </summary>
        private JoinType ParseJoinType()
        {
            var isNatural = Match(TokenType.Natural);
            var isLeft = Match(TokenType.Left);
            var isRight = Match(TokenType.Right);
            var isFull = Match(TokenType.Full);
            var isInner = Match(TokenType.Inner);
            var isCross = Match(TokenType.Cross);
            var isOuter = Match(TokenType.Outer);

            return (isNatural, isLeft, isRight, isFull, isInner, isCross) switch
            {
                (true, _, _, _, _, _) => JoinType.Natural,
                (_, true, _, _, _, _) => JoinType.Left,
                (_, _, true, _, _, _) => JoinType.Right,
                (_, _, _, true, _, _) => JoinType.Full,
                (_, _, _, _, true, _) => JoinType.Inner,
                (_, _, _, _, _, true) => JoinType.Cross,
                _ => JoinType.Inner
            };
        }

        /// <summary>
        /// Parses compound operators (UNION, INTERSECT, EXCEPT)
        /// </summary>
        private IReadOnlyList<CompoundOperator> ParseCompoundOperators()
        {
            var operators = new List<CompoundOperator>();

            while (CurrentToken.Type == TokenType.Union || 
                   CurrentToken.Type == TokenType.Intersect || 
                   CurrentToken.Type == TokenType.Except)
            {
                var opType = Advance().Type;
                var isAll = Match(TokenType.All);
                var selectExpr = ParseSelectExpression();
                operators.Add(new CompoundOperator(opType, selectExpr, isAll));
            }

            return operators;
        }

        /// <summary>
        /// Parses WITH clause (CTEs)
        /// </summary>
        private IReadOnlyList<CommonTableExpression> ParseWithClause()
        {
            var ctes = new List<CommonTableExpression>();

            if (Match(TokenType.With))
            {
                var isRecursive = Match(TokenType.Recursive);
                
                do
                {
                    var name = ConsumeIdentifier("Expected CTE name");
                    IReadOnlyList<string> columnNames = null;

                    // Parse column list if present
                    if (Match(TokenType.LeftParen))
                    {
                        columnNames = ParseIdentifierList();
                        Consume(TokenType.RightParen, "Expected closing parenthesis");
                    }

                    Consume(TokenType.As, "Expected AS");
                    Consume(TokenType.LeftParen, "Expected opening parenthesis");
                    var query = ParseSelectExpression();
                    Consume(TokenType.RightParen, "Expected closing parenthesis");

                    ctes.Add(new CommonTableExpression(name, query, columnNames, isRecursive));
                } while (Match(TokenType.Comma));
            }

            return ctes;
        }

        /// <summary>
        /// Parses an ORDER BY expression
        /// </summary>
        private OrderByExpression ParseOrderByExpression()
        {
            var expression = ParseExpression();
            var order = SortOrder.Ascending;
            var nullOrder = NullOrder.Last;

            if (Match(TokenType.Asc) || Match(TokenType.Ascending))
            {
                order = SortOrder.Ascending;
            }
            else if (Match(TokenType.Desc) || Match(TokenType.Descending))
            {
                order = SortOrder.Descending;
            }

            if (Match(TokenType.Nulls))
            {
                if (Match(TokenType.First))
                {
                    nullOrder = NullOrder.First;
                }
                else if (Match(TokenType.Last))
                {
                    nullOrder = NullOrder.Last;
                }
            }

            return new OrderByExpression(expression, order, nullOrder);
        }

        /// <summary>
        /// Parses an expression with proper operator precedence
        /// </summary>
        private Expression ParseExpression()
        {
            return ParseOrExpression();
        }

        /// <summary>
        /// Parses OR expressions (lowest precedence)
        /// </summary>
        private Expression ParseOrExpression()
        {
            var left = ParseAndExpression();

            while (Match(TokenType.Or))
            {
                var op = PreviousToken();
                var right = ParseAndExpression();
                left = new BinaryExpression(left, op.Type, right, left.StartPosition, right.EndPosition);
            }

            return left;
        }

        /// <summary>
        /// Parses AND expressions
        /// </summary>
        private Expression ParseAndExpression()
        {
            var left = ParseNotExpression();

            while (Match(TokenType.And))
            {
                var op = PreviousToken();
                var right = ParseNotExpression();
                left = new BinaryExpression(left, op.Type, right, left.StartPosition, right.EndPosition);
            }

            return left;
        }

        /// <summary>
        /// Parses NOT expressions
        /// </summary>
        private Expression ParseNotExpression()
        {
            if (Match(TokenType.Not))
            {
                var op = PreviousToken();
                var operand = ParseComparisonExpression();
                return new UnaryExpression(op.Type, operand, op.Position, operand.EndPosition);
            }

            return ParseComparisonExpression();
        }

        /// <summary>
        /// Parses comparison expressions (=, !=, &lt;, &gt;, &lt;=, &gt;=, LIKE, GLOB, REGEXP, MATCH, IS, IN, BETWEEN, EXISTS)
        /// </summary>
        private Expression ParseComparisonExpression()
        {
            var left = ParseAdditiveExpression();

            while (IsComparisonOperator(CurrentToken.Type))
            {
                var op = Advance();
                
                if (op.Type == TokenType.Is)
                {
                    var isNot = Match(TokenType.Not);
                    var right = ParseAdditiveExpression();
                    left = new BinaryExpression(left, isNot ? TokenType.NotEqual : TokenType.Equal, right, left.StartPosition, right.EndPosition);
                }
                else if (op.Type == TokenType.In)
                {
                    if (Match(TokenType.LeftParen))
                    {
                        var values = ParseExpressionList();
                        Consume(TokenType.RightParen, "Expected closing parenthesis");
                        left = new BinaryExpression(left, TokenType.In, new ValueListExpression(values, op.Position, CurrentToken.Position), left.StartPosition, CurrentToken.Position);
                    }
                    else
                    {
                        // Table name in IN clause
                        var tableName = ConsumeIdentifier("Expected table name");
                        left = new BinaryExpression(left, TokenType.In, new ColumnExpression(tableName, null, op.Position, CurrentToken.Position), left.StartPosition, CurrentToken.Position);
                    }
                }
                else if (op.Type == TokenType.Between)
                {
                    var lower = ParseAdditiveExpression();
                    Consume(TokenType.And, "Expected AND in BETWEEN clause");
                    var upper = ParseAdditiveExpression();
                    left = new BetweenExpression(left, lower, upper, false);
                }
                else if (op.Type == TokenType.Like)
                {
                    var pattern = ParseAdditiveExpression();
                    string escape = null;
                    if (Match(TokenType.Escape))
                    {
                        escape = ConsumeString("Expected escape character");
                    }
                    left = new LikeExpression(left, pattern, escape, false);
                }
                else if (op.Type == TokenType.Exists)
                {
                    // EXISTS should be parsed as unary operator in ParseUnaryExpression
                    throw CreateError("EXISTS must be preceded by NOT or used in a WHERE clause");
                }
                else
                {
                    var right = ParseAdditiveExpression();
                    left = new BinaryExpression(left, op.Type, right, left.StartPosition, right.EndPosition);
                }
            }

            return left;
        }

        /// <summary>
        /// Checks if a token type is a comparison operator
        /// </summary>
        private bool IsComparisonOperator(TokenType type)
        {
            return type switch
            {
                TokenType.Equal => true,
                TokenType.NotEqual => true,
                TokenType.LessThan => true,
                TokenType.GreaterThan => true,
                TokenType.LessThanOrEqual => true,
                TokenType.GreaterThanOrEqual => true,
                TokenType.Like => true,
                TokenType.Glob => true,
                TokenType.Regexp => true,
                TokenType.Match => true,
                TokenType.Is => true,
                TokenType.In => true,
                TokenType.Between => true,
                _ => false
            };
        }

        /// <summary>
        /// Parses additive expressions (+, -, ||)
        /// </summary>
        private Expression ParseAdditiveExpression()
        {
            var left = ParseMultiplicativeExpression();

            while (CurrentToken.Type == TokenType.Plus || 
                   CurrentToken.Type == TokenType.Minus || 
                   CurrentToken.Type == TokenType.Concat)
            {
                var op = Advance();
                var right = ParseMultiplicativeExpression();
                left = new BinaryExpression(left, op.Type, right, left.StartPosition, right.EndPosition);
            }

            return left;
        }

        /// <summary>
        /// Parses multiplicative expressions (*, /, %)
        /// </summary>
        private Expression ParseMultiplicativeExpression()
        {
            var left = ParseUnaryExpression();

            while (CurrentToken.Type == TokenType.Asterisk || 
                   CurrentToken.Type == TokenType.Slash || 
                   CurrentToken.Type == TokenType.Percent)
            {
                var op = Advance();
                var right = ParseUnaryExpression();
                left = new BinaryExpression(left, op.Type, right, left.StartPosition, right.EndPosition);
            }

            return left;
        }

        /// <summary>
        /// Parses unary expressions (NOT, -, +, ~, EXISTS)
        /// </summary>
        private Expression ParseUnaryExpression()
        {
            if (CurrentToken.Type == TokenType.Not || 
                CurrentToken.Type == TokenType.Minus || 
                CurrentToken.Type == TokenType.Plus || 
                CurrentToken.Type == TokenType.Tilde ||
                CurrentToken.Type == TokenType.Exists)
            {
                var op = Advance();
                var operand = ParseUnaryExpression();
                
                if (op.Type == TokenType.Exists)
                {
                    return new ExistsExpression(operand as SelectExpression, false);
                }
                
                return new UnaryExpression(op.Type, operand, op.Position, operand.EndPosition);
            }

            return ParsePrimaryExpression();
        }

        /// <summary>
        /// Parses primary expressions (literals, identifiers, function calls, subqueries, parenthesized expressions)
        /// </summary>
        private Expression ParsePrimaryExpression()
        {
            if (Match(TokenType.LeftParen))
            {
                // Parenthesized expression or subquery
                if (IsSelectKeyword(CurrentToken.Type))
                {
                    var subquery = ParseSelectExpression();
                    Consume(TokenType.RightParen, "Expected closing parenthesis");
                    return new SubqueryExpression(subquery);
                }
                else
                {
                    var expr = ParseExpression();
                    Consume(TokenType.RightParen, "Expected closing parenthesis");
                    return expr;
                }
            }

            if (CurrentToken.Type == TokenType.String)
            {
                var token = Advance();
                return new LiteralExpression(token.Text, DataType.Text, token.Position, token.Position + token.Text.Length);
            }

            if (CurrentToken.Type == TokenType.Number)
            {
                var token = Advance();
                if (token.Text.Contains('.') || token.Text.Contains('e') || token.Text.Contains('E'))
                {
                    if (double.TryParse(token.Text, out var realValue))
                    {
                        return new LiteralExpression(realValue, DataType.Real, token.Position, token.Position + token.Text.Length);
                    }
                }
                else
                {
                    if (long.TryParse(token.Text, out var intValue))
                    {
                        return new LiteralExpression(intValue, DataType.Integer, token.Position, token.Position + token.Text.Length);
                    }
                }
                throw CreateError($"Invalid numeric literal: {token.Text}");
            }

            if (CurrentToken.Type == TokenType.Null)
            {
                var token = Advance();
                return new LiteralExpression(null, DataType.Null, token.Position, token.Position + 4);
            }

            if (CurrentToken.Type == TokenType.Question)
            {
                var token = Advance();
                return new ParameterExpression(0, token.Position, token.Position + 1);
            }

            if (CurrentToken.Type == TokenType.Colon || CurrentToken.Type == TokenType.At)
            {
                var token = Advance();
                var name = ConsumeIdentifier("Expected parameter name");
                return new ParameterExpression(name, token.Position, CurrentToken.Position);
            }

            if (CurrentToken.Type == TokenType.Case)
            {
                return ParseCaseExpression();
            }

            if (IsIdentifier(CurrentToken.Type))
            {
                var identifier = Advance().Text;
                
                // Check if it's a function call
                if (Match(TokenType.LeftParen))
                {
                    var args = new List<Expression>();
                    
                    if (!Match(TokenType.RightParen))
                    {
                        do
                        {
                            args.Add(ParseExpression());
                        } while (Match(TokenType.Comma));
                        Consume(TokenType.RightParen, "Expected closing parenthesis");
                    }

                    // Check for window functions
                    WindowClause windowClause = null;
                    if (Match(TokenType.Over))
                    {
                        windowClause = ParseWindowClause();
                    }

                    var isAggregate = IsAggregateFunction(identifier);
                    var isWindow = windowClause != null || IsWindowFunction(identifier);

                    return new FunctionExpression(identifier, args, isAggregate, isWindow, windowClause);
                }

                // Check for qualified column name
                if (Match(TokenType.Dot))
                {
                    var columnName = ConsumeIdentifier("Expected column name");
                    return new ColumnExpression(identifier, columnName, PreviousToken(2).Position, CurrentToken.Position);
                }

                // Just a column name
                return new ColumnExpression(null, identifier, PreviousToken().Position, CurrentToken.Position);
            }

            throw CreateError($"Unexpected token: {CurrentToken.Text}");
        }

        /// <summary>
        /// Parses a CASE expression
        /// </summary>
        private Expression ParseCaseExpression()
        {
            var startPos = PreviousToken().Position;
            
            Consume(TokenType.Case, "Expected CASE");
            
            Expression caseExpr = null;
            if (CurrentToken.Type != TokenType.When)
            {
                caseExpr = ParseExpression();
            }

            var whenThenClauses = new List<WhenThenClause>();
            
            while (Match(TokenType.When))
            {
                var when = ParseExpression();
                Consume(TokenType.Then, "Expected THEN");
                var then = ParseExpression();
                whenThenClauses.Add(new WhenThenClause(when, then));
            }

            Expression elseClause = null;
            if (Match(TokenType.Else))
            {
                elseClause = ParseExpression();
            }

            Consume(TokenType.End, "Expected END");
            var endPos = CurrentToken.Position;

            return new CaseExpression(caseExpr, whenThenClauses, elseClause);
        }

        /// <summary>
        /// Parses a window clause
        /// </summary>
        private WindowClause ParseWindowClause()
        {
            Expression partitionBy = null;
            List<Expression> partitionByList = null;
            
            if (Match(TokenType.Partition))
            {
                Consume(TokenType.By, "Expected BY");
                partitionByList = new List<Expression>();
                do
                {
                    partitionByList.Add(ParseExpression());
                } while (Match(TokenType.Comma));
            }

            List<OrderByExpression> orderBy = null;
            if (Match(TokenType.Order))
            {
                Consume(TokenType.By, "Expected BY");
                orderBy = new List<OrderByExpression>();
                do
                {
                    orderBy.Add(ParseOrderByExpression());
                } while (Match(TokenType.Comma));
            }

            WindowFrame frame = null;
            if (Match(TokenType.Rows) || Match(TokenType.Range))
            {
                var units = PreviousToken().Type;
                frame = ParseWindowFrame(units);
            }

            return new WindowClause(partitionByList ?? Array.Empty<Expression>(), orderBy ?? Array.Empty<OrderByExpression>(), frame);
        }

        /// <summary>
        /// Parses a window frame
        /// </summary>
        private WindowFrame ParseWindowFrame(TokenType units)
        {
            if (Match(TokenType.Between))
            {
                var start = ParseFrameBoundary();
                Consume(TokenType.And, "Expected AND");
                var end = ParseFrameBoundary();
                return new WindowFrame(units, start, end);
            }
            else
            {
                var start = ParseFrameBoundary();
                return new WindowFrame(units, start);
            }
        }

        /// <summary>
        /// Parses a frame boundary
        /// </summary>
        private FrameBoundary ParseFrameBoundary()
        {
            if (Match(TokenType.Unbounded))
            {
                Consume(TokenType.Preceding, "Expected PRECEDING");
                return new FrameBoundary(TokenType.Unbounded);
            }
            else if (Match(TokenType.Current))
            {
                Consume(TokenType.Row, "Expected ROW");
                return new FrameBoundary(TokenType.Current);
            }
            else
            {
                var expr = ParseExpression();
                if (Match(TokenType.Preceding))
                {
                    return new FrameBoundary(TokenType.Preceding, expr);
                }
                else if (Match(TokenType.Following))
                {
                    return new FrameBoundary(TokenType.Following, expr);
                }
                else
                {
                    return new FrameBoundary(TokenType.Current, expr);
                }
            }
        }

        /// <summary>
        /// Parses an expression list
        /// </summary>
        private IReadOnlyList<Expression> ParseExpressionList()
        {
            var expressions = new List<Expression>();
            
            if (CurrentToken.Type != TokenType.RightParen)
            {
                do
                {
                    expressions.Add(ParseExpression());
                } while (Match(TokenType.Comma));
            }

            return expressions;
        }

        /// <summary>
        /// Parses an identifier list
        /// </summary>
        private IReadOnlyList<string> ParseIdentifierList()
        {
            var identifiers = new List<string>();
            
            if (CurrentToken.Type != TokenType.RightParen)
            {
                do
                {
                    identifiers.Add(ConsumeIdentifier("Expected identifier"));
                } while (Match(TokenType.Comma));
            }

            return identifiers;
        }

        // DML statement parsers
        private SqlStatement ParseInsertStatement()
        {
            var startPos = CurrentToken.Position;
            Consume(TokenType.Insert, "Expected INSERT");
            Consume(TokenType.Into, "Expected INTO");
            
            var tableName = ConsumeIdentifier("Expected table name");
            
            // Parse column list
            IReadOnlyList<string> columns = Array.Empty<string>();
            if (Match(TokenType.LeftParen))
            {
                columns = ParseIdentifierList();
                Consume(TokenType.RightParen, "Expected closing parenthesis");
            }

            InsertSource source;
            
            if (Match(TokenType.Values))
            {
                var rows = new List<List<Expression>>();
                do
                {
                    Consume(TokenType.LeftParen, "Expected opening parenthesis");
                    var values = new List<Expression>();
                    if (CurrentToken.Type != TokenType.RightParen)
                    {
                        do
                        {
                            values.Add(ParseExpression());
                        } while (Match(TokenType.Comma));
                    }
                    Consume(TokenType.RightParen, "Expected closing parenthesis");
                    rows.Add(values);
                } while (Match(TokenType.Comma));
                
                source = new ValuesInsertSource(rows.Select(r => r.AsReadOnly()).ToList().AsReadOnly());
            }
            else if (IsSelectKeyword(CurrentToken.Type))
            {
                var selectExpr = ParseSelectExpression();
                source = new SelectInsertSource(selectExpr);
            }
            else
            {
                throw CreateError("Expected VALUES or SELECT after INSERT INTO");
            }

            var endPos = CurrentToken.Position;
            return new InsertStatement(tableName, columns, source, _tokens.ToList(), startPos, endPos);
        }

        private SqlStatement ParseUpdateStatement()
        {
            var startPos = CurrentToken.Position;
            Consume(TokenType.Update, "Expected UPDATE");
            
            var tableName = ConsumeIdentifier("Expected table name");
            Consume(TokenType.Set, "Expected SET");
            
            var assignments = new List<Assignment>();
            do
            {
                var column = ConsumeIdentifier("Expected column name");
                Consume(TokenType.Equal, "Expected =");
                var value = ParseExpression();
                assignments.Add(new Assignment(column, value));
            } while (Match(TokenType.Comma));

            Expression where = null;
            if (Match(TokenType.Where))
            {
                where = ParseExpression();
            }

            var endPos = CurrentToken.Position;
            return new UpdateStatement(tableName, assignments, where, _tokens.ToList(), startPos, endPos);
        }

        private SqlStatement ParseDeleteStatement()
        {
            var startPos = CurrentToken.Position;
            Consume(TokenType.Delete, "Expected DELETE");
            Consume(TokenType.From, "Expected FROM");
            
            var tableName = ConsumeIdentifier("Expected table name");

            Expression where = null;
            if (Match(TokenType.Where))
            {
                where = ParseExpression();
            }

            var endPos = CurrentToken.Position;
            return new DeleteStatement(tableName, where, _tokens.ToList(), startPos, endPos);
        }

        // DDL statement parsers (simplified for now)
        private SqlStatement ParseCreateStatement()
        {
            var startPos = CurrentToken.Position;
            Consume(TokenType.Create, "Expected CREATE");

            // Handle different CREATE statements
            if (Match(TokenType.Table))
            {
                return ParseCreateTableStatement(startPos);
            }
            else if (Match(TokenType.Index))
            {
                return ParseCreateIndexStatement(startPos);
            }
            else if (Match(TokenType.View))
            {
                return ParseCreateViewStatement(startPos);
            }
            else if (Match(TokenType.Trigger))
            {
                return ParseCreateTriggerStatement(startPos);
            }
            else
            {
                throw CreateError($"Unsupported CREATE statement type");
            }
        }

        private SqlStatement ParseCreateTableStatement(int startPos)
        {
            // TODO: Implement full CREATE TABLE parsing
            throw CreateError("CREATE TABLE parsing not yet implemented");
        }

        private SqlStatement ParseCreateIndexStatement(int startPos)
        {
            // TODO: Implement CREATE INDEX parsing
            throw CreateError("CREATE INDEX parsing not yet implemented");
        }

        private SqlStatement ParseCreateViewStatement(int startPos)
        {
            // TODO: Implement CREATE VIEW parsing
            throw CreateError("CREATE VIEW parsing not yet implemented");
        }

        private SqlStatement ParseCreateTriggerStatement(int startPos)
        {
            // TODO: Implement CREATE TRIGGER parsing
            throw CreateError("CREATE TRIGGER parsing not yet implemented");
        }

        private SqlStatement ParseDropStatement()
        {
            // TODO: Implement DROP statements
            throw CreateError("DROP statement parsing not yet implemented");
        }

        private SqlStatement ParseAlterStatement()
        {
            // TODO: Implement ALTER statements
            throw CreateError("ALTER statement parsing not yet implemented");
        }

        private SqlStatement ParseBeginTransactionStatement()
        {
            var startPos = CurrentToken.Position;
            Consume(TokenType.Begin, "Expected BEGIN");
            
            var transactionType = TransactionType.None;
            if (Match(TokenType.Deferred))
            {
                transactionType = TransactionType.Deferred;
            }
            else if (Match(TokenType.Immediate))
            {
                transactionType = TransactionType.Immediate;
            }
            else if (Match(TokenType.Exclusive))
            {
                transactionType = TransactionType.Exclusive;
            }

            if (Match(TokenType.Transaction))
            {
                // Transaction keyword is optional
            }

            var endPos = CurrentToken.Position;
            return new BeginTransactionStatement(transactionType, null, _tokens.ToList(), startPos, endPos);
        }

        private SqlStatement ParseCommitStatement()
        {
            var startPos = CurrentToken.Position;
            Consume(TokenType.Commit, "Expected COMMIT");
            
            if (Match(TokenType.Transaction))
            {
                // Transaction keyword is optional
            }

            var endPos = CurrentToken.Position;
            return new CommitStatement(null, _tokens.ToList(), startPos, endPos);
        }

        private SqlStatement ParseRollbackStatement()
        {
            var startPos = CurrentToken.Position;
            Consume(TokenType.Rollback, "Expected ROLLBACK");
            
            if (Match(TokenType.Transaction))
            {
                // Transaction keyword is optional
            }

            var endPos = CurrentToken.Position;
            return new RollbackStatement(null, null, false, _tokens.ToList(), startPos, endPos);
        }

        private SqlStatement ParseSavepointStatement()
        {
            var startPos = CurrentToken.Position;
            Consume(TokenType.Savepoint, "Expected SAVEPOINT");
            var name = ConsumeIdentifier("Expected savepoint name");
            var endPos = CurrentToken.Position;
            return new SavepointStatement(name, _tokens.ToList(), startPos, endPos);
        }

        private SqlStatement ParseReleaseStatement()
        {
            var startPos = CurrentToken.Position;
            Consume(TokenType.Release, "Expected RELEASE");
            var name = ConsumeIdentifier("Expected savepoint name");
            var endPos = CurrentToken.Position;
            return new ReleaseStatement(name, _tokens.ToList(), startPos, endPos);
        }

        private SqlStatement ParsePragmaStatement()
        {
            var startPos = CurrentToken.Position;
            Consume(TokenType.Pragma, "Expected PRAGMA");
            
            var pragmaName = ConsumeIdentifier("Expected pragma name");
            
            Expression value = null;
            if (Match(TokenType.Equal) || Match(TokenType.LeftParen))
            {
                value = ParseExpression();
                if (PreviousToken().Type == TokenType.LeftParen)
                {
                    Consume(TokenType.RightParen, "Expected closing parenthesis");
                }
            }

            var endPos = CurrentToken.Position;
            return new PragmaStatement(pragmaName, value, null, _tokens.ToList(), startPos, endPos);
        }

        private SqlStatement ParseAnalyzeStatement()
        {
            // TODO: Implement ANALYZE parsing
            throw CreateError("ANALYZE parsing not yet implemented");
        }

        private SqlStatement ParseVacuumStatement()
        {
            // TODO: Implement VACUUM parsing
            throw CreateError("VACUUM parsing not yet implemented");
        }

        private SqlStatement ParseAttachStatement()
        {
            // TODO: Implement ATTACH parsing
            throw CreateError("ATTACH parsing not yet implemented");
        }

        private SqlStatement ParseDetachStatement()
        {
            // TODO: Implement DETACH parsing
            throw CreateError("DETACH parsing not yet implemented");
        }

        private SqlStatement ParseReindexStatement()
        {
            // TODO: Implement REINDEX parsing
            throw CreateError("REINDEX parsing not yet implemented");
        }

        // Helper methods

        /// <summary>
        /// Checks if a token type is an identifier
        /// </summary>
        private bool IsIdentifier(TokenType type)
        {
            return type == TokenType.Identifier || IsKeyword(type);
        }

        /// <summary>
        /// Checks if a token type is a keyword
        /// </summary>
        private bool IsKeyword(TokenType type)
        {
            return type != TokenType.Eof && type != TokenType.String && type != TokenType.Number && 
                   !IsOperator(type) && !IsPunctuation(type);
        }

        /// <summary>
        /// Checks if a token type is an operator
        /// </summary>
        private bool IsOperator(TokenType type)
        {
            return type switch
            {
                TokenType.Equal => true,
                TokenType.NotEqual => true,
                TokenType.LessThan => true,
                TokenType.GreaterThan => true,
                TokenType.LessThanOrEqual => true,
                TokenType.GreaterThanOrEqual => true,
                TokenType.Plus => true,
                TokenType.Minus => true,
                TokenType.Asterisk => true,
                TokenType.Slash => true,
                TokenType.Percent => true,
                TokenType.Concat => true,
                TokenType.And => true,
                TokenType.Or => true,
                TokenType.Not => true,
                _ => false
            };
        }

        /// <summary>
        /// Checks if a token type is punctuation
        /// </summary>
        private bool IsPunctuation(TokenType type)
        {
            return type switch
            {
                TokenType.LeftParen => true,
                TokenType.RightParen => true,
                TokenType.Comma => true,
                TokenType.Semicolon => true,
                TokenType.Dot => true,
                _ => false
            };
        }

        /// <summary>
        /// Checks if a function is an aggregate function
        /// </summary>
        private bool IsAggregateFunction(string functionName)
        {
            return functionName.ToUpperInvariant() switch
            {
                "COUNT" => true,
                "SUM" => true,
                "AVG" => true,
                "MIN" => true,
                "MAX" => true,
                "TOTAL" => true,
                "GROUP_CONCAT" => true,
                _ => false
            };
        }

        /// <summary>
        /// Checks if a function is a window function
        /// </summary>
        private bool IsWindowFunction(string functionName)
        {
            return functionName.ToUpperInvariant() switch
            {
                "ROW_NUMBER" => true,
                "RANK" => true,
                "DENSE_RANK" => true,
                "PERCENT_RANK" => true,
                "CUME_DIST" => true,
                "NTILE" => true,
                "LAG" => true,
                "LEAD" => true,
                "FIRST_VALUE" => true,
                "LAST_VALUE" => true,
                "NTH_VALUE" => true,
                _ => false
            };
        }

        /// <summary>
        /// Advances to the next token
        /// </summary>
        private SqlToken Advance()
        {
            if (!IsAtEnd)
                _currentTokenIndex++;
            return PreviousToken();
        }

        /// <summary>
        /// Checks if the current token matches the expected type and advances if it does
        /// </summary>
        private bool Match(TokenType expected)
        {
            if (CurrentToken.Type == expected)
            {
                Advance();
                return true;
            }
            return false;
        }

        /// <summary>
        /// Consumes a token of the expected type or throws an error
        /// </summary>
        private SqlToken Consume(TokenType expected, string message)
        {
            if (CurrentToken.Type == expected)
                return Advance();
            
            throw CreateError(message);
        }

        /// <summary>
        /// Consumes an identifier or throws an error
        /// </summary>
        private string ConsumeIdentifier(string message)
        {
            if (IsIdentifier(CurrentToken.Type))
                return Advance().Text;
            
            throw CreateError(message);
        }

        /// <summary>
        /// Consumes a string literal or throws an error
        /// </summary>
        private string ConsumeString(string message)
        {
            if (CurrentToken.Type == TokenType.String)
                return Advance().Text;
            
            throw CreateError(message);
        }

        /// <summary>
        /// Gets the previous token
        /// </summary>
        private SqlToken PreviousToken()
        {
            return _currentTokenIndex > 0 ? _tokens[_currentTokenIndex - 1] : SqlToken.Eof();
        }

        /// <summary>
        /// Gets the token at a specific offset from current
        /// </summary>
        private SqlToken PreviousToken(int offset)
        {
            var index = _currentTokenIndex - offset - 1;
            return index >= 0 ? _tokens[index] : SqlToken.Eof();
        }

        /// <summary>
        /// Peeks at a token with lookahead support and caching
        /// </summary>
        private SqlToken PeekToken(int offset)
        {
            var index = _currentTokenIndex + offset;
            
            if (index >= _tokens.Count)
                return SqlToken.Eof();

            // Use cache for performance
            if (_lookaheadCache.TryGetValue(index, out var cached))
                return cached;

            var token = _tokens[index];
            _lookaheadCache[index] = token;
            return token;
        }

        /// <summary>
        /// Creates a parse error
        /// </summary>
        private Exception CreateError(string message)
        {
            var error = new SqlParseError(ParseErrorType.InvalidSyntax, message, 
                CurrentToken.Line, CurrentToken.Column, CurrentToken.Position);
            _errors.Add(error);
            return new InvalidOperationException(error.ToString());
        }

        /// <summary>
        /// Throws if the parser has been disposed
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
                throw new ObjectDisposedException(nameof(SqlParserEngine));
        }

        /// <summary>
        /// Disposes the parser resources
        /// </summary>
        public void Dispose()
        {
            if (!_disposed)
            {
                _tokenizer?.Dispose();
                _errors.Clear();
                _tokens.Clear();
                _lookaheadCache.Clear();
                _disposed = true;
            }
        }
    }
}