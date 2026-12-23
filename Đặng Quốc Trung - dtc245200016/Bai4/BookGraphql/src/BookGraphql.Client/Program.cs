using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.Length > 0
    ? args[0].TrimEnd('/')
    : "http://localhost:5200";

using var httpClient = new HttpClient { BaseAddress = new Uri(baseUrl) };

var queries = new (string Name, string Query)[]
{
    ("Truy van 1 - Gon", """
        query {
          books {
            id
            title
          }
        }
        """),
    ("Truy van 2 - Day du", """
        query {
          books {
            id
            title
            author
            year
            genre
          }
        }
        """),
    ("Truy van 3 - Co y sai", """
        query {
          books {
            id
            price
          }
        }
        """)
};

try
{
    foreach (var (name, query) in queries)
    {
        await SendQueryAsync(httpClient, name, query);
    }
}
catch (HttpRequestException exception)
{
    Console.Error.WriteLine($"Khong the ket noi may chu {baseUrl}: {exception.Message}");
    Environment.ExitCode = 1;
}

static async Task SendQueryAsync(HttpClient client, string name, string query)
{
    Console.WriteLine($"\n=== {name} ===");
    using var response = await client.PostAsJsonAsync("/graphql", new { query });
    var body = await response.Content.ReadAsStringAsync();

    Console.WriteLine($"HTTP {(int)response.StatusCode} {response.StatusCode}");

    using var document = JsonDocument.Parse(body);
    var root = document.RootElement;

    if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array)
    {
        foreach (var error in errors.EnumerateArray())
        {
            Console.WriteLine($"Loi: {error.GetString()}");
        }

        return;
    }

    if (!response.IsSuccessStatusCode)
    {
        Console.WriteLine($"Phan hoi loi: {body}");
        return;
    }

    if (root.TryGetProperty("data", out var data))
    {
        Console.WriteLine(JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
    }
    else
    {
        Console.WriteLine("Phan hoi khong co data.");
    }
}
