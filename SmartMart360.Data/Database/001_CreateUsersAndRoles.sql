-- Create database

CREATE DATABASE IF NOT EXISTS smartmart360_db
CHARACTER SET utf8mb4
COLLATE utf8mb4_unicode_ci;

USE smartmart360_db;


-- Create roles table

CREATE TABLE IF NOT EXISTS roles
(
    role_id INT AUTO_INCREMENT PRIMARY KEY,
    role_name VARCHAR(50) NOT NULL UNIQUE
);


-- Create users table

CREATE TABLE IF NOT EXISTS users
(
    user_id INT AUTO_INCREMENT PRIMARY KEY,
    full_name VARCHAR(100) NOT NULL,
    username VARCHAR(50) NOT NULL UNIQUE,
    password_hash VARCHAR(255) NOT NULL,
    role_id INT NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at DATETIME DEFAULT CURRENT_TIMESTAMP,
    updated_at DATETIME DEFAULT CURRENT_TIMESTAMP
        ON UPDATE CURRENT_TIMESTAMP,
    last_login DATETIME NULL,

    FOREIGN KEY (role_id) REFERENCES roles(role_id)
);


-- Insert default roles

INSERT IGNORE INTO roles (role_name)
VALUES
    ('Admin'),
    ('Manager'),
    ('Cashier'),
    ('Stock Keeper');


-- Verify database tables and records

SHOW TABLES;

SELECT * FROM roles;

SELECT * FROM users;