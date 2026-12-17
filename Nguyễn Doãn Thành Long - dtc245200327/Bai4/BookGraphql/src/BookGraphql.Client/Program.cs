using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.Length > 0 && !string.IsNullOrWhiteSpace(args[0])
    ? args[0].TrimEnd('/')
    : "http://localhost:5200";

using var http = new HttpClient
{
    BaseAddress = new Uri(baseUrl)
};

var compactQuery = """
    query {
      books {
        id
        title
      }
    }
    """;

var fullQuery = """
    query {
      books {
        id
        title
        author
        year
        genre
      }
    }
    """;

var invalidQuery = """
    query {
      books {
        id
        title
        price
      }
    }
    """;

await SendQueryAsync(http, "1. Truy van rut gon (id, title)", compactQuery);
await SendQueryAsync(http, "2. Truy van day du (5 truong)", fullQuery);
await SendQueryAsync(http, "3. Truy van loi (truong price khong ho tro)", invalidQuery);

static async Task SendQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine($"=== {title} ===");

    using var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
    var rawBody = await response.Content.ReadAsStringAsync();

    GraphqlResponse? payload = null;
    if (!string.IsNullOrWhiteSpace(rawBody))
    {
        try
        {
            payload = JsonSerializer.Deserialize<GraphqlResponse>(rawBody, ClientJson.Web);
        }
        catch (JsonException)
        {
            payload = null;
        }
    }

    if (!response.IsSuccessStatusCode)
    {
        var errors = payload?.Errors is { Length: > 0 }
            ? string.Join("; ", payload.Errors)
            : rawBody;
        Console.WriteLine($"Loi {(int)response.StatusCode}: {errors}");
        Console.WriteLine();
        return;
    }

    var formattedData = JsonSerializer.Serialize(payload?.Data, ClientJson.Indented);
    Console.WriteLine(formattedData);
    Console.WriteLine();
}

static class ClientJson
{
    public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    public static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
}

sealed record GraphqlRequest(string Query);

sealed record GraphqlResponse(JsonElement? Data, string[]? Errors);
