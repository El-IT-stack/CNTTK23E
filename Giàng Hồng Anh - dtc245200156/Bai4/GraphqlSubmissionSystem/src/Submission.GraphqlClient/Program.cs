using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

var baseUrl = args.FirstOrDefault() ?? "http://localhost:5000";

using var http = new HttpClient
{
    BaseAddress = new Uri(baseUrl),
    Timeout = TimeSpan.FromSeconds(3)
};

var jsonOptions = new JsonSerializerOptions { WriteIndented = true };

// 1. Man hinh danh sach gon cho sinh vien
var compactQuery = """
query {
  assignments {
    id
    title
    isOpen
  }
}
""";

// 2. Man hinh bang dieu khien giang vien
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

// 3. BT1: truy van truong maxPoints
var maxPointsQuery = """
query {
  assignments {
    id
    title
    maxPoints
  }
}
""";

// 4. Truy van loi: truong khong ton tai trong luoc do
var invalidQuery = """
query {
  assignments {
    id
    score
  }
}
""";

// 5. Truy van BT3: id va title (10 lan goi)
var benchmarkQuery = """
query {
  assignments {
    id
    title
  }
}
""";

var reachable = await SendGraphqlQueryAsync(http, "Truy van gon cho danh sach bai tap", compactQuery, jsonOptions);
if (reachable)
{
    await SendGraphqlQueryAsync(http, "Truy van cho bang dieu khien giang vien", dashboardQuery, jsonOptions);
    await SendGraphqlQueryAsync(http, "BT1 - Truy van kem maxPoints", maxPointsQuery, jsonOptions);
    await SendGraphqlQueryAsync(http, "Truy van loi - truong khong ho tro", invalidQuery, jsonOptions);

    await ComparePayloadBytesAsync(http, compactQuery);
    await RunBenchmark10CallsAsync(http, benchmarkQuery);
}
else
{
    Console.WriteLine("May chu chua san sang. Bo qua cac truy van tiep theo ma khong sap chuong trinh.");
}

static async Task<bool> SendGraphqlQueryAsync(
    HttpClient http,
    string label,
    string query,
    JsonSerializerOptions jsonOptions)
{
    Console.WriteLine(label);
    Console.WriteLine(new string('-', label.Length));

    try
    {
        using var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
        var rawBody = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            var errBody = JsonSerializer.Deserialize<GraphqlResponse>(
                rawBody,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            var errors = errBody?.Errors is { Length: > 0 }
                ? string.Join("; ", errBody.Errors)
                : rawBody;
            Console.WriteLine($"Loi {(int)response.StatusCode}: {errors}\n");
            return true;
        }

        var body = JsonSerializer.Deserialize<GraphqlResponse>(
            rawBody,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        Console.WriteLine(JsonSerializer.Serialize(body?.Data, jsonOptions) + "\n");
        return true;
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi ket noi (HttpRequestException): {ex.Message}\n");
        return false;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Loi khong mong muon: {ex.Message}\n");
        return false;
    }
}

static async Task ComparePayloadBytesAsync(HttpClient http, string compactQuery)
{
    const string title = "So sanh kich thuoc phan hoi cho man hinh danh sach";
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    try
    {
        var restBytes = Encoding.UTF8.GetByteCount(await http.GetStringAsync("/api/assignments"));

        using var gqlResp = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(compactQuery));
        var gqlText = await gqlResp.Content.ReadAsStringAsync();
        var gqlBytes = Encoding.UTF8.GetByteCount(gqlText);

        var savedPct = restBytes > 0 ? (1.0 - (double)gqlBytes / restBytes) * 100.0 : 0.0;
        Console.WriteLine($"REST    GET  /api/assignments : {restBytes} byte (du moi truong)");
        Console.WriteLine($"GraphQL POST /graphql         : {gqlBytes} byte (id, title, isOpen)");
        Console.WriteLine($"Tiet kiem                     : {savedPct:F1}%\n");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Khong the do kich thuoc phan hoi: {ex.Message}\n");
    }
}

static async Task RunBenchmark10CallsAsync(HttpClient http, string query)
{
    const string title = "BT3 - Do hieu nang 10 lan goi (id, title)";
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    try
    {
        const int iterations = 10;

        var swRest = Stopwatch.StartNew();
        long restTotalBytes = 0;
        for (var i = 0; i < iterations; i++)
        {
            var text = await http.GetStringAsync("/api/assignments");
            restTotalBytes += Encoding.UTF8.GetByteCount(text);
        }
        swRest.Stop();

        var swGql = Stopwatch.StartNew();
        long gqlTotalBytes = 0;
        for (var i = 0; i < iterations; i++)
        {
            using var resp = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
            var text = await resp.Content.ReadAsStringAsync();
            gqlTotalBytes += Encoding.UTF8.GetByteCount(text);
        }
        swGql.Stop();

        Console.WriteLine($"REST    GET  /api/assignments (x10): {restTotalBytes} byte | {swRest.Elapsed.TotalMilliseconds:F2} ms");
        Console.WriteLine($"GraphQL POST /graphql         (x10): {gqlTotalBytes} byte | {swGql.Elapsed.TotalMilliseconds:F2} ms\n");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Khong the chay benchmark: {ex.Message}\n");
    }
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);
