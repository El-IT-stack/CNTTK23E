-- ============================================================================
-- SEED DỮ LIỆU MẪU: AN TÂM CARE — PHÒNG KHÁM ĐA KHOA
-- (Tài khoản đăng nhập mặc định được Booking.Api seed tự động kèm PBKDF2 hash)
-- ============================================================================

INSERT IGNORE INTO Roles (RoleId, RoleName) VALUES
    (1, 'Patient'),
    (2, 'Doctor'),
    (3, 'Staff'),
    (4, 'Admin');

INSERT IGNORE INTO Specialties (SpecialtyId, Name, Description, IsActive) VALUES
    (1, 'Nhi khoa', 'Khám và theo dõi sức khỏe trẻ em từ sơ sinh đến 16 tuổi.', 1),
    (2, 'Nội tổng quát', 'Khám sức khỏe định kỳ, chẩn đoán và điều trị bệnh nội khoa.', 1),
    (3, 'Tai Mũi Họng', 'Chẩn đoán, nội soi và điều trị bệnh lý tai mũi họng.', 1);

INSERT IGNORE INTO Clinics (ClinicId, ClinicName, RoomCode, Floor, Address, Phone, IsActive) VALUES
    (1, 'An Tâm Care - Phòng khám Nhi', 'Phòng 204', 'Tầng 2', '120 Nguyễn Trãi, Q.1, TP.HCM', '1900 6868', 1),
    (2, 'An Tâm Care - Phòng khám Nội', 'Phòng 102', 'Tầng 1', '120 Nguyễn Trãi, Q.1, TP.HCM', '1900 6868', 1),
    (3, 'An Tâm Care - Phòng khám TMH', 'Phòng 208', 'Tầng 2', '120 Nguyễn Trãi, Q.1, TP.HCM', '1900 6868', 1);

INSERT IGNORE INTO Doctors (DoctorId, FullName, SpecialtyId, ClinicId, Description, AvatarUrl, TicketPrefix, IsActive) VALUES
    (1, 'BS. Trần Thảo Vy', 1, 1, 'Chuyên khoa I Nhi khoa, 10 năm kinh nghiệm chăm sóc hô hấp và dinh dưỡng trẻ em.', '/images/doctor-1.png', 'A', 1),
    (2, 'BS. Nguyễn Minh Tuấn', 2, 2, 'Thạc sĩ Nội tổng quát, chuyên tầm soát tim mạch, tiểu đường và huyết áp.', '/images/doctor-2.png', 'B', 1),
    (3, 'BS. Lê Hoàng Nam', 3, 3, 'Bác sĩ chuyên khoa Tai Mũi Họng, nội soi không đau cho cả người lớn và trẻ em.', '/images/doctor-3.png', 'C', 1);
