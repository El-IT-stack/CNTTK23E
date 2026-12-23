using System.Net.Http.Json;
using System.Text.Json;

var endpoint = args.FirstOrDefault(a => Uri.TryCreate(a, UriKind.Absolute, out _)) ?? "http://localhost:5200/graphql";
using var client = new HttpClient();
var queries = new (string Name, string Query)[]
{
    ("Truy van gon", "query { books { id title } }"),
    ("Truy van day du", "query { books { id title author year genre } }"),
    ("Truy van loi", "query { books { id title price } }")
};

foreach (var (name, query) in queries)
{
    Console.WriteLine($"--- {name} ---");
    try
    {
        using var response = await client.PostAsJsonAsync(endpoint, new { query });
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Console.WriteLine($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
        if (document.RootElement.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array)
        {
            foreach (var error in errors.EnumerateArray())
                Console.WriteLine($"GraphQL error: {error.GetProperty("message").GetString()}");
        }
        else if (document.RootElement.TryGetProperty("data", out var data))
            Console.WriteLine(JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
    }
    catch (HttpRequestException ex)
    {
        Console.Error.WriteLine($"Khong ket noi duoc toi {endpoint}: {ex.Message}");
        Console.Error.WriteLine("Hay chay API truoc: dotnet run --project src/BookGraphql.Api --urls http://localhost:5200");
        Environment.ExitCode = 1;
        break;
    }
}
