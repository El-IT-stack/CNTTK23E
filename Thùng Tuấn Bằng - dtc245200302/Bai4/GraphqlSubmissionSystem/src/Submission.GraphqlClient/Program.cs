using System.Net.Http.Json;
using System.Text.Json;

using var http = new HttpClient { BaseAddress = new Uri("http://localhost:5200") };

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

await SendQueryAsync(http, "Truy van rut gon chi can id va title", compactQuery);
await SendQueryAsync(http, "Truy van day du tat ca cac truong", fullQuery);
await SendQueryAsync(http, "Truy van loi yeu cau truong khong ho tro", invalidQuery);

static async Task SendQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine($"\n=== {title} ===");
    try
    {
        var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
        var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine($"Loi {(int)response.StatusCode}: {string.Join("; ", body?.Errors ?? [])}");
            return;
        }

        Console.WriteLine(JsonSerializer.Serialize(body?.Data, new JsonSerializerOptions { WriteIndented = true }));
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi ket noi: {ex.Message}");
    }
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);