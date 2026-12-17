using System.Text.Json.Serialization;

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
        [
            new Submission("SV001", "received"),
            new Submission("SV002", "graded")
        ],
        10),
    new(
        2,
        "Bai tap SignalR",
        "Xay dung tinh nang cap nhat trang thai nop bai theo thoi gian thuc.",
        new DateOnly(2026, 4, 15),
        true,
        [new Submission("SV001", "processing")],
        15),
    new(
        3,
        "Bai tap GraphQL",
        "Xay dung API cho phep may khach chon cac truong du lieu.",
        new DateOnly(2026, 5, 15),
        false,
        [],
        20)
};

var executor = new SimpleGraphqlExecutor(assignments);

app.MapGet("/", () => Results.Ok(new
{
    service = "EduSubmitGraphqlApi",
    graphqlEndpoint = "/graphql",
    restAssignmentsEndpoint = "/api/assignments"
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

sealed record Assignment(
    int Id,
    string Title,
    string Description,
    DateOnly DueDate,
    bool IsOpen,
    List<Submission> Submissions,
    int MaxPoints);

sealed record Submission(string StudentCode, string Status);

sealed record GraphqlRequest(string? Query);

sealed record GraphqlResponse(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Dictionary<string, object?>? Data,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string[]? Errors)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };

    public static GraphqlResponse FromData(Dictionary<string, object?> data) => new(data, null);

    public static GraphqlResponse FromError(string message) => new(null, [message]);
}
