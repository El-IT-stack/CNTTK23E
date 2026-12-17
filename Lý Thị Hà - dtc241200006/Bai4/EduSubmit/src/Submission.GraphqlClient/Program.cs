using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;

var apiBaseUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5000";
using var http = new HttpClient
{
    BaseAddress = new Uri(apiBaseUrl)
};

// 1. Man hinh danh sach bai tap cho sinh vien (chi lay 3 truong)
var compactQuery = """
query {
  assignments {
    id
    title
    isOpen
  }
}
""";

// 2. Bang dieu khien giang vien (lay them dueDate va truong tinh ra submissionCount)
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

// 3. BT1: Truy van truong mo rong maxPoints
var maxPointsQuery = """
query {
  assignments {
    id
    title
    maxPoints
  }
}
""";

// 4. BT2: Truy van long quan he assignments -> submissions
var nestedQuery = """
query {
  assignments {
    id
    title
    submissions {
      studentCode
      status
    }
  }
}
""";

// 5. Truy van loi: yeu cau truong khong ho tro (score)
var invalidQuery = """
query {
  assignments {
    id
    score
  }
}
""";

await SendGraphqlQueryAsync(http, "1. Truy van gon cho danh sach bai tap (Sinh vien)", compactQuery);
await SendGraphqlQueryAsync(http, "2. Truy van cho bang dieu khien giang vien", dashboardQuery);
await SendGraphqlQueryAsync(http, "3. BT1 - Truy van truong mo rong maxPoints", maxPointsQuery);
await SendGraphqlQueryAsync(http, "4. BT2 - Truy van long submissions trong assignments", nestedQuery);
await SendGraphqlQueryAsync(http, "5. Truy van loi - truong khong ho tro (score)", invalidQuery);

// Buoc 7: So sanh kich thuoc phan hoi REST vs GraphQL cho man hinh danh sach (1 lan goi)
await ComparePayloadSizeAsync(http, compactQuery);

// BT3: Do hieu nang 10 lan lien tiep REST vs GraphQL (id, title)
var benchmarkQuery = """
query {
  assignments {
    id
    title
  }
}
""";
await BenchmarkRestVsGraphqlAsync(http, benchmarkQuery, iterations: 10);

static async Task SendGraphqlQueryAsync(
    HttpClient http,
    string title,
    string query)
{
    Console.WriteLine();
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));
    Console.WriteLine(query);

    try
    {
        var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
        var rawBody = await response.Content.ReadAsStringAsync();

        GraphqlResponse? body = null;
        if (!string.IsNullOrWhiteSpace(rawBody))
        {
            try
            {
                body = JsonSerializer.Deserialize<GraphqlResponse>(
                    rawBody,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch (JsonException)
            {
                // Phan hoi khong phai JSON (vi du: 404/500 dang text)
            }
        }

        if (!response.IsSuccessStatusCode)
        {
            var errMsg = body?.Errors is { Length: > 0 }
                ? string.Join(", ", body.Errors)
                : (string.IsNullOrWhiteSpace(rawBody) ? response.ReasonPhrase : rawBody);
            Console.WriteLine($"Loi {(int)response.StatusCode}: {errMsg}");
            return;
        }

        if (body?.Errors is { Length: > 0 })
        {
            Console.WriteLine($"Loi GraphQL: {string.Join(", ", body.Errors)}");
        }

        var formattedJson = JsonSerializer.Serialize(
            body?.Data,
            new JsonSerializerOptions { WriteIndented = true });
        Console.WriteLine(formattedJson);
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi mang (khong ket noi duoc toi {http.BaseAddress}): {ex.Message}");
    }
}

static async Task ComparePayloadSizeAsync(HttpClient http, string compactQuery)
{
    const string title = "Buoc 7 - So sanh kich thuoc phan hoi cho man hinh danh sach (1 lan)";
    Console.WriteLine();
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    try
    {
        var restResponse = await http.GetAsync("/api/assignments");
        var restBytes = (await restResponse.Content.ReadAsByteArrayAsync()).Length;

        var gqlResponse = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(compactQuery));
        var gqlBytes = (await gqlResponse.Content.ReadAsByteArrayAsync()).Length;

        var savedPercent = restBytes > 0
            ? (1.0 - (double)gqlBytes / restBytes) * 100.0
            : 0.0;

        Console.WriteLine($"REST    GET  /api/assignments : {restBytes} byte (du moi truong)");
        Console.WriteLine($"GraphQL POST /graphql         : {gqlBytes} byte (id, title, isOpen)");
        Console.WriteLine($"Tiet kiem                     : {savedPercent:F1}% kich thuoc phan hoi");
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi mang khi so sanh kich thuoc: {ex.Message}");
    }
}

static async Task BenchmarkRestVsGraphqlAsync(HttpClient http, string query, int iterations)
{
    var title = $"BT3 - Do hieu nang {iterations} lan lien tiep REST vs GraphQL (id, title)";
    Console.WriteLine();
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    try
    {
        // Warm-up 1 lan de bo qua chi phi ket noi ban dau
        _ = await http.GetAsync("/api/assignments");
        _ = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));

        long restTotalBytes = 0;
        var restSw = Stopwatch.StartNew();
        for (var i = 0; i < iterations; i++)
        {
            var res = await http.GetAsync("/api/assignments");
            restTotalBytes += (await res.Content.ReadAsByteArrayAsync()).Length;
        }
        restSw.Stop();

        long gqlTotalBytes = 0;
        var gqlSw = Stopwatch.StartNew();
        for (var i = 0; i < iterations; i++)
        {
            var res = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
            gqlTotalBytes += (await res.Content.ReadAsByteArrayAsync()).Length;
        }
        gqlSw.Stop();

        var ratio = gqlTotalBytes > 0 ? (double)restTotalBytes / gqlTotalBytes : 0.0;
        Console.WriteLine($"REST    GET  /api/assignments ({iterations} lan): {restTotalBytes} byte | {restSw.Elapsed.TotalMilliseconds:F2} ms");
        Console.WriteLine($"GraphQL POST /graphql         ({iterations} lan): {gqlTotalBytes} byte | {gqlSw.Elapsed.TotalMilliseconds:F2} ms");
        Console.WriteLine($"Ty le kich thuoc REST/GraphQL          : ~{ratio:F2} lan");
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi mang khi do hieu nang: {ex.Message}");
    }
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);
