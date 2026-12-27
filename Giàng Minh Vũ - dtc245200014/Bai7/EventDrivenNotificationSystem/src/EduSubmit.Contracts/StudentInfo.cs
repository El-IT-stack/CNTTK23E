// ===== THÔNG TIN CÁ NHÂN – SINH VIÊN BẮT BUỘC SỬA TRƯỚC KHI CHẠY =====
// Mã bài nộp bắt đầu từ <4 số cuối MSSV> x 100 + 1 (MSSV ...0457 -> 45701, 45702, ...)
namespace EduSubmit.Contracts;
public static class StudentInfo
{
    public const string Mssv = "dtc245200014";
    public static int SubmissionIdBase => int.Parse(Mssv[^4..]) * 100;
    public static string Tag => $"[{Mssv}]";
}