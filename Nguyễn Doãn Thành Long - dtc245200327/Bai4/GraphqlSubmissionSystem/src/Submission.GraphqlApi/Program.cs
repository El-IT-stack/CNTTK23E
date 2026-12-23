var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var assignments = new List<Assignment>
{
    new(
        1,
        "Bai tap REST API",
        "Xay dung API quan ly bai tap va luot nop.",
        new DateOnly(2026, 3, 15),
        true,
        10,
        [new Submission("SV001", "received"), new Submission("SV002", "graded")]),
    new(
        2,
        "Bai tap SignalR",
        "Day trang thai luot nop theo thoi gian thuc.",
        new DateOnly(2026, 3, 22),
        true,
        10,
        [new Submission("SV001", "processing")]),
    new(
        3,
        "Bai tap GraphQL",
        "Truy van linh hoat danh sach bai tap.",
        new DateOnly(2026, 3, 29),
        false,
        10,
        [])
};

var executor = new SimpleGraphqlExecutor(assignments);

app.MapGet("/", () => Results.Ok(new
{
    service = "SubmissionGraphqlApi",
    graphqlEndpoint = "/graphql",
    restComparisonEndpoint = "/api/assignments"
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

public record Assignment(
    int Id,
    string Title,
    string Description,
    DateOnly DueDate,
    bool IsOpen,
    int MaxPoints,
    List<Submission> Submissions);

public record Submission(string StudentCode, string Status);

public record GraphqlRequest(string? Query);
