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
        MaxPoints: 10,
        Submissions:
        [
            new("SV001", "received"),
            new("SV002", "graded")
        ]),
    new(
        Id: 2,
        Title: "Bai tap SignalR",
        Description: "Day trang thai luot nop thoi gian thuc bang SignalR.",
        DueDate: new DateOnly(2026, 3, 22),
        IsOpen: true,
        MaxPoints: 10,
        Submissions:
        [
            new("SV001", "processing")
        ]),
    new(
        Id: 3,
        Title: "Bai tap GraphQL",
        Description: "Thiet ke diem cuoi /graphql cho phep may khach chon truong.",
        DueDate: new DateOnly(2026, 3, 29),
        IsOpen: false,
        MaxPoints: 10,
        Submissions: [])
};

var schema = new EduSchema(assignments);

app.MapGet("/", () => Results.Ok(new
{
    service = "Submission.GraphqlApi (LoiGiai - BT1/BT2/Mutation/Alias/Variable)",
    graphqlEndpoint = "/graphql",
    schemaEndpoint = "/graphql/schema",
    restComparisonEndpoint = "/api/assignments"
}));

app.MapGet("/graphql/schema", () => Results.Text(EduSchema.Sdl, "text/plain"));

app.MapGet("/api/assignments", () => Results.Ok(assignments));

app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var response = schema.Execute(request);
    return response.HasErrors
        ? Results.BadRequest(response)
        : Results.Ok(response);
});

app.Run();
