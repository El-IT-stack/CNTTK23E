// Thong tin dinh danh sinh vien su dung cho toan bo solution PubSubDemo
namespace EventContracts;

public static class StudentInfo
{
    public const string Mssv = "dtc245200120";
    // 4 chu so cuoi MSSV, dung lam tien to ma su kien: EVT-0120-a1b2c3
    public static string Last4 => Mssv[^4..];
    // Tien to in dau moi dong log
    public static string Tag => $"[{Mssv}]";
}
