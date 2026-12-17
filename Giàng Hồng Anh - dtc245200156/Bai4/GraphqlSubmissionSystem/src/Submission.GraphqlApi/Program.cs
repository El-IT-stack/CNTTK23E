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
        Description: "Day trang thai cham bai thoi gian thuc qua Hub.",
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
        Description: "Thiet ke luoc do va diem cuoi /graphql cho EduSubmit.",
        DueDate: new DateOnly(2026, 3, 29),
        IsOpen: false,
        Submissions: [],
        MaxPoints: 10)
};

var executor = new SimpleGraphqlExecutor(assignments);

app.MapGet("/", () => Results.Ok(new
{
    service = "GraphqlSubmissionSystem",
    graphqlEndpoint = "/graphql",
    restEndpoint = "/api/assignments"
}));

// Diem cuoi REST de so sanh kich thuoc phan hoi va hieu nang voi GraphQL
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
