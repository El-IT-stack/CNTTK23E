var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// Kho du lieu mau trong bo nho (gom 3 bai tap + MaxPoints theo BT1)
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
        Description: "Nhan thong bao trang thai bai nop theo thoi gian thuc.",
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
        Description: "Truy van dung cac truong ma man hinh can hien thi.",
        DueDate: new DateOnly(2026, 3, 29),
        IsOpen: false,
        MaxPoints: 15,
        Submissions: [])
};

// Bo thuc thi GraphQL duoc tao mot lan va dung lai cho moi yeu cau
var executor = new SimpleGraphqlExecutor(assignments);

app.MapGet("/", () => Results.Ok(new
{
    service = "Submission.GraphqlApi",
    graphqlEndpoint = "/graphql",
    restEndpoint = "/api/assignments"
}));

// Diem cuoi REST de so sanh kich thuoc phan hoi (over-fetching) va do hieu nang (Buoc 7 & BT3)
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

record GraphqlRequest(string? Query);

record Assignment(
    int Id,
    string Title,
    string Description,
    DateOnly DueDate,
    bool IsOpen,
    int MaxPoints,
    List<Submission> Submissions);

record Submission(
    string StudentCode,
    string Status);
