using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;

var baseAddress = args.Length > 0 ? new Uri(args[0]) : new Uri("http://localhost:5000/");
using var httpClient = new HttpClient { BaseAddress = baseAddress };

var compactQuery = """
                   query {
                       assignments {
                           id
                           title
                           isOpen
                       }
                   }
                   """;
var dashboardQuery = """
                     query {
                         assignments {
                             id
                             title
                             dueDate
                             submissionCount
                         }
                     }
                     """;
var invalidQuery = """
                   query {
                       assignments {
                           id
                           score
                       }
                   }
                   """;

var graphQlListBytes = await SendGraphqlQueryAsync(
    httpClient,
    "Student list (id, title, isOpen)",
    compactQuery);
await SendGraphqlQueryAsync(
    httpClient,
    "Instructor dashboard (id, title, dueDate, submissionCount)",
    dashboardQuery);
await SendGraphqlQueryAsync(httpClient, "Unsupported field error", invalidQuery);

var restListBytes = await MeasureRestListAsync(httpClient);
if (restListBytes is int restBytes && graphQlListBytes is int graphQlBytes)
{
    var reduction = (restBytes - graphQlBytes) * 100d / restBytes;
    Console.WriteLine(
        $"\nList response body: REST GET /api/assignments = {restBytes} bytes; " +
        $"GraphQL POST /graphql = {graphQlBytes} bytes " +
        $"({reduction.ToString("F1", CultureInfo.InvariantCulture)}% fewer bytes).");
}

static async Task<int?> SendGraphqlQueryAsync(HttpClient httpClient, string title, string query)
{
    Console.WriteLine($"\n--- {title} ---");

    try
    {
        using var response = await httpClient.PostAsJsonAsync("graphql", new GraphqlRequest(query));
        var responseBytes = await response.Content.ReadAsByteArrayAsync();
        Console.WriteLine($"HTTP {(int)response.StatusCode} {response.StatusCode}");

        using var document = JsonDocument.Parse(responseBytes);
        var root = document.RootElement;
        if (root.TryGetProperty("errors", out var errors))
        {
            foreach (var error in errors.EnumerateArray())
            {
                Console.WriteLine($"Error: {error.GetString()}");
            }
        }

        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        if (root.TryGetProperty("data", out var data))
        {
            Console.WriteLine(JsonSerializer.Serialize(data, new JsonSerializerOptions
            {
                WriteIndented = true
            }));
        }

        return responseBytes.Length;
    }
    catch (HttpRequestException exception)
    {
        Console.WriteLine($"Could not connect to the API: {exception.Message}");
        return null;
    }
}

static async Task<int?> MeasureRestListAsync(HttpClient httpClient)
{
    try
    {
        using var response = await httpClient.GetAsync("api/assignments");
        var responseBytes = await response.Content.ReadAsByteArrayAsync();
        Console.WriteLine(
            $"\nREST GET /api/assignments: HTTP {(int)response.StatusCode}, " +
            $"{responseBytes.Length} response-body bytes.");

        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine(System.Text.Encoding.UTF8.GetString(responseBytes));
            return null;
        }

        return responseBytes.Length;
    }
    catch (HttpRequestException exception)
    {
        Console.WriteLine($"Could not connect to the REST endpoint: {exception.Message}");
        return null;
    }
}

sealed record GraphqlRequest(string Query);
