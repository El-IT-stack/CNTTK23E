namespace EduSubmit.Contracts;

public static class StudentInfo
{
    public const string Mssv = "DTC245200361";

    public static int SubmissionIdBase => int.Parse(Mssv[^4..]) * 100;

    public static string Tag => $"[{Mssv}]";
}
