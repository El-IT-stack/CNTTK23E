using System.Net.Http.Json;
using System.Text.Encodings.Web;
using System.Text.Json;

var endpoint = args.FirstOrDefault() ?? "http://localhost:5200/graphql";
using var http = new HttpClient();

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

await SendQueryAsync(http, endpoint, "Truy vấn rút gọn", compactQuery);
await SendQueryAsync(http, endpoint, "Truy vấn đầy đủ", fullQuery);
await SendQueryAsync(http, endpoint, "Truy vấn lỗi", invalidQuery);

static async Task SendQueryAsync(HttpClient http, string endpoint, string title, string query, object? variables = null)
{
    Console.WriteLine($"\n{title}: {string.Join(' ', query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))}");

    try
    {
        using var response = await http.PostAsJsonAsync(endpoint, new GraphqlRequest(query, variables));
        var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

        if (!response.IsSuccessStatusCode)
        {
            var errors = body?.Errors is { Length: > 0 }
                ? string.Join(Environment.NewLine, body.Errors)
                : "May chu tra ve loi nhung khong co noi dung errors.";
            Console.WriteLine($"HTTP {(int)response.StatusCode} {response.StatusCode}");
            Console.WriteLine($"Errors: {JsonSerializer.Serialize(body?.Errors ?? [errors], new JsonSerializerOptions
            {
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            })}");
            return;
        }

        Console.WriteLine($"HTTP {(int)response.StatusCode} {response.StatusCode}");
        Console.WriteLine(JsonSerializer.Serialize(body?.Data, new JsonSerializerOptions
        {
            WriteIndented = false
        }));
    }
    catch (HttpRequestException exception)
    {
        Console.WriteLine($"Khong ket noi duoc den {endpoint}: {exception.Message}");
    }
}

record GraphqlRequest(string Query, object? Variables = null);
record GraphqlResponse(JsonElement? Data, string[]? Errors);
