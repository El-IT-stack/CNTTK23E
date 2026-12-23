using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0] : "http://localhost:5200";
using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };

var jsonOptions = new JsonSerializerOptions { WriteIndented = true };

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

await SendQueryAsync(http, "Truy van rut gon - chi can id va title", compactQuery, jsonOptions);
await SendQueryAsync(http, "Truy van day du - tat ca cac truong", fullQuery, jsonOptions);
await SendQueryAsync(http, "Truy van loi - yeu cau truong khong ho tro", invalidQuery, jsonOptions);

static async Task SendQueryAsync(HttpClient http, string title, string query, JsonSerializerOptions options)
{
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    try
    {
        var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
        var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

        if (!response.IsSuccessStatusCode)
        {
            var errMsg = body?.Errors != null ? string.Join("; ", body.Errors.Select(e => e.Message)) : "Loi khong xac dinh";
            Console.WriteLine($"Loi {(int)response.StatusCode}: {errMsg}");
            Console.WriteLine();
            return;
        }

        Console.WriteLine(JsonSerializer.Serialize(body?.Data, options));
        Console.WriteLine();
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi ket noi may chu: {ex.Message}");
    }
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, GraphqlError[]? Errors);
record GraphqlError(string Message);