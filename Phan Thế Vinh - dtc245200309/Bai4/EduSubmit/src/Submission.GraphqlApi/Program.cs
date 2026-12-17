using EduSubmit;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5000");

var app = builder.Build();

var assignments = new List<Assignment>
{
    new(
        Id: 1,
        Title: "Lab 01: REST API Fundamentals",
        Description: "Xây dựng Minimal API quản lý sinh viên với đầy đủ CRUD và HTTP status code chuẩn.",
        DueDate: new DateOnly(2026, 12, 10),
        IsOpen: true,
        MaxPoints: 10,
        Submissions:
        [
            new Submission("SV2026001", "Graded"),
            new Submission("SV2026002", "Submitted")
        ]),
    new(
        Id: 2,
        Title: "Lab 02: GraphQL Query Shaping",
        Description: "Tự cài đặt bộ thực thi GraphQL chọn lọc trường dữ liệu bằng Minimal API và Regex.",
        DueDate: new DateOnly(2026, 12, 18),
        IsOpen: true,
        MaxPoints: 10,
        Submissions:
        [
            new Submission("SV2026001", "Submitted")
        ]),
    new(
        Id: 3,
        Title: "Lab 00: Environment Setup",
        Description: "Cài đặt .NET 10 SDK, Git và kiểm thử các công cụ dòng lệnh cơ bản.",
        DueDate: new DateOnly(2026, 11, 25),
        IsOpen: false,
        MaxPoints: 5,
        Submissions: [])
};

var executor = new SimpleGraphqlExecutor(assignments);

app.MapGet("/", () => Results.Ok(new
{
    service = "EduSubmit GraphQL API",
    version = "1.0",
    endpoints = new[]
    {
        "GET /",
        "GET /api/assignments",
        "POST /graphql"
    }
}));

app.MapGet("/api/assignments", () => Results.Ok(assignments));

app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var response = executor.Execute(request.Query);
    return response.HasErrors
        ? Results.BadRequest(response)
        : Results.Ok(response);
});

app.Run();

namespace EduSubmit
{
    public sealed record Submission(string StudentCode, string Status);

    public sealed record Assignment(
        int Id,
        string Title,
        string Description,
        DateOnly DueDate,
        bool IsOpen,
        int MaxPoints,
        List<Submission> Submissions);

    public sealed record GraphqlRequest(string? Query);
}
