var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var executor = new SimpleGraphqlExecutor(AssignmentData.Assignments);

app.MapGet("/", () => Results.Ok(new
{
    service = "EduSubmitGraphqlApi",
    restEndpoint = "/api/assignments",
    graphqlEndpoint = "/graphql"
}));

app.MapGet("/api/assignments", () => Results.Ok(AssignmentData.Assignments));

app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var result = executor.Execute(request.Query);
    return Results.Json(result.Response, statusCode: result.StatusCode);
});

app.Run();
