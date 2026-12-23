using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

Console.OutputEncoding = Encoding.UTF8;

const string endpoint = "http://localhost:5200/graphql";
JsonSerializerOptions prettyJson = new() { WriteIndented = true };

using var httpClient = new HttpClient();

await SendQueryAsync(
    httpClient,
    endpoint,
    "1. Truy van rut gon (id, title)",
    "query { books { id title } }",
    prettyJson);

await SendQueryAsync(
    httpClient,
    endpoint,
    "2. Truy van day du (id, title, author, year, genre)",
    "query { books { id title author year genre } }",
    prettyJson);

await SendQueryAsync(
    httpClient,
    endpoint,
    "3. Truy van loi (truong price khong ton tai)",
    "query { books { id title price } }",
    prettyJson);

static async Task SendQueryAsync(
    HttpClient client,
    string url,
    string label,
    string query,
    JsonSerializerOptions jsonOptions)
{
    Console.WriteLine($"=== {label} ===");
    Console.WriteLine($"Query: {query}");

    try
    {
        using var response = await client.PostAsJsonAsync(url, new { query });
        var rawJson = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine($"HTTP {(int)response.StatusCode} ({response.StatusCode})");

            if (!string.IsNullOrWhiteSpace(rawJson))
            {
                var errorRoot = JsonSerializer.Deserialize<JsonElement>(rawJson);
                if (errorRoot.TryGetProperty("errors", out var errorsElement))
                {
                    Console.WriteLine("Errors:");
                    Console.WriteLine(JsonSerializer.Serialize(errorsElement, jsonOptions));
                }
                else
                {
                    Console.WriteLine(rawJson);
                }
            }

            Console.WriteLine();
            return;
        }

        var root = JsonSerializer.Deserialize<JsonElement>(rawJson);
        Console.WriteLine($"HTTP {(int)response.StatusCode} ({response.StatusCode})");

        if (root.TryGetProperty("data", out var dataElement))
        {
            Console.WriteLine("Data:");
            Console.WriteLine(JsonSerializer.Serialize(dataElement, jsonOptions));
        }
        else
        {
            Console.WriteLine(rawJson);
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Loi khi gui truy van: {ex.Message}");
    }

    Console.WriteLine();
}
