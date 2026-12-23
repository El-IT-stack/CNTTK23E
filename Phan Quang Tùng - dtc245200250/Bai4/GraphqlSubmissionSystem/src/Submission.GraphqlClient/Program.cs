using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

Console.OutputEncoding = Encoding.UTF8;

var baseUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5000";
using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };

// Man hinh 1: Danh sach gon cho sinh vien
var compactQuery = """
query {
  assignments {
    id
    title
    isOpen
  }
}
""";

// Man hinh 2: Bang dieu khien giang vien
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

// BT1: Truy van co truong maxPoints moi them
var maxPointsQuery = """
query {
  assignments {
    id
    title
    maxPoints
  }
}
""";

// Truy van loi: yeu cau truong khong co trong luoc do
var invalidQuery = """
query {
  assignments {
    id
    score
  }
}
""";

await SendGraphqlQueryAsync(http, "Truy van gon cho danh sach bai tap (Sinh vien)", compactQuery);
Console.WriteLine();
await SendGraphqlQueryAsync(http, "Truy van cho bang dieu khien giang vien", dashboardQuery);
Console.WriteLine();
await SendGraphqlQueryAsync(http, "BT1 - Truy van co truong maxPoints", maxPointsQuery);
Console.WriteLine();
await SendGraphqlQueryAsync(http, "Truy van loi - truong khong ho tro", invalidQuery);
Console.WriteLine();

await ComparePayloadBytesAsync(http, compactQuery);
Console.WriteLine();
await RunBenchmark10CallsAsync(http);

static async Task SendGraphqlQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    try
    {
        var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
        var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

        if (!response.IsSuccessStatusCode)
        {
            var err = body?.Errors is { Length: > 0 }
                ? string.Join("; ", body.Errors)
                : "Yeu cau khong hop le.";
            Console.WriteLine($"Loi {(int)response.StatusCode}: {err}");
            return;
        }

        Console.WriteLine(JsonSerializer.Serialize(
            body?.Data,
            new JsonSerializerOptions { WriteIndented = true }));
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi ket noi ({nameof(HttpRequestException)}): {ex.Message}");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Loi khong mong doi: {ex.Message}");
    }
}

static async Task ComparePayloadBytesAsync(HttpClient http, string compactQuery)
{
    Console.WriteLine("So sanh kich thuoc phan hoi cho man hinh danh sach");
    Console.WriteLine("--------------------------------------------------");

    try
    {
        var restJson = await http.GetStringAsync("/api/assignments");
        var restBytes = Encoding.UTF8.GetByteCount(restJson);

        var gqlResp = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(compactQuery));
        var gqlJson = await gqlResp.Content.ReadAsStringAsync();
        var gqlBytes = Encoding.UTF8.GetByteCount(gqlJson);

        var savedPct = restBytes > 0
            ? Math.Round((double)(restBytes - gqlBytes) / restBytes * 100, 1)
            : 0;

        Console.WriteLine($"REST    GET  /api/assignments : {restBytes} byte (du moi truong)");
        Console.WriteLine($"GraphQL POST /graphql         : {gqlBytes} byte (id, title, isOpen) -> giam {savedPct}%");
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi ket noi ({nameof(HttpRequestException)}): {ex.Message}");
    }
}

static async Task RunBenchmark10CallsAsync(HttpClient http)
{
    Console.WriteLine("BT3 - Do hieu nang 10 lan goi (id, title)");
    Console.WriteLine("-----------------------------------------");

    const string benchQuery = "query { assignments { id title } }";

    try
    {
        // Warmup 1 lan de tranh chi phi JIT/ket noi dau tien
        _ = await http.GetStringAsync("/api/assignments");
        _ = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(benchQuery));

        long restTotalBytes = 0;
        var swRest = Stopwatch.StartNew();
        for (int i = 0; i < 10; i++)
        {
            var json = await http.GetStringAsync("/api/assignments");
            restTotalBytes += Encoding.UTF8.GetByteCount(json);
        }
        swRest.Stop();

        long gqlTotalBytes = 0;
        var swGql = Stopwatch.StartNew();
        for (int i = 0; i < 10; i++)
        {
            var resp = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(benchQuery));
            var json = await resp.Content.ReadAsStringAsync();
            gqlTotalBytes += Encoding.UTF8.GetByteCount(json);
        }
        swGql.Stop();

        Console.WriteLine($"REST    GET  /api/assignments (x10) : {restTotalBytes} byte | {swRest.Elapsed.TotalMilliseconds:F2} ms");
        Console.WriteLine($"GraphQL POST /graphql (id, title x10): {gqlTotalBytes} byte | {swGql.Elapsed.TotalMilliseconds:F2} ms");
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi ket noi ({nameof(HttpRequestException)}): {ex.Message}");
    }
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);
