using Submission.GraphqlApi;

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
            new("SV001", "received"),
            new("SV002", "graded")
        ]
    ),
    new(
        Id: 2,
        Title: "Bai tap SignalR",
        Description: "Thong bao trang thai cham bai theo thoi gian thuc.",
        DueDate: new DateOnly(2026, 3, 22),
        IsOpen: true,
        Submissions:
        [
            new("SV001", "processing")
        ]
    ),
    new(
        Id: 3,
        Title: "Bai tap GraphQL",
        Description: "Truy van linh hoat danh sach bai tap theo tung man hinh.",
        DueDate: new DateOnly(2026, 3, 29),
        IsOpen: false,
        Submissions: []
    )
};

var executor = new SimpleGraphqlExecutor(assignments);

app.MapGet("/", () => Results.Ok(new
{
    service = "EduSubmit GraphQL API",
    endpoint = "/graphql",
    assignmentCount = assignments.Count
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