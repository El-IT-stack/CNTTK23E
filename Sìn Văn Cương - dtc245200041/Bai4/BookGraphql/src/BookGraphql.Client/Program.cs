using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0] : "http://localhost:5200";
using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };

// 1. Truy vấn rút gọn (2 trường)
var compactQuery = """
query {
  books {
    id
    title
  }
}
""";

// 2. Truy vấn đầy đủ (5 trường)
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

// 3. Truy vấn lỗi (trường 'price' không tồn tại trong lược đồ)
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
    Console.WriteLine($"=== {title} ===");
    try
    {
        var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
        var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

        if (!response.IsSuccessStatusCode || body?.Errors is { Length: > 0 })
        {
            var errText = body?.Errors != null ? string.Join("; ", body.Errors) : response.ReasonPhrase;
            Console.WriteLine($"Loi {(int)response.StatusCode}: {errText}\n");
            return;
        }

        var formattedJson = JsonSerializer.Serialize(body?.Data, new JsonSerializerOptions
        {
            WriteIndented = true
        });
        Console.WriteLine(formattedJson);
        Console.WriteLine();
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi ket noi may chu: {ex.Message}\n");
    }
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);