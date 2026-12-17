var builder = WebApplication.CreateBuilder(args);
if (builder.Configuration["urls"] is null)
    builder.WebHost.UseUrls("http://localhost:5000");
var app = builder.Build();

var executor = new SimpleGraphqlExecutor(EduStore.Assignments);
app.MapGet("/", () => Results.Ok(new { service = "Submission.GraphqlApi", graphqlEndpoint = "/graphql" }));
// Cùng dữ liệu với GraphQL để đo over-fetching, không gọi API của bài khác.
app.MapGet("/api/assignments", () => Results.Ok(EduStore.Assignments));
app.MapPost("/graphql", (GraphqlRequest request) =>
{
    var response = executor.Execute(request.Query);
    return response.HasErrors ? Results.BadRequest(response) : Results.Ok(response);
});

app.Run();
