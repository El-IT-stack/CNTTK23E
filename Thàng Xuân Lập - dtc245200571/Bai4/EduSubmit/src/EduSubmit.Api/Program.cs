using EduSubmit.Api;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5201");

var app = builder.Build();

List<AssignmentItem> assignments =
[
    new(1, "Bai tap 1: RESTful API Co ban", "Xay dung Web API quan ly danh sach bai tap va luot nop bai cua sinh vien theo chuan HTTP status code.", true),
    new(2, "Bai tap 2: SignalR Realtime", "Thiet lap ket noi hai chieu WebSocket de day thong bao trang thai cham bai tu dong theo tung nhom submission.", true),
    new(3, "Bai tap 3: GraphQL Toi gian", "Cai dat diem cuoi /graphql bang Regex, kiem tra 4 nac va bo phan giai ShapeAssignment tinh submissionCount.", true),
    new(4, "Bai tap 4: Toi uu Payload Mang", "So sanh kich thuoc phan hoi giua REST API va GraphQL khi hien thi man hinh danh sach bai tap tren client.", false)
];

List<SubmissionItem> submissions =
[
    new(Guid.Parse("11111111-1111-1111-1111-111111111111"), 1, "DTC245200571", "https://github.com/example/rest-sv1", "graded", DateTimeOffset.Parse("2026-11-10T08:00:00Z")),
    new(Guid.Parse("22222222-2222-2222-2222-222222222222"), 1, "DTC245200572", "https://github.com/example/rest-sv2", "graded", DateTimeOffset.Parse("2026-11-10T09:15:00Z")),
    new(Guid.Parse("33333333-3333-3333-3333-333333333333"), 2, "DTC245200571", "https://github.com/example/signalr-sv1", "graded", DateTimeOffset.Parse("2026-11-18T10:30:00Z")),
    new(Guid.Parse("44444444-4444-4444-4444-444444444444"), 2, "DTC245200573", "https://github.com/example/signalr-sv3", "processing", DateTimeOffset.Parse("2026-11-18T11:00:00Z")),
    new(Guid.Parse("55555555-5555-5555-5555-555555555555"), 3, "DTC245200571", "https://github.com/example/graphql-sv1", "received", DateTimeOffset.Parse("2026-12-02T03:00:00Z"))
];

app.MapGet("/", () => Results.Ok(new
{
    service = "EduSubmitGraphqlApi",
    restEndpoint = "/api/assignments",
    graphqlEndpoint = "/graphql"
}));

// REST endpoint tra ve day du tat ca truong cua moi Assignment (dung de so sanh byte voi GraphQL)
app.MapGet("/api/assignments", () =>
{
    var fullAssignments = assignments.Select(a => new
    {
        id = a.Id,
        title = a.Title,
        description = a.Description,
        isOpen = a.IsOpen,
        submissionCount = submissions.Count(s => s.AssignmentId == a.Id)
    });
    return Results.Ok(fullAssignments);
});

// GraphQL endpoint duy nhat
app.MapPost("/graphql", (GraphqlRequest? request) =>
{
    var (isValid, response) = SimpleGraphqlExecutor.ExecuteQuery(request?.Query, assignments, submissions);
    return isValid ? Results.Ok(response) : Results.BadRequest(response);
});

app.Run();
