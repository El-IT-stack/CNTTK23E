namespace EduSubmit.Contracts;

public static class StudentInfo
{
    public const string FullName = "Lầu A Của";
    public const string Mssv = "dtc245200155";
    public const string Last4 = "0155";
    public const string RabbitMqHostName = "rmq-dtc245200155";

    // int.Parse("0155") * 100 = 15500 -> bài nộp đầu tiên (Interlocked.Increment) = 15501
    public static readonly int SubmissionIdBase = int.Parse(Mssv[^4..]) * 100;

    public static string ClientName(string component) => $"{component}-{Mssv}";

    public static string NewEventId(string prefix = "evt") =>
        $"{prefix}-{Last4}-{Guid.NewGuid().ToString("N")[..8]}";
}
