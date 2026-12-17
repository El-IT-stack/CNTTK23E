using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.Length > 0
    ? args[0].TrimEnd('/')
    : "http://localhost:5000";

using var httpClient = new HttpClient { BaseAddress = new Uri(baseUrl) };

var queries = new (string Name, string Query)[]
{
    ("Truy van 1 - Man hinh sinh vien", """
        query {
          assignments {
            id
            title
            isOpen
          }
        }
        """),
    ("Truy van 2 - Bang dieu khien giang vien", """
        query {
          assignments {
            id
            title
            dueDate
            submissionCount
          }
        }
        """),
    ("Truy van 3 - Co y sai", """
        query {
          assignments {
            id
            score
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

    await ComparePayloadSizesAsync(httpClient, queries[0].Query);
}
catch (HttpRequestException exception)
{
    Console.Error.WriteLine($"Khong the ket noi may chu {baseUrl}: {exception.Message}");
    Environment.ExitCode = 1;
}

static async Task ComparePayloadSizesAsync(HttpClient client, string studentScreenQuery)
{
    Console.WriteLine("\n=== So sanh byte REST va GraphQL ===");

    using var restResponse = await client.GetAsync("/api/assignments");
    var restBytes = await restResponse.Content.ReadAsByteArrayAsync();
    restResponse.EnsureSuccessStatusCode();

    using var graphqlResponse = await client.PostAsJsonAsync(
        "/graphql",
        new { query = studentScreenQuery });
    var graphqlBytes = await graphqlResponse.Content.ReadAsByteArrayAsync();
    graphqlResponse.EnsureSuccessStatusCode();

    var reductionPercent = restBytes.Length == 0
        ? 0
        : (restBytes.Length - graphqlBytes.Length) * 100.0 / restBytes.Length;

    Console.WriteLine($"REST: {restBytes.Length} bytes");
    Console.WriteLine($"GraphQL: {graphqlBytes.Length} bytes");
    Console.WriteLine($"Ty le giam: {reductionPercent:F2}%");
    Console.WriteLine("GraphQL it byte hon vi chi tra id, title, isOpen; giam byte khong dong nghia moi truy van luon nhanh hon.");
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
