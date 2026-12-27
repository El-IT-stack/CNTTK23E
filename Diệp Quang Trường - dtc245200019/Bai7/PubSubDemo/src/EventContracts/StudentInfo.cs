// ===== THONG TIN CA NHAN - SINH VIEN: Diep Quang Truong (dtc245200019) =====
namespace EventContracts;

public static class StudentInfo
{
    public const string Mssv = "dtc245200019";

    // 4 chu so cuoi MSSV, dung lam tien to ma su kien: EVT-0019-a1b2c3
    public static string Last4 => Mssv[^4..];

    // Tien to in dau moi dong log
    public static string Tag => $"[{Mssv}]";
}
