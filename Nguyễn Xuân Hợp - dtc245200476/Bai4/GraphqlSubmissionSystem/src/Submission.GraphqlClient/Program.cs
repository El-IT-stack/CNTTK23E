using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0] : "http://localhost:5000";
using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };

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

var maxPointsQuery = """
query {
  assignments {
    id
    title
    maxPoints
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

var idTitleQuery = """
query {
  assignments {
    id
    title
  }
}
""";

await SendGraphqlQueryAsync(http, "Truy van gon cho danh sach bai tap", compactQuery);
await SendGraphqlQueryAsync(http, "Truy van cho bang dieu khien giang vien", dashboardQuery);
await SendGraphqlQueryAsync(http, "BT1 - Truy van kem truong maxPoints", maxPointsQuery);
await SendGraphqlQueryAsync(http, "Truy van loi - truong khong ho tro", invalidQuery);
await ComparePayloadSizesAsync(http, compactQuery);
await RunBenchmarkAsync(http, idTitleQuery, iterations: 10);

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
            var errorMessage = body?.Errors is { Length: > 0 }
                ? string.Join("; ", body.Errors)
                : response.ReasonPhrase ?? "Loi khong xac dinh";
            Console.WriteLine($"Loi {(int)response.StatusCode}: {errorMessage}");
            Console.WriteLine();
            return;
        }

        Console.WriteLine(JsonSerializer.Serialize(
            body?.Data,
            new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine();
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi mang: {ex.Message}");
        Console.WriteLine();
    }
}

static async Task ComparePayloadSizesAsync(HttpClient http, string compactQuery)
{
    Console.WriteLine("So sanh kich thuoc phan hoi cho man hinh danh sach");
    Console.WriteLine("--------------------------------------------------");

    try
    {
        var restJson = await http.GetStringAsync("/api/assignments");
        var restBytes = Encoding.UTF8.GetByteCount(restJson);

        var graphqlResponse = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(compactQuery));
        var graphqlJson = await graphqlResponse.Content.ReadAsStringAsync();
        var graphqlBytes = Encoding.UTF8.GetByteCount(graphqlJson);

        var reduction = restBytes > 0 ? (1.0 - (double)graphqlBytes / restBytes) * 100.0 : 0.0;
        Console.WriteLine($"REST    GET  /api/assignments : {restBytes} byte (du moi truong)");
        Console.WriteLine($"GraphQL POST /graphql         : {graphqlBytes} byte (id, title, isOpen)");
        Console.WriteLine($"Giam dung luong               : {reduction:F1}%");
        Console.WriteLine();
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi mang khi do kich thuoc: {ex.Message}");
        Console.WriteLine();
    }
}

static async Task RunBenchmarkAsync(HttpClient http, string query, int iterations)
{
    Console.WriteLine($"BT3 - Do hieu nang ({iterations} lan goi id, title)");
    Console.WriteLine("------------------------------------------");

    try
    {
        // Warm-up 1 lan de bo qua chi phi khoi tao ket noi/JIT
        _ = await http.GetStringAsync("/api/assignments");
        _ = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));

        long restTotalBytes = 0;
        var swRest = Stopwatch.StartNew();
        for (var i = 0; i < iterations; i++)
        {
            var json = await http.GetStringAsync("/api/assignments");
            restTotalBytes += Encoding.UTF8.GetByteCount(json);
        }
        swRest.Stop();

        long graphqlTotalBytes = 0;
        var swGraphql = Stopwatch.StartNew();
        for (var i = 0; i < iterations; i++)
        {
            var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
            var json = await response.Content.ReadAsStringAsync();
            graphqlTotalBytes += Encoding.UTF8.GetByteCount(json);
        }
        swGraphql.Stop();

        Console.WriteLine($"REST    GET  /api/assignments : {restTotalBytes} byte | {swRest.Elapsed.TotalMilliseconds:F2} ms");
        Console.WriteLine($"GraphQL POST /graphql         : {graphqlTotalBytes} byte | {swGraphql.Elapsed.TotalMilliseconds:F2} ms");
        Console.WriteLine();
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi mang khi do hieu nang: {ex.Message}");
        Console.WriteLine();
    }
}

record GraphqlRequest(string Query);

record GraphqlResponse(JsonElement? Data, string[]? Errors);
