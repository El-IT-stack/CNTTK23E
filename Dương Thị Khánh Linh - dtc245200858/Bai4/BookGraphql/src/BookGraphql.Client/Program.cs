using System.Net.Http.Json;
using System.Text.Json;

using var client = new HttpClient { BaseAddress = new Uri("http://localhost:5200") };

await SendQueryAsync(client, "Danh sach rut gon",
    "{ books { id title } }");
await SendQueryAsync(client, "Danh sach day du",
    "{ books { id title author year genre } }");
await SendQueryAsync(client, "Truy van loi",
    "{ books { id title price } }");

static async Task SendQueryAsync(HttpClient client, string label, string query)
{
    Console.WriteLine($"\n--- {label} ---");
    try
    {
        using var response = await client.PostAsJsonAsync("/graphql", new { query });
        Console.WriteLine($"HTTP {(int)response.StatusCode} {response.StatusCode}");
        var body = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        if (root.TryGetProperty("errors", out var errors))
        {
            Console.WriteLine($"GraphQL errors: {errors}");
            return;
        }

        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine($"Request failed: {body}");
            return;
        }

        if (root.TryGetProperty("data", out var data))
        {
            Console.WriteLine(data);
        }
        else
        {
            Console.WriteLine("Response did not contain data.");
        }
    }
    catch (HttpRequestException exception)
    {
        Console.WriteLine($"Could not reach the API: {exception.Message}");
    }
    catch (JsonException exception)
    {
        Console.WriteLine($"API returned invalid JSON: {exception.Message}");
    }
}
