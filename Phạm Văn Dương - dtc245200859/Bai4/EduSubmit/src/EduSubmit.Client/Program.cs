using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

var baseUrl = (args.FirstOrDefault() ?? "http://localhost:5000").TrimEnd('/');
using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };
var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };

Console.WriteLine($"EduSubmit client -> {baseUrl}/graphql");
await RunQueryAsync("Danh sach gon cho sinh vien", "query { assignments { id title isOpen } }");
await RunQueryAsync("Bang dieu khien cho giang vien", "query { assignments { id title dueDate submissionCount } }");
await RunQueryAsync("Thi nghiem loi - truong khong ho tro", "query { assignments { id score } }");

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
