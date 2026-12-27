namespace EduSubmit.Contracts;

public static class StudentInfo
{
    public const string Mssv = "dtc245200041"; // SỬA THÀNH MSSV CỦA BẠN (vd: dtc245200041)
    public static int SubmissionIdBase => int.Parse(Mssv[^4..]) * 100;
    public static string Tag => $"[{Mssv}]";
}