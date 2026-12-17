var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
var items = BookData.Create();
app.MapGet("/", () => Results.Ok(new { service = "BookGraphqlApi", graphqlEndpoint = "/graphql" }));
var executor = new SimpleGraphqlExecutor(items);
app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var response = executor.Execute(request.Query);
    return response.HasErrors ? Results.BadRequest(response) : Results.Ok(response);
});

app.Run();
public sealed record GraphqlRequest(string? Query);
