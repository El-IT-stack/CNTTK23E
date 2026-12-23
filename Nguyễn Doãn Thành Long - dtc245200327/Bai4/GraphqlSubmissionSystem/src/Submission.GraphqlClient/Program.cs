using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.Length > 0 && !string.IsNullOrWhiteSpace(args[0])
    ? args[0].TrimEnd('/')
    : "http://localhost:5000";

using var http = new HttpClient
{
    BaseAddress = new Uri(baseUrl)
};

var studentListQuery = """
    query {
      assignments {
        id
        title
        isOpen
        maxPoints
      }
    }
    """;

var teacherDashboardQuery = """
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

await SendQueryAsync(http, "1. Man hinh danh sach sinh vien (id, title, isOpen, maxPoints)", studentListQuery);
await SendQueryAsync(http, "2. Bang dieu khien giang vien (id, title, dueDate, submissionCount)", teacherDashboardQuery);
await SendQueryAsync(http, "3. Truy van loi (truong score khong ho tro)", invalidQuery);

await ComparePayloadSizesAsync(http);

static async Task SendQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine($"=== {title} ===");

    using var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
    var rawBody = await response.Content.ReadAsStringAsync();

    GraphqlResponse? payload = null;
    if (!string.IsNullOrWhiteSpace(rawBody))
    {
        try
        {
            payload = JsonSerializer.Deserialize<GraphqlResponse>(rawBody, ClientJson.Web);
        }
        catch (JsonException)
        {
            payload = null;
        }
    }

    if (!response.IsSuccessStatusCode)
    {
        var errors = payload?.Errors is { Length: > 0 }
            ? string.Join("; ", payload.Errors)
            : rawBody;
        Console.WriteLine($"Loi {(int)response.StatusCode}: {errors}");
        Console.WriteLine();
        return;
    }

    var formattedData = JsonSerializer.Serialize(payload?.Data, ClientJson.Indented);
    Console.WriteLine(formattedData);
    Console.WriteLine();
}

static async Task ComparePayloadSizesAsync(HttpClient http)
{
    Console.WriteLine("=== 4. So sanh kich thuoc phan hoi (REST vs GraphQL cho id, title, isOpen) ===");

    var restBytes = await http.GetByteArrayAsync("/api/assignments");

    using var graphqlResponse = await http.PostAsJsonAsync(
        "/graphql",
        new GraphqlRequest("{ assignments { id title isOpen } }"));

    if (!graphqlResponse.IsSuccessStatusCode)
    {
        Console.WriteLine($"Loi {(int)graphqlResponse.StatusCode} khi do GraphQL.");
        return;
    }

    var graphqlBytes = await graphqlResponse.Content.ReadAsByteArrayAsync();
    var savedBytes = restBytes.Length - graphqlBytes.Length;
    var savedPercent = restBytes.Length > 0
        ? (double)savedBytes / restBytes.Length * 100.0
        : 0.0;

    Console.WriteLine($"REST    (GET /api/assignments) : {restBytes.Length} bytes");
    Console.WriteLine($"GraphQL (id, title, isOpen)    : {graphqlBytes.Length} bytes");
    Console.WriteLine($"Tiet kiem bang thong           : {savedBytes} bytes ({savedPercent:F1}%)");
}

static class ClientJson
{
    public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    public static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
}

sealed record GraphqlRequest(string Query);

sealed record GraphqlResponse(JsonElement? Data, string[]? Errors);
