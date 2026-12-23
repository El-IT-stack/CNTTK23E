var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5000");

var app = builder.Build();

var assignments = new List<Assignment>
{
    new(Id: 1, Title: "Bai tap REST API",
        Description: "Xay dung API quan ly bai tap va luot nop.",
        DueDate: new DateOnly(2026, 3, 15), IsOpen: true, MaxPoints: 10,
        Submissions: [new Submission("SV001", "received"), new Submission("SV002", "graded")]),
    new(Id: 2, Title: "Bai tap SignalR",
        Description: "Thong bao trang thai cham bai theo thoi gian thuc.",
        DueDate: new DateOnly(2026, 3, 22), IsOpen: true, MaxPoints: 10,
        Submissions: [new Submission("SV001", "processing")]),
    new(Id: 3, Title: "Bai tap GraphQL",
        Description: "Truy van linh hoat theo tung man hinh.",
        DueDate: new DateOnly(2026, 3, 29), IsOpen: false, MaxPoints: 10,
        Submissions: [])
};

var executor = new SimpleGraphqlExecutor(assignments);

app.MapGet("/", () => Results.Ok(new
{
    service = "EduSubmit GraphQL API",
    graphqlEndpoint = "/graphql",
    restCompareEndpoint = "/api/assignments"
}));

app.MapGet("/api/assignments", () => Results.Ok(assignments));

app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var response = executor.Execute(request.Query);
    return response.HasErrors ? Results.BadRequest(response) : Results.Ok(response);
});

app.Run();