using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

var apiBaseUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5000";
using var http = new HttpClient { BaseAddress = new Uri(apiBaseUrl) };

const string listQuery = """
    query {
      assignments {
        id
        title
        dueDate
        isOpen
        submissionCount
      }
    }
    """;

const string detailQuery = """
    query {
      assignment(id: 1) {
        id
        title
        description
        dueDate
        isOpen
        maxPoints
        submissionCount
        submissions {
          studentCode
          status
          submittedAt
        }
      }
    }
    """;

await ShowQueryAsync("Man hinh danh sach bai tap", listQuery);
await ShowQueryAsync("Man hinh chi tiet bai tap", detailQuery);
await CompareWithRestAsync("/api/assignments", listQuery);
await CompareWithRestAsync("/api/assignments/1", detailQuery);

Console.WriteLine();
Console.WriteLine("Thu truy van sai de xem loi GraphQL:");
await ShowQueryAsync("Truy van loi", "{ assignments { id unknownField } }");

async Task ShowQueryAsync(string title, string query)
{
    using var response = await PostGraphqlAsync(query);
    var body = await response.Content.ReadAsStringAsync();
    Console.WriteLine();
    Console.WriteLine($"{title} - HTTP {(int)response.StatusCode}");
    Console.WriteLine(FormatJson(body));
}

async Task CompareWithRestAsync(string restPath, string query)
{
    using var restResponse = await http.GetAsync(restPath);
    restResponse.EnsureSuccessStatusCode();
    var restJson = await restResponse.Content.ReadAsStringAsync();

    using var graphqlResponse = await PostGraphqlAsync(query);
    graphqlResponse.EnsureSuccessStatusCode();
    var graphqlJson = await graphqlResponse.Content.ReadAsStringAsync();

    Console.WriteLine();
    Console.WriteLine($"So sanh payload {restPath}:");
    Console.WriteLine($"REST: {Encoding.UTF8.GetByteCount(restJson)} bytes");
    Console.WriteLine($"GraphQL: {Encoding.UTF8.GetByteCount(graphqlJson)} bytes");
}

Task<HttpResponseMessage> PostGraphqlAsync(string query) =>
    http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));

static string FormatJson(string json) =>
    JsonSerializer.Serialize(JsonDocument.Parse(json).RootElement,
        new JsonSerializerOptions { WriteIndented = true });

record GraphqlRequest(string Query);
