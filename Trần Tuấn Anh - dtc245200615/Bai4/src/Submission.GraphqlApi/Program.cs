var builder = WebApplication.CreateBuilder(args);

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
        Description: "Theo doi trang thai luot nop theo thoi gian thuc.",
        DueDate: new DateOnly(2026, 4, 1),
        IsOpen: true,
        MaxPoints: 10,
        Submissions: [new Submission("SV001", "processing")]),
    new(
        Id: 3,
        Title: "Bai tap GraphQL",
        Description: "Xay dung diem cuoi GraphQL cho EduSubmit.",
        DueDate: new DateOnly(2026, 4, 15),
        IsOpen: false,
        MaxPoints: 20,
        Submissions: [])
};

// Tao executor mot lan va dung chung cho moi yeu cau.
builder.Services.AddSingleton(new SimpleGraphqlExecutor(assignments));

var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "GraphqlSubmissionApi",
    graphqlEndpoint = "/graphql",
    restEndpoint = "/api/assignments"
}));

// REST duoc giu lai de doi chieu kich thuoc phan hoi voi cung bo du lieu.
app.MapGet("/api/assignments", () => Results.Ok(assignments));

app.MapPost("/graphql", (GraphqlRequest request, SimpleGraphqlExecutor executor) =>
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
    int MaxPoints,
    List<Submission> Submissions);

record Submission(string StudentCode, string Status);

record GraphqlRequest(string? Query);
