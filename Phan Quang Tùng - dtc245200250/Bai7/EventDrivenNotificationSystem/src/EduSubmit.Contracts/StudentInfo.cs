// ===== THÔNG TIN CÁ NHÂN – SINH VIÊN BẮT BUỘC SỬA TRƯỚC KHI CHẠY =====
// Mã bài nộp bắt đầu từ <4 số cuối MSSV> x 100 + 1   (MSSV ...0250 -> 25001, 25002, ...)
namespace EduSubmit.Contracts;

public static class StudentInfo
{
    public const string Mssv = "dtc245200250";

    public static int SubmissionIdBase => int.Parse(Mssv[^4..]) * 100;

    public static string Tag => $"[{Mssv}]";
}
