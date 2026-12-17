using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

Console.OutputEncoding = Encoding.UTF8;

using var client = new HttpClient
{
    BaseAddress = new Uri("http://localhost:5200")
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

await RunQueryAsync(client, "1. Truy vấn rút gọn (id, title)", compactQuery);
await RunQueryAsync(client, "2. Truy vấn đầy đủ (5 trường)", fullQuery);
await RunQueryAsync(client, "3. Truy vấn lỗi (trường 'price')", invalidQuery);

static async Task RunQueryAsync(HttpClient client, string label, string query)
{
    Console.WriteLine($"=== {label} ===");

    try
    {
        using var httpResponse = await client.PostAsJsonAsync("/graphql", new { query });
        var result = await httpResponse.Content.ReadFromJsonAsync<GraphqlResponse>();

        if (!httpResponse.IsSuccessStatusCode || result?.Errors is { Length: > 0 })
        {
            var statusCode = (int)httpResponse.StatusCode;
            var errorText = result?.Errors is { Length: > 0 }
                ? string.Join(" | ", result.Errors)
                : httpResponse.ReasonPhrase ?? "Unknown error";
            Console.WriteLine($"[Lỗi HTTP {statusCode}] {errorText}");
            Console.WriteLine();
            return;
        }

        if (result?.Data is { } data &&
            data.TryGetProperty("books", out var booksElement) &&
            booksElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var book in booksElement.EnumerateArray())
            {
                var fields = book.EnumerateObject()
                    .Select(prop => $"{prop.Name}={prop.Value}");
                Console.WriteLine($"  - {string.Join(" | ", fields)}");
            }
        }
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"[Lỗi kết nối] Không thể kết nối tới {client.BaseAddress}graphql: {ex.Message}");
    }

    Console.WriteLine();
}

public sealed record GraphqlResponse(JsonElement? Data, string[]? Errors);
