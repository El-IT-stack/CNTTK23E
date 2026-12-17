var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/", () => Results.Ok(new
{
    service = "BookGraphqlApi",
    graphqlEndpoint = "/graphql"
}));

app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var result = BookQueryExecutor.ExecuteQuery(request.Query);
    return Results.Json(result.Response, statusCode: result.StatusCode);
});

app.Run();
