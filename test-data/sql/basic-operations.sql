-- Basic SQLite operations test script
-- Used for compatibility testing between C# and C implementations

-- Create tables
CREATE TABLE users (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    username TEXT UNIQUE NOT NULL,
    email TEXT UNIQUE NOT NULL,
    first_name TEXT,
    last_name TEXT,
    birth_date DATE,
    is_active BOOLEAN DEFAULT 1,
    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    updated_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE posts (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    user_id INTEGER NOT NULL,
    title TEXT NOT NULL,
    content TEXT,
    published BOOLEAN DEFAULT 0,
    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    updated_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE CASCADE
);

CREATE TABLE comments (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    post_id INTEGER NOT NULL,
    user_id INTEGER NOT NULL,
    content TEXT NOT NULL,
    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (post_id) REFERENCES posts(id) ON DELETE CASCADE,
    FOREIGN KEY (user_id) REFERENCES users(id) ON DELETE CASCADE
);

-- Insert test data
INSERT INTO users (username, email, first_name, last_name, birth_date) VALUES
    ('john_doe', 'john@example.com', 'John', 'Doe', '1990-01-15'),
    ('jane_smith', 'jane@example.com', 'Jane', 'Smith', '1985-05-22'),
    ('bob_wilson', 'bob@example.com', 'Bob', 'Wilson', '1978-11-30'),
    ('alice_brown', 'alice@example.com', 'Alice', 'Brown', '1992-07-08'),
    ('charlie_davis', 'charlie@example.com', 'Charlie', 'Davis', '1988-03-25');

INSERT INTO posts (user_id, title, content, published) VALUES
    (1, 'First Post', 'This is my first blog post. Hello world!', 1),
    (2, 'Technology Trends', 'Latest trends in technology and software development.', 1),
    (3, 'Travel Adventures', 'My recent travel adventures around the world.', 0),
    (1, 'Programming Tips', 'Useful programming tips and tricks.', 1),
    (4, 'Recipe Share', 'My favorite recipe to share with everyone.', 1);

INSERT INTO comments (post_id, user_id, content) VALUES
    (1, 2, 'Great first post! Welcome to blogging.'),
    (1, 3, 'Looking forward to more content from you.'),
    (2, 1, 'Thanks for sharing these insights.'),
    (2, 4, 'Very informative article on tech trends.'),
    (3, 2, 'Sounds like an amazing trip!'),
    (4, 5, 'These tips are really helpful, thank you.'),
    (5, 1, 'I will definitely try this recipe!'),
    (5, 3, 'Can''t wait to see more recipes.');

-- Create indexes for performance testing
CREATE INDEX idx_users_username ON users(username);
CREATE INDEX idx_users_email ON users(email);
CREATE INDEX idx_posts_user_id ON posts(user_id);
CREATE INDEX idx_posts_published ON posts(published);
CREATE INDEX idx_comments_post_id ON comments(post_id);
CREATE INDEX idx_comments_user_id ON comments(user_id);

-- Test queries for validation
SELECT COUNT(*) as user_count FROM users;
SELECT COUNT(*) as post_count FROM posts;
SELECT COUNT(*) as comment_count FROM comments;

SELECT u.username, COUNT(p.id) as post_count
FROM users u
LEFT JOIN posts p ON u.id = p.user_id
GROUP BY u.id, u.username
ORDER BY post_count DESC;

SELECT p.title, COUNT(c.id) as comment_count
FROM posts p
LEFT JOIN comments c ON p.id = c.post_id
GROUP BY p.id, p.title
ORDER BY comment_count DESC;

-- Test transactions
BEGIN TRANSACTION;
INSERT INTO users (username, email, first_name, last_name)
VALUES ('new_user', 'newuser@example.com', 'New', 'User');
INSERT INTO posts (user_id, title, content, published)
VALUES (6, 'New User Post', 'First post from new user', 1);
COMMIT;

-- Test error handling (should fail due to foreign key constraint)
-- This is intentionally commented out as it would fail
-- INSERT INTO comments (post_id, user_id, content) VALUES (999, 1, 'This should fail');

-- Test PRAGMA settings
PRAGMA foreign_keys = ON;
PRAGMA journal_mode = WAL;
PRAGMA synchronous = NORMAL;
PRAGMA cache_size = 2000;

-- Test data types
CREATE TABLE type_tests (
    id INTEGER PRIMARY KEY,
    text_value TEXT,
    integer_value INTEGER,
    real_value REAL,
    blob_value BLOB,
    null_value TEXT,
    boolean_value BOOLEAN
);

INSERT INTO type_tests VALUES
    (1, 'hello', 42, 3.14159, x'48656c6c6f', NULL, 1),
    (2, '', -42, -3.14159, x'', '', 0),
    (3, '中文', 2147483647, 123456789.123, x'fffe', 'not null', true);

SELECT * FROM type_tests;