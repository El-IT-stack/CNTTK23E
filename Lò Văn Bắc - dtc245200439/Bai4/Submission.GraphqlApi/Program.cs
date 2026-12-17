var assignments = new List<Assignment>
{
    new(
        1,
        "Bai tap REST API",
        "Xay dung API quan ly bai tap va luot nop.",
        new DateOnly(2026, 12, 15),
        true,
        [
            new Submission("SV001", "received"),
            new Submission("SV002", "graded")
        ]),
    new(
        2,
        "Bai tap SignalR",
        "Xay dung thong bao cap nhat trang thai bai tap theo thoi gian thuc.",
        new DateOnly(2026, 12, 20),
        true,
        [
            new Submission("SV001", "processing")
        ]),
    new(
        3,
        "Bai tap GraphQL",
        "Xay dung truy van GraphQL cho danh sach bai tap.",
        new DateOnly(2026, 11, 30),
        false,
        [])
};

var executor = new SimpleGraphqlExecutor(assignments);
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "Submission.GraphqlApi",
    restEndpoint = "/api/assignments",
    graphqlEndpoint = "/graphql"
}));

app.MapGet("/api/assignments", () => Results.Ok(assignments));

app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var response = executor.Execute(request.Query);
    return response.Errors is { Length: > 0 }
        ? Results.BadRequest(response)
        : Results.Ok(response);
});

app.Run();

sealed record GraphqlRequest(string? Query);
