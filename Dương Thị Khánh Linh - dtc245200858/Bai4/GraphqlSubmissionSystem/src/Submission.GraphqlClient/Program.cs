using System.Text;
using System.Text.Json;

using var client = new HttpClient { BaseAddress = new Uri("http://localhost:5000") };

var restBytes = await ReadRestListAsync(client);
var graphqlBytes = await SendGraphqlAsync(client, "Man hinh danh sach sinh vien",
    "{ assignments { id title isOpen } }");
await SendGraphqlAsync(client, "Bang dieu khien giang vien",
    "{ assignments { id title dueDate submissionCount } }");
await SendGraphqlAsync(client, "Truy van loi",
    "{ assignments { id title score } }");

if (restBytes is not null && graphqlBytes is not null)
{
    var savedBytes = restBytes.Value - graphqlBytes.Value;
    var percentage = restBytes.Value == 0 ? 0 : savedBytes * 100d / restBytes.Value;
    Console.WriteLine($"\nREST: {restBytes} bytes; GraphQL: {graphqlBytes} bytes.");
    Console.WriteLine($"Difference: {savedBytes} bytes ({percentage:F1}% {(savedBytes >= 0 ? "less" : "more")} for GraphQL).");
}

static async Task<int?> ReadRestListAsync(HttpClient client)
{
    Console.WriteLine("\n--- REST: danh sach day du ---");
    try
    {
        using var response = await client.GetAsync("/api/assignments");
        var body = await response.Content.ReadAsByteArrayAsync();
        Console.WriteLine($"HTTP {(int)response.StatusCode} {response.StatusCode}");
        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine(Encoding.UTF8.GetString(body));
            return null;
        }

        using var document = JsonDocument.Parse(body);
        Console.WriteLine(document.RootElement);
        return body.Length;
    }
    catch (HttpRequestException exception)
    {
        Console.WriteLine($"Could not reach the REST API: {exception.Message}");
        return null;
    }
    catch (JsonException exception)
    {
        Console.WriteLine($"REST API returned invalid JSON: {exception.Message}");
        return null;
    }
}

static async Task<int?> SendGraphqlAsync(HttpClient client, string label, string query)
{
    Console.WriteLine($"\n--- {label} ---");
    try
    {
        using var response = await client.PostAsync("/graphql",
            new StringContent(JsonSerializer.Serialize(new { query }), Encoding.UTF8, "application/json"));
        var body = await response.Content.ReadAsByteArrayAsync();
        Console.WriteLine($"HTTP {(int)response.StatusCode} {response.StatusCode}");
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        if (root.TryGetProperty("errors", out var errors))
        {
            Console.WriteLine($"GraphQL errors: {errors}");
            return null;
        }

        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine($"Request failed: {Encoding.UTF8.GetString(body)}");
            return null;
        }

        if (root.TryGetProperty("data", out var data))
        {
            Console.WriteLine(data);
            return body.Length;
        }

        Console.WriteLine("Response did not contain data.");
        return null;
    }
    catch (HttpRequestException exception)
    {
        Console.WriteLine($"Could not reach the GraphQL API: {exception.Message}");
        return null;
    }
    catch (JsonException exception)
    {
        Console.WriteLine($"GraphQL API returned invalid JSON: {exception.Message}");
        return null;
    }
}
