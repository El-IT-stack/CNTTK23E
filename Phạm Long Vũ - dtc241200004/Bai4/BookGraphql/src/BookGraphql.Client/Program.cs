using System.Net.Http.Json;
using System.Text.Json;

var apiBaseUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5200";
using var http = new HttpClient { BaseAddress = new Uri(apiBaseUrl) };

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
    price
  }
}
""";

try
{
    await SendQueryAsync(http, "Truy van rut gon - chi can id va title", compactQuery);
    await SendQueryAsync(http, "Truy van day du - tat ca cac truong", fullQuery);
    await SendQueryAsync(http, "Truy van loi - yeu cau truong khong ho tro", invalidQuery);
}
catch (HttpRequestException ex)
{
    Console.WriteLine($"Loi ket noi den may chu ({apiBaseUrl}): {ex.Message}");
}

static async Task SendQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    using var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
    var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

    if (!response.IsSuccessStatusCode)
    {
        var errorText = body?.Errors is { Length: > 0 }
            ? string.Join("; ", body.Errors)
            : response.ReasonPhrase;
        Console.WriteLine($"Loi {(int)response.StatusCode}: {errorText}");
        Console.WriteLine();
        return;
    }

    var options = new JsonSerializerOptions { WriteIndented = true };
    Console.WriteLine(JsonSerializer.Serialize(body?.Data, options));
    Console.WriteLine();
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);
