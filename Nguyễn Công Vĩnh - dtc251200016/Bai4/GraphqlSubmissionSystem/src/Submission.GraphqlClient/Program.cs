using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0] : "http://localhost:5000";
using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };

var compactQuery = """
query {
  assignments {
    id
    title
    isOpen
  }
}
""";

var dashboardQuery = """
query {
  assignments {
    id
    title
    dueDate
    submissionCount
  }
}
""";

var invalidQuery = """
query {
  assignments {
    id
    score
  }
}
""";

await SendGraphqlQueryAsync(http, "Truy van gon cho danh sach bai tap", compactQuery);
await SendGraphqlQueryAsync(http, "Truy van cho bang dieu khien giang vien", dashboardQuery);
await SendGraphqlQueryAsync(http, "Truy van loi - truong khong ho tro", invalidQuery);
await CompareResponseSizesAsync(http, compactQuery);

static async Task SendGraphqlQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine();
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
    var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

    if (!response.IsSuccessStatusCode)
    {
        var errors = body?.Errors ?? Array.Empty<string>();
        Console.WriteLine($"Loi {(int)response.StatusCode}: {string.Join("; ", errors)}");
        return;
    }

    var options = new JsonSerializerOptions { WriteIndented = true };
    Console.WriteLine(JsonSerializer.Serialize(body?.Data, options));
}

static async Task CompareResponseSizesAsync(HttpClient http, string graphqlQuery)
{
    var restBody = await http.GetStringAsync("/api/assignments");

    var graphqlResponse = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(graphqlQuery));
    var graphqlBody = await graphqlResponse.Content.ReadAsStringAsync();

    var restBytes = Encoding.UTF8.GetByteCount(restBody);
    var graphqlBytes = Encoding.UTF8.GetByteCount(graphqlBody);

    Console.WriteLine();
    Console.WriteLine("So sanh kich thuoc phan hoi cho man hinh danh sach");
    Console.WriteLine($"REST    GET /api/assignments : {restBytes} byte (du moi truong)");
    Console.WriteLine($"GraphQL POST /graphql         : {graphqlBytes} byte (id, title, isOpen)");
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);