using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5200";
if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var serviceUri))
{
    Console.Error.WriteLine($"URL khong hop le: {baseUrl}");
    return;
}

using var client = new HttpClient
{
    BaseAddress = serviceUri,
    Timeout = TimeSpan.FromSeconds(10)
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

await SendQueryAsync(client, "Truy van rut gon (id, title)", compactQuery);
await SendQueryAsync(client, "Truy van day du cac truong", fullQuery);
await SendQueryAsync(client, "Truy van loi (price khong ho tro)", invalidQuery);

static async Task SendQueryAsync(HttpClient client, string label, string query)
{
    Console.WriteLine($"\n--- {label} ---");

    try
    {
        using var response = await client.PostAsJsonAsync("/graphql", new { query });
        var responseBody = await response.Content.ReadAsStringAsync();

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(responseBody);
        }
        catch (JsonException)
        {
            Console.WriteLine(
                $"HTTP {(int)response.StatusCode} {response.StatusCode}; phan hoi khong phai JSON: {responseBody}");
            return;
        }

        using (document)
        {
            var root = document.RootElement;
            if (!response.IsSuccessStatusCode)
            {
                Console.WriteLine($"HTTP {(int)response.StatusCode} {response.StatusCode}");
                PrintErrors(root);
                return;
            }

            if (root.TryGetProperty("errors", out var errors) &&
                errors.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined)
            {
                PrintErrors(root);
                return;
            }

            if (!root.TryGetProperty("data", out var data))
            {
                Console.WriteLine("Phan hoi thanh cong nhung khong co truong data.");
                return;
            }

            Console.WriteLine(JsonSerializer.Serialize(data, new JsonSerializerOptions
            {
                WriteIndented = true
            }));
        }
    }
    catch (HttpRequestException exception)
    {
        Console.WriteLine($"Khong ket noi duoc toi API: {exception.Message}");
    }
    catch (TaskCanceledException exception)
    {
        Console.WriteLine($"Yeu cau toi API qua thoi gian cho: {exception.Message}");
    }
}

static void PrintErrors(JsonElement root)
{
    if (root.TryGetProperty("errors", out var errors) &&
        errors.ValueKind == JsonValueKind.Array)
    {
        foreach (var error in errors.EnumerateArray())
        {
            Console.WriteLine($"GraphQL error: {error}");
        }

        return;
    }

    Console.WriteLine($"API tu choi yeu cau: {root.GetRawText()}");
}
