// ===== THONG TIN CA NHAN - SINH VIEN BAT BUOC SUA TRUOC KHI CHAY =====
// Submission IDs start at (last four MSSV digits * 100) + 1.
namespace EduSubmit.Contracts;

public static class StudentInfo
{
    public const string Mssv = "dtc245200226";

    public static int SubmissionIdBase => int.Parse(Mssv[^4..]) * 100;

    public static string Tag => $"[{Mssv}]";
}
