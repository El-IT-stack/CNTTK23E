using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

var baseUrl = (args.FirstOrDefault() ?? "http://localhost:5200").TrimEnd('/');
using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };
var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };

Console.WriteLine($"BookGraphql client -> {baseUrl}/graphql");
await RunQueryAsync("Book 1 - danh sach sach", "query { books { id title author year genre } }");
await RunQueryAsync("Book 2 - loc theo genre", "query { books(genre: \"Web\") { id title } }");
await RunQueryAsync("Book 3 - chi tiet bang variable", "query ChiTiet($id: ID!) { book(id: $id) { title author year } }", new() { ["id"] = "3" });
await RunQueryAsync("Thi nghiem loi - field khong ton tai", "query { books { id price } }");

async Task RunQueryAsync(string name, string query, Dictionary<string, object?>? variables = null)
{
    Console.WriteLine($"\n--- {name} ---");
    using var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query, variables));
    using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    var root = document.RootElement;
    Console.WriteLine($"HTTP {(int)response.StatusCode}");
    if (root.TryGetProperty("errors", out var errors))
    {
        Console.WriteLine("errors:");
        Console.WriteLine(JsonSerializer.Serialize(errors, jsonOptions));
        return;
    }
    if (!response.IsSuccessStatusCode || !root.TryGetProperty("data", out var data))
    {
        Console.WriteLine("Response khong co data hop le.");
        return;
    }
    Console.WriteLine(JsonSerializer.Serialize(data, jsonOptions));
}

public sealed record GraphqlRequest(
    [property: JsonPropertyName("query")] string Query,
    [property: JsonPropertyName("variables")] Dictionary<string, object?>? Variables);
