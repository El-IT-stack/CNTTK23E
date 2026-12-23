using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var assignments = new List<Assignment>
{
    new(
        Id: 1,
        Title: "Bai tap REST API",
        Description: "Xay dung API quan ly bai tap va luot nop.",
        DueDate: new DateOnly(2026, 3, 15),
        IsOpen: true,
        MaxPoints: 10,
        Submissions:
        [
            new Submission("SV001", "received"),
            new Submission("SV002", "graded")
        ]),
    new(
        Id: 2,
        Title: "Bai tap SignalR",
        Description: "Day trang thai cham bai theo thoi gian thuc.",
        DueDate: new DateOnly(2026, 3, 22),
        IsOpen: true,
        MaxPoints: 10,
        Submissions:
        [
            new Submission("SV001", "processing")
        ]),
    new(
        Id: 3,
        Title: "Bai tap GraphQL",
        Description: "Truy van linh hoat danh sach bai tap cho nhieu man hinh.",
        DueDate: new DateOnly(2026, 3, 29),
        IsOpen: false,
        MaxPoints: 15,
        Submissions: [])
};

var executor = new SimpleGraphqlExecutor(assignments);

app.MapGet("/", () => Results.Ok(new
{
    service = "Submission.GraphqlApi",
    restEndpoint = "/api/assignments",
    graphqlEndpoint = "/graphql"
}));

// Diem cuoi REST de so sanh kich thuoc phan hoi (tra tat ca truong + submissions)
app.MapGet("/api/assignments", () => Results.Ok(assignments));

// Diem cuoi GraphQL duy nhat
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

public sealed record GraphqlResponse(
    Dictionary<string, object?>? Data,
    string[]? Errors)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };

    public static GraphqlResponse FromData(Dictionary<string, object?> data) => new(data, null);

    public static GraphqlResponse FromError(string message) => new(null, [message]);
}
