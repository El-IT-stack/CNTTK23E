using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.FirstOrDefault(a => !a.StartsWith("--")) ?? "http://localhost:5000";
var runExtraExercises = args.Contains("--bt");
using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };

// Truy van 1 (hop le): Danh sach bai tap gon cho sinh vien
var compactQuery = """
query {
  assignments {
    id
    title
    isOpen
  }
}
""";

// Truy van 2 (hop le): Bang dieu khien cho giang vien (submissionCount do resolver tinh)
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

// Truy van 3 (gay loi): Truong 'score' khong co trong luoc do
var invalidQuery = """
query {
  assignments {
    id
    score
  }
}
""";

await SendGraphqlQueryAsync(http, "Truy van gon cho danh sach bai tap", compactQuery);
Console.WriteLine();
await SendGraphqlQueryAsync(http, "Truy van cho bang dieu khien giang vien", dashboardQuery);
Console.WriteLine();
await SendGraphqlQueryAsync(http, "Truy van loi - truong khong ho tro", invalidQuery);
Console.WriteLine();
await CompareRestAndGraphqlBytesAsync(http, compactQuery);

if (runExtraExercises)
{
    Console.WriteLine();
    var maxPointsQuery = """
    query {
      assignments {
        id
        title
        maxPoints
      }
    }
    """;
    await SendGraphqlQueryAsync(http, "BT1 - Truy van kem truong maxPoints", maxPointsQuery);
    Console.WriteLine();
    await BenchmarkTenCallsAsync(http);
}

static async Task SendGraphqlQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    try
    {
        var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
        var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

        // Buoc 1: Kiem tra ma trang thai HTTP truoc khi dung data
        if (!response.IsSuccessStatusCode)
        {
            var errMsg = body?.Errors is { Length: > 0 }
                ? string.Join("; ", body.Errors)
                : response.ReasonPhrase;
            Console.WriteLine($"Loi {(int)response.StatusCode}: {errMsg}");
            return;
        }

        // Buoc 2: Kiem tra mang errors trong phan hoi truoc khi dung data
        if (body?.Errors is { Length: > 0 })
        {
            Console.WriteLine($"Loi GraphQL: {string.Join("; ", body.Errors)}");
            return;
        }

        // Buoc 3: Chi doc data khi khong co loi
        var formatted = JsonSerializer.Serialize(body?.Data, new JsonSerializerOptions
        {
            WriteIndented = true
        });
        Console.WriteLine(formatted);
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi ket noi may chu: {ex.Message}");
    }
}

static async Task CompareRestAndGraphqlBytesAsync(HttpClient http, string compactQuery)
{
    Console.WriteLine("So sanh kich thuoc phan hoi cho man hinh danh sach");
    Console.WriteLine("--------------------------------------------------");

    try
    {
        var restBytes = await http.GetByteArrayAsync("/api/assignments");
        using var gqlResp = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(compactQuery));
        var gqlBytes = await gqlResp.Content.ReadAsByteArrayAsync();

        var savedPercent = restBytes.Length > 0
            ? (1.0 - (double)gqlBytes.Length / restBytes.Length) * 100.0
            : 0.0;

        Console.WriteLine($"REST    GET  /api/assignments : {restBytes.Length} byte (du moi truong)");
        Console.WriteLine($"GraphQL POST /graphql         : {gqlBytes.Length} byte (id, title, isOpen)");
        Console.WriteLine($"=> GraphQL nhe hon REST {savedPercent:F1}%");
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Khong the do byte do loi ket noi: {ex.Message}");
    }
}

static async Task BenchmarkTenCallsAsync(HttpClient http)
{
    Console.WriteLine("BT3 - Do hieu nang 10 lan goi REST va GraphQL (id, title)");
    Console.WriteLine("---------------------------------------------------------");

    try
    {
        var idTitleQuery = "query { assignments { id title } }";
        _ = await http.GetByteArrayAsync("/api/assignments");
        using (var warm = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(idTitleQuery)))
        {
            _ = await warm.Content.ReadAsByteArrayAsync();
        }

        long totalRestBytes = 0;
        var swRest = Stopwatch.StartNew();
        for (int i = 0; i < 10; i++)
        {
            totalRestBytes += (await http.GetByteArrayAsync("/api/assignments")).Length;
        }
        swRest.Stop();

        long totalGqlBytes = 0;
        var swGql = Stopwatch.StartNew();
        for (int i = 0; i < 10; i++)
        {
            using var resp = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(idTitleQuery));
            totalGqlBytes += (await resp.Content.ReadAsByteArrayAsync()).Length;
        }
        swGql.Stop();

        Console.WriteLine($"10 lan REST    GET  /api/assignments : {totalRestBytes,5} byte | {swRest.Elapsed.TotalMilliseconds:F2} ms");
        Console.WriteLine($"10 lan GraphQL POST /graphql         : {totalGqlBytes,5} byte | {swGql.Elapsed.TotalMilliseconds:F2} ms");
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Khong the do hieu nang do loi ket noi: {ex.Message}");
    }
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);
