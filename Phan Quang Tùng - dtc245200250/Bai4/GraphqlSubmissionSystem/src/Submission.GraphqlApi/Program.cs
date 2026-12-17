var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// Buoc 2: Du lieu mau 3 bai tap trong bo nho (co BT1: MaxPoints)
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
        Description: "Thong bao trang thai luot nop thoi gian thuc bang SignalR.",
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
        Description: "Xay dung diem cuoi GraphQL va may khach chon truong.",
        DueDate: new DateOnly(2026, 3, 29),
        IsOpen: false,
        MaxPoints: 10,
        Submissions: [])
};

// Buoc 3: Khoi tao executor mot lan dung chung cho moi yeu cau
var executor = new SimpleGraphqlExecutor(assignments);

app.MapGet("/", () => Results.Ok(new
{
    service = "GraphqlSubmissionApi",
    status = "running",
    graphqlEndpoint = "/graphql",
    restEndpoint = "/api/assignments"
}));

// Diem cuoi REST de doi chieu kich thuoc phan hoi (over-fetching) & do hieu nang BT3
app.MapGet("/api/assignments", () => Results.Ok(assignments));

// Mot diem cuoi GraphQL duy nhat
app.MapPost("/graphql", (GraphqlRequest? request) =>
{
    var response = executor.Execute(request?.Query);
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
