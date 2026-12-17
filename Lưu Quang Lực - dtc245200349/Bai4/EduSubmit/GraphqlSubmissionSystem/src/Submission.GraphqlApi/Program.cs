var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
var items = AssignmentData.Create();
app.MapGet("/", () => Results.Ok(new { service = "EduSubmitGraphqlApi", graphqlEndpoint = "/graphql" }));
var executor = new SimpleGraphqlExecutor(items);
app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var response = executor.Execute(request.Query);
    return response.HasErrors ? Results.BadRequest(response) : Results.Ok(response);
});
app.MapGet("/api/assignments", () => Results.Ok(items));

app.Run();
public sealed record GraphqlRequest(string? Query);
