using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

Console.OutputEncoding = Encoding.UTF8;

const string baseUrl = "http://localhost:5201";
const string graphqlEndpoint = $"{baseUrl}/graphql";
const string restAssignmentsEndpoint = $"{baseUrl}/api/assignments";

JsonSerializerOptions prettyJson = new() { WriteIndented = true };
using var httpClient = new HttpClient();

// 1. Truy van hop le 1: Man hinh danh sach bai tap (chi lay id, title, submissionCount)
await SendQueryAsync(
    httpClient,
    graphqlEndpoint,
    "1. Truy van hop le (man hinh danh sach: id, title, submissionCount)",
    "query { assignments { id title submissionCount } }",
    prettyJson);

// 2. Truy van hop le 2: Lay day du 5 truong
await SendQueryAsync(
    httpClient,
    graphqlEndpoint,
    "2. Truy van hop le (day du: id, title, description, isOpen, submissionCount)",
    "query { assignments { id title description isOpen submissionCount } }",
    prettyJson);

// 3. Truy van loi: Yeu cau truong khong ton tai (secretKey) -> doc errors dung cach
await SendQueryAsync(
    httpClient,
    graphqlEndpoint,
    "3. Truy van loi (truong secretKey khong ton tai)",
    "query { assignments { id title secretKey } }",
    prettyJson);

// 4. So sanh so byte REST voi GraphQL cho man hinh danh sach bai tap
await CompareRestVsGraphqlBytesAsync(httpClient, restAssignmentsEndpoint, graphqlEndpoint);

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
        Console.WriteLine($"HTTP {(int)response.StatusCode} ({response.StatusCode})");

        if (string.IsNullOrWhiteSpace(rawJson))
        {
            Console.WriteLine("Phan hoi rong.");
            Console.WriteLine();
            return;
        }

        var root = JsonSerializer.Deserialize<JsonElement>(rawJson);

        if (!response.IsSuccessStatusCode)
        {
            if (root.TryGetProperty("errors", out var errorsElement) &&
                errorsElement.ValueKind == JsonValueKind.Array)
            {
                Console.WriteLine("Errors:");
                foreach (var error in errorsElement.EnumerateArray())
                {
                    var message = error.TryGetProperty("message", out var msgProp)
                        ? msgProp.GetString()
                        : error.GetRawText();
                    Console.WriteLine($"  - {message}");
                }
            }
            else
            {
                Console.WriteLine(rawJson);
            }

            Console.WriteLine();
            return;
        }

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

static async Task CompareRestVsGraphqlBytesAsync(
    HttpClient client,
    string restUrl,
    string graphqlUrl)
{
    Console.WriteLine("=== 4. So sanh so byte REST vs GraphQL (man hinh danh sach) ===");

    try
    {
        using var restResponse = await client.GetAsync(restUrl);
        var restBody = await restResponse.Content.ReadAsStringAsync();
        var restBytes = Encoding.UTF8.GetByteCount(restBody);

        const string listScreenQuery = "query { assignments { id title submissionCount } }";
        using var gqlResponse = await client.PostAsJsonAsync(graphqlUrl, new { query = listScreenQuery });
        var gqlBody = await gqlResponse.Content.ReadAsStringAsync();
        var gqlBytes = Encoding.UTF8.GetByteCount(gqlBody);

        var savedBytes = restBytes - gqlBytes;
        var reductionPercent = restBytes > 0 ? (double)savedBytes / restBytes * 100.0 : 0.0;

        Console.WriteLine($"REST    (GET /api/assignments):                          {restBytes} bytes");
        Console.WriteLine($"GraphQL (POST /graphql - id, title, submissionCount):    {gqlBytes} bytes");
        Console.WriteLine($"Tiet kiem duoc:                                          {savedBytes} bytes ({reductionPercent:F2}%)");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Loi khi so sanh byte: {ex.Message}");
    }

    Console.WriteLine();
}
