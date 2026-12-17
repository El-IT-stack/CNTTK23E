using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5000";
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

var compactGraphqlBytes = await SendGraphqlQueryAsync(
    client,
    "Danh sach gon cho sinh vien (id, title, isOpen)",
    compactQuery);
await SendGraphqlQueryAsync(
    client,
    "Bang dieu khien giang vien (id, title, dueDate, submissionCount)",
    dashboardQuery);
await SendGraphqlQueryAsync(
    client,
    "Truy van loi (score khong ho tro)",
    invalidQuery);
var restBytes = await ReadRestAssignmentsAsync(client);

Console.WriteLine("\n--- So sanh kich thuoc than phan hoi ---");
Console.WriteLine($"REST GET /api/assignments: {FormatByteCount(restBytes)}");
Console.WriteLine($"GraphQL POST /graphql (danh sach gon): {FormatByteCount(compactGraphqlBytes)}");
if (restBytes is { } restCount && compactGraphqlBytes is { } graphqlCount)
{
    Console.WriteLine($"GraphQL tiet kiem {restCount - graphqlCount} byte so voi REST.");
}

static async Task<int?> SendGraphqlQueryAsync(
    HttpClient client,
    string label,
    string query)
{
    Console.WriteLine($"\n--- {label} ---");

    try
    {
        using var response = await client.PostAsJsonAsync("/graphql", new { query });
        var responseBody = await response.Content.ReadAsByteArrayAsync();
        using var document = ParseJson(responseBody, response.StatusCode.ToString());
        if (document is null)
        {
            return null;
        }

        var root = document.RootElement;
        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine($"HTTP {(int)response.StatusCode} {response.StatusCode}");
            PrintErrors(root);
            return null;
        }

        if (HasErrors(root))
        {
            PrintErrors(root);
            return null;
        }

        if (!root.TryGetProperty("data", out var data))
        {
            Console.WriteLine("Phan hoi thanh cong nhung khong co truong data.");
            return null;
        }

        PrintJson(data);
        return responseBody.Length;
    }
    catch (HttpRequestException exception)
    {
        Console.WriteLine($"Khong ket noi duoc toi API: {exception.Message}");
    }
    catch (TaskCanceledException exception)
    {
        Console.WriteLine($"Yeu cau toi API qua thoi gian cho: {exception.Message}");
    }

    return null;
}

static async Task<int?> ReadRestAssignmentsAsync(HttpClient client)
{
    Console.WriteLine("\n--- REST: GET /api/assignments ---");

    try
    {
        using var response = await client.GetAsync("/api/assignments");
        var responseBody = await response.Content.ReadAsByteArrayAsync();
        using var document = ParseJson(responseBody, response.StatusCode.ToString());
        if (document is null)
        {
            return null;
        }

        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine($"REST tra ve HTTP {(int)response.StatusCode} {response.StatusCode}.");
            return null;
        }

        PrintJson(document.RootElement);
        return responseBody.Length;
    }
    catch (HttpRequestException exception)
    {
        Console.WriteLine($"Khong ket noi duoc toi REST API: {exception.Message}");
    }
    catch (TaskCanceledException exception)
    {
        Console.WriteLine($"Yeu cau REST qua thoi gian cho: {exception.Message}");
    }

    return null;
}

static JsonDocument? ParseJson(byte[] responseBody, string status)
{
    try
    {
        return JsonDocument.Parse(responseBody);
    }
    catch (JsonException)
    {
        Console.WriteLine($"HTTP {status}; phan hoi khong phai JSON: {System.Text.Encoding.UTF8.GetString(responseBody)}");
        return null;
    }
}

static bool HasErrors(JsonElement root) =>
    root.TryGetProperty("errors", out var errors) &&
    errors.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined;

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

static void PrintJson(JsonElement value) =>
    Console.WriteLine(JsonSerializer.Serialize(value, new JsonSerializerOptions
    {
        WriteIndented = true
    }));

static string FormatByteCount(int? byteCount) =>
    byteCount is { } count ? $"{count} bytes" : "khong co so lieu";
