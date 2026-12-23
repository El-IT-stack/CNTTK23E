var builder = WebApplication.CreateBuilder(args);
if (builder.Configuration["urls"] is null) builder.WebHost.UseUrls("http://localhost:5300");
var app = builder.Build();
Assignment[] rows =
[
    new(1, "Bai tap REST API", "Xay dung API quan ly bai tap.", new(2026, 3, 15), true, 100, [new("SV001", "received"), new("SV002", "graded")]),
    new(2, "Bai tap SignalR", "Thong bao ket qua nop bai.", new(2026, 3, 22), true, 80, [new("SV001", "processing")]),
    new(3, "Bai tap GraphQL", "Truy van danh sach bai tap.", new(2026, 3, 29), false, 60, [])
];
var executor = new SimpleGraphqlExecutor<Assignment>("assignments", rows, new()
{
    ["id"] = row => row.Id,
    ["title"] = row => row.Title,
    ["description"] = row => row.Description,
    ["dueDate"] = row => row.DueDate,
    ["isOpen"] = row => row.IsOpen,
    ["maxPoints"] = row => row.MaxPoints,
    ["submissionCount"] = row => row.Submissions.Length
});
app.MapGet("/", () => Results.Ok(new { endpoint = "/graphql", method = "POST" }));
app.MapPost("/graphql", executor.HandleAsync);
app.MapGet("/api/assignments", () => rows);
app.Run();

record Assignment(int Id, string Title, string Description, DateOnly DueDate, bool IsOpen, int MaxPoints, Submission[] Submissions);
record Submission(string StudentCode, string Status);
