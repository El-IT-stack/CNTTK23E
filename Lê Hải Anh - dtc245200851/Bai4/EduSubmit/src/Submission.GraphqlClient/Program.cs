using var http = new HttpClient { BaseAddress = new Uri(args.FirstOrDefault() ?? "http://localhost:5300") };
const string listQuery = "{ assignments { id title isOpen } }";
var graphqlBytes = await GraphqlClient.SendAsync(http, listQuery);
await GraphqlClient.SendAsync(http, "{ assignments { id title dueDate submissionCount } }");
await GraphqlClient.SendAsync(http, "{ assignments { id score } }");
if (graphqlBytes is int bytes)
{
    try
    {
        var rest = await http.GetByteArrayAsync("/api/assignments");
        Console.WriteLine($"Body JSON: REST {rest.Length} byte, GraphQL {bytes} byte.");
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
    {
        Console.WriteLine($"Không đo được phản hồi REST: {ex.Message}");
    }
}
