using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0] : "http://localhost:5000";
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

// BT1: Truy van co truong maxPoints
var bt1MaxPointsQuery = """
query {
  assignments {
    id
    title
    maxPoints
  }
}
""";

// Truy van loi: yeu cau truong khong ho tro
var invalidQuery = """
query {
  assignments {
    id
    score
  }
}
""";

await SendGraphqlQueryAsync(http, "Truy van gon cho danh sach bai tap", compactQuery);
await SendGraphqlQueryAsync(http, "Truy van cho bang dieu khien giang vien", dashboardQuery);
await SendGraphqlQueryAsync(http, "BT1 - Truy van them truong maxPoints", bt1MaxPointsQuery);
await SendGraphqlQueryAsync(http, "Truy van loi - truong khong ho tro", invalidQuery);

await CompareResponseSizesAsync(http, compactQuery);
await BenchmarkTenCallsAsync(http);

static async Task SendGraphqlQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    try
    {
        var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
        var raw = await response.Content.ReadAsStringAsync();
        GraphqlResponse? body = null;
        if (!string.IsNullOrWhiteSpace(raw))
        {
            try { body = JsonSerializer.Deserialize<GraphqlResponse>(raw, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }); }
            catch (JsonException) { }
        }

        if (!response.IsSuccessStatusCode)
        {
            var errText = body?.Errors is { Length: > 0 }
                ? string.Join("; ", body.Errors)
                : (!string.IsNullOrWhiteSpace(raw) ? raw : response.ReasonPhrase);
            Console.WriteLine($"Loi {(int)response.StatusCode}: {errText}");
            Console.WriteLine();
            return;
        }

        var options = new JsonSerializerOptions { WriteIndented = true };
        Console.WriteLine(JsonSerializer.Serialize(body?.Data, options));
        Console.WriteLine();
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi ket noi may chu: {ex.Message}");
        Console.WriteLine();
    }
}

static async Task CompareResponseSizesAsync(HttpClient http, string compactQuery)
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

        var savedPct = restBytes > 0 ? (1.0 - (double)gqlBytes / restBytes) * 100.0 : 0.0;
        Console.WriteLine($"REST    GET  /api/assignments : {restBytes} byte (du moi truong)");
        Console.WriteLine($"GraphQL POST /graphql         : {gqlBytes} byte (id, title, isOpen)");
        Console.WriteLine($"Tiet kiem                     : {savedPct:F1}%");
        Console.WriteLine();
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Khong the do kich thuoc phan hoi: {ex.Message}");
        Console.WriteLine();
    }
}

static async Task BenchmarkTenCallsAsync(HttpClient http)
{
    Console.WriteLine("BT3 - Do hieu nang 10 lan goi (id, title)");
    Console.WriteLine("----------------------------------------");

    var twoFieldsQuery = """
    query {
      assignments {
        id
        title
      }
    }
    """;

    try
    {
        // Warmup
        await http.GetStringAsync("/api/assignments");
        await http.PostAsJsonAsync("/graphql", new GraphqlRequest(twoFieldsQuery));

        long restTotalBytes = 0;
        var swRest = Stopwatch.StartNew();
        for (int i = 0; i < 10; i++)
        {
            var text = await http.GetStringAsync("/api/assignments");
            restTotalBytes += Encoding.UTF8.GetByteCount(text);
        }
        swRest.Stop();

        long gqlTotalBytes = 0;
        var swGql = Stopwatch.StartNew();
        for (int i = 0; i < 10; i++)
        {
            var resp = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(twoFieldsQuery));
            var text = await resp.Content.ReadAsStringAsync();
            gqlTotalBytes += Encoding.UTF8.GetByteCount(text);
        }
        swGql.Stop();

        Console.WriteLine($"REST    GET  /api/assignments (10x): {restTotalBytes} byte | {swRest.Elapsed.TotalMilliseconds:F2} ms");
        Console.WriteLine($"GraphQL POST /graphql         (10x): {gqlTotalBytes} byte | {swGql.Elapsed.TotalMilliseconds:F2} ms");
        Console.WriteLine();
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Khong the do hieu nang: {ex.Message}");
        Console.WriteLine();
    }
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);
