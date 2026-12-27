CREATE DATABASE IF NOT EXISTS online_auction_db
CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
USE online_auction_db;

CREATE TABLE IF NOT EXISTS auctions (
    id INT AUTO_INCREMENT PRIMARY KEY,
    product_name VARCHAR(255) NOT NULL,
    description TEXT,
    start_price DECIMAL(15, 2) NOT NULL,
    current_price DECIMAL(15, 2) NOT NULL,
    min_increment DECIMAL(15, 2) NOT NULL DEFAULT 10000.00,
    highest_bidder VARCHAR(100) NULL,
    start_time DATETIME NOT NULL,
    end_time DATETIME NOT NULL,
    status ENUM('OPEN', 'ENDED') NOT NULL DEFAULT 'OPEN',
    winner_name VARCHAR(100) NULL,
    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE IF NOT EXISTS bids (
    id INT AUTO_INCREMENT PRIMARY KEY,
    auction_id INT NOT NULL,
    bidder_name VARCHAR(100) NOT NULL,
    amount DECIMAL(15, 2) NOT NULL,
    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (auction_id) REFERENCES auctions(id) ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS audit_logs (
    id INT AUTO_INCREMENT PRIMARY KEY,
    auction_id INT NOT NULL,
    event_type VARCHAR(50) NOT NULL,
    bidder_name VARCHAR(100) NULL,
    amount DECIMAL(15, 2) NULL,
    message TEXT,
    event_time DATETIME NOT NULL,
    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (auction_id) REFERENCES auctions(id) ON DELETE CASCADE
);

CREATE TABLE IF NOT EXISTS users (
    id INT AUTO_INCREMENT PRIMARY KEY,
    username VARCHAR(100) NOT NULL UNIQUE,
    password_hash VARCHAR(255) NOT NULL,
    full_name VARCHAR(150) NOT NULL,
    role ENUM('ADMIN', 'MANAGER', 'CUSTOMER') NOT NULL DEFAULT 'CUSTOMER',
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at TIMESTAMP DEFAULT CURRENT_TIMESTAMP
);

INSERT IGNORE INTO users (username, password_hash, full_name, role)
VALUES
('admin', SHA2('admin123', 256), 'Quản trị viên Hệ thống', 'ADMIN'),
('manager', SHA2('manager123', 256), 'Quản lý Phiên đấu giá', 'MANAGER'),
('khachhang', SHA2('123456', 256), 'Nguyễn Văn Khách', 'CUSTOMER');

INSERT INTO auctions (product_name, description, start_price, current_price, min_increment, start_time, end_time, status)
VALUES
('MacBook Pro M3 14 inch', 'Hàng chính hãng VN/A, nguyên seal', 25000000, 25000000, 500000, NOW(), DATE_ADD(NOW(), INTERVAL 2 HOUR), 'OPEN'),
('Đồng hồ Seiko 5 Sports', 'Mặt xanh dương, bản dây thép không gỉ', 3500000, 3500000, 100000, NOW(), DATE_ADD(NOW(), INTERVAL 1 HOUR), 'OPEN');

-- Xem dữ liệu các bảng (kết quả hiển thị ngay khi Execute)
SELECT id, username, full_name, role, is_active, created_at FROM users;
SELECT * FROM auctions;
SELECT * FROM bids;
SELECT * FROM audit_logs;
