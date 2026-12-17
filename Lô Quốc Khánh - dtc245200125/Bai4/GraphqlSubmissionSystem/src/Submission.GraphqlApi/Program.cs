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
        Submissions:
        [
            new Submission("SV001", "received"),
            new Submission("SV002", "graded")
        ],
        MaxPoints: 10),
    new(
        Id: 2,
        Title: "Bai tap SignalR",
        Description: "Thong bao trang thai luot nop thoi gian thuc.",
        DueDate: new DateOnly(2026, 3, 22),
        IsOpen: true,
        Submissions:
        [
            new Submission("SV001", "processing")
        ],
        MaxPoints: 10),
    new(
        Id: 3,
        Title: "Bai tap GraphQL",
        Description: "Truy van linh hoat danh sach bai tap va luot nop.",
        DueDate: new DateOnly(2026, 3, 29),
        IsOpen: false,
        Submissions: [],
        MaxPoints: 15)
};

var executor = new SimpleGraphqlExecutor(assignments);

app.MapGet("/", () => Results.Ok(new
{
    service = "SubmissionGraphqlApi",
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
