using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.FirstOrDefault() ?? "http://localhost:5200/";
if (!baseUrl.EndsWith('/'))
{
    baseUrl += "/";
}

using var http = new HttpClient
{
    BaseAddress = new Uri(baseUrl),
    Timeout = TimeSpan.FromSeconds(15)
};

const string compactQuery = """
    query {
      books {
        id
        title
      }
    }
    """;

const string fullQuery = """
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

const string invalidQuery = """
    query {
      books {
        id
        price
      }
    }
    """;

try
{
    await SendQueryAsync(http, "Truy van rut gon - id va title", compactQuery);
    await SendQueryAsync(http, "Truy van day du - tat ca field", fullQuery);
    await SendQueryAsync(http, "Truy van loi - field price", invalidQuery);
}
catch (HttpRequestException exception)
{
    Console.Error.WriteLine(
        $"Khong ket noi duoc toi {baseUrl}. Hay chay API truoc. Chi tiet: {exception.Message}");
    Environment.ExitCode = 1;
}

static async Task SendQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine();
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    using var response = await http.PostAsJsonAsync("graphql", new GraphqlRequest(query));
    var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();
    if (!response.IsSuccessStatusCode)
    {
        var errors = body?.Errors is { Length: > 0 }
            ? string.Join("; ", body.Errors)
            : "Khong co noi dung loi.";
        Console.WriteLine($"Loi {(int)response.StatusCode}: {errors}");
        return;
    }

    Console.WriteLine(JsonSerializer.Serialize(
        body?.Data,
        new JsonSerializerOptions { WriteIndented = true }));
}

sealed record GraphqlRequest(string Query);
sealed record GraphqlResponse(JsonElement? Data, string[]? Errors);
