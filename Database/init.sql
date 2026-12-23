CREATE DATABASE IF NOT EXISTS edusubmit_db 
CHARACTER SET utf8mb4 
COLLATE utf8mb4_unicode_ci;

USE edusubmit_db;

-- 1. Bảng Sinh viên
CREATE TABLE IF NOT EXISTS Students (
    Id INT AUTO_INCREMENT PRIMARY KEY,
    StudentCode VARCHAR(20) NOT NULL UNIQUE,
    FullName VARCHAR(100) NOT NULL,
    Email VARCHAR(100) NULL
);

-- 2. Bảng Bài tập
CREATE TABLE IF NOT EXISTS Assignments (
    Id INT AUTO_INCREMENT PRIMARY KEY,
    Title VARCHAR(200) NOT NULL,
    Description TEXT NULL,
    DueDate DATETIME NOT NULL
);

-- 3. Bảng Bài nộp
CREATE TABLE IF NOT EXISTS Submissions (
    Id INT AUTO_INCREMENT PRIMARY KEY,
    AssignmentId INT NOT NULL,
    StudentId INT NOT NULL,
    Content LONGTEXT NOT NULL,
    SubmittedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    Status VARCHAR(20) NOT NULL DEFAULT 'Submitted', -- Submitted, Grading, Graded, Failed
    Score DECIMAL(4,2) NULL,
    Feedback TEXT NULL,
    GradedAt DATETIME NULL,
    CONSTRAINT FK_Submissions_Assignments FOREIGN KEY (AssignmentId) REFERENCES Assignments(Id) ON DELETE CASCADE,
    CONSTRAINT FK_Submissions_Students FOREIGN KEY (StudentId) REFERENCES Students(Id) ON DELETE CASCADE,
    INDEX IDX_Submissions_StudentId (StudentId),
    INDEX IDX_Submissions_AssignmentId (AssignmentId)
);

-- Seed dữ liệu mẫu để test ngay
INSERT INTO Students (StudentCode, FullName, Email) VALUES
('SV01', 'Nguyễn Văn An', 'an@hehe.vn'),
('SV02', 'Trần Thị Bình', 'binh@hahaha.vn')
ON DUPLICATE KEY UPDATE FullName = VALUES(FullName);

INSERT INTO Assignments (Title, Description, DueDate) VALUES
('Bài 1: HTTP API cơ bản', 'Xây dựng RESTful API quản lý danh sách sinh viên.', '2026-12-30 23:59:59'),
('Bài 2: Message Queue với RabbitMQ', 'Tách tác vụ nặng sang Worker xử lý bất đồng bộ.', '2027-01-05 23:59:59');
