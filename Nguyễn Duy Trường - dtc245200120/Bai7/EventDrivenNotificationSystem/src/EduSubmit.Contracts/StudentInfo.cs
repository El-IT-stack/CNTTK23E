// Thong tin dinh danh sinh vien su dung cho toan bo solution EventDrivenNotificationSystem
// Ma bai nop bat dau tu <4 so cuoi MSSV> x 100 + 1 (MSSV ...0120 -> 12001, 12002, ...)
namespace EduSubmit.Contracts;

public static class StudentInfo
{
    public const string Mssv = "dtc245200120";
    public static int SubmissionIdBase => int.Parse(Mssv[^4..]) * 100;
    public static string Tag => $"[{Mssv}]";
}
