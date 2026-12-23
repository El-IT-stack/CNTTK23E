var builder = WebApplication.CreateBuilder(args);
var executor = new SimpleGraphqlExecutor();
var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "SubmissionGraphqlApi",
    graphqlEndpoint = "/graphql",
    schemaEndpoint = "/graphql/schema"
}));

app.MapGet("/graphql/schema", () => Results.Text(SimpleGraphqlExecutor.Schema, "text/plain"));
app.MapGet("/api/assignments", () => Results.Ok(executor.Assignments));
app.MapPost("/graphql", (GraphqlRequest? request) =>
{
    var response = executor.Execute(request?.Query, request?.Variables);
    return response.Errors is { Length: > 0 }
        ? Results.Json(response, statusCode: StatusCodes.Status400BadRequest)
        : Results.Ok(response);
});

app.Run();

record GraphqlRequest(string? Query, System.Text.Json.JsonElement? Variables);
