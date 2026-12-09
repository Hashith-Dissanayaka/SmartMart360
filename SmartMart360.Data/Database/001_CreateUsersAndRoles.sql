-- Create database

CREATE DATABASE IF NOT EXISTS smartmart360_db
CHARACTER SET utf8mb4
COLLATE utf8mb4_unicode_ci;

USE smartmart360_db;


-- Create users table

CREATE TABLE IF NOT EXISTS users
(
    user_id INT AUTO_INCREMENT PRIMARY KEY,
    full_name VARCHAR(100) NOT NULL,
    username VARCHAR(50) NOT NULL UNIQUE,
    password_hash VARCHAR(255) NOT NULL,

    role ENUM(
        'Admin',
        'Manager',
        'Cashier',
        'Stock Keeper'
    ) NOT NULL,

    is_active BOOLEAN NOT NULL DEFAULT TRUE,

    created_at DATETIME DEFAULT CURRENT_TIMESTAMP,

    updated_at DATETIME DEFAULT CURRENT_TIMESTAMP
        ON UPDATE CURRENT_TIMESTAMP,

    last_login DATETIME NULL
);


-- Verify database structure

SHOW TABLES;

DESCRIBE users;