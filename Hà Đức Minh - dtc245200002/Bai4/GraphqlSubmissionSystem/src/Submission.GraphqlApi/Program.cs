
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
        new List<Submission>
        {
            new("SV001", "received"),
            new("SV002", "graded")
        }
    ),
    new(
        2,
        "Bai tap SignalR",
        "Xay dung ung dung giao tiep thoi gian thuc.",
        new DateOnly(2026, 3, 20),
        true,
        new List<Submission>
        {
            new("SV001", "processing")
        }
    ),
    new(
        3,
        "Bai tap GraphQL",
        "Xay dung GraphQL API cho he thong EduSubmit.",
        new DateOnly(2026, 3, 25),
        false,
        new List<Submission>()
    )
};

var executor = new SimpleGraphqlExecutor(assignments);

app.MapGet("/", () => Results.Ok(new
{
    service = "EduSubmit GraphQL API",
    graphqlEndpoint = "/graphql"
}));

app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var response = executor.Execute(request.Query);

    return response.HasErrors
        ? Results.BadRequest(response)
        : Results.Ok(response);
});

app.Run();

record Assignment(
    int Id,
    string Title,
    string Description,
    DateOnly DueDate,
    bool IsOpen,
    List<Submission> Submissions
);

record Submission(string StudentCode, string Status);

record GraphqlRequest(string Query);

sealed record GraphqlResponse(
    Dictionary<string, object?>? Data,
    string[]? Errors
)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };

    public static GraphqlResponse FromData(
        Dictionary<string, object?> data
    ) => new(data, null);

    public static GraphqlResponse FromError(
        string message
    ) => new(null, [message]);
}
