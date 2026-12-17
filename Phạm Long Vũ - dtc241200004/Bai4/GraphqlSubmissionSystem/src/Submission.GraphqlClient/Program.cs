using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;

var apiBaseUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5000";
using var http = new HttpClient { BaseAddress = new Uri(apiBaseUrl) };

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

try
{
    await SendGraphqlQueryAsync(http, "Truy van gon cho danh sach bai tap", compactQuery);
    await SendGraphqlQueryAsync(http, "Truy van cho bang dieu khien giang vien", dashboardQuery);
    await SendGraphqlQueryAsync(http, "BT1 - Truy van kem truong maxPoints", maxPointsQuery);
    await SendGraphqlQueryAsync(http, "Truy van loi - truong khong ho tro", invalidQuery);

    await ComparePayloadSizeAsync(http, compactQuery);
    await BenchmarkTenCallsAsync(http);
}
catch (HttpRequestException ex)
{
    Console.WriteLine($"Loi ket noi den may chu ({apiBaseUrl}): {ex.Message}");
}

static async Task SendGraphqlQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    using var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
    var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

    if (!response.IsSuccessStatusCode)
    {
        var errorMessage = body?.Errors is { Length: > 0 }
            ? string.Join("; ", body.Errors)
            : response.ReasonPhrase;
        Console.WriteLine($"Loi {(int)response.StatusCode}: {errorMessage}");
        Console.WriteLine();
        return;
    }

    var options = new JsonSerializerOptions { WriteIndented = true };
    Console.WriteLine(JsonSerializer.Serialize(body?.Data, options));
    Console.WriteLine();
}

static async Task ComparePayloadSizeAsync(HttpClient http, string compactQuery)
{
    var restBytes = await http.GetByteArrayAsync("/api/assignments");

    using var graphqlResponse = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(compactQuery));
    var graphqlBytes = await graphqlResponse.Content.ReadAsByteArrayAsync();

    var savedPercent = restBytes.Length > 0
        ? (1.0 - (double)graphqlBytes.Length / restBytes.Length) * 100.0
        : 0.0;

    Console.WriteLine("So sanh kich thuoc phan hoi cho man hinh danh sach");
    Console.WriteLine($"REST    GET  /api/assignments : {restBytes.Length} byte (du moi truong)");
    Console.WriteLine($"GraphQL POST /graphql         : {graphqlBytes.Length} byte (id, title, isOpen) -> nhe hon {savedPercent:F1}%");
    Console.WriteLine();
}

static async Task BenchmarkTenCallsAsync(HttpClient http)
{
    const string idTitleQuery = "query { assignments { id title } }";

    var swRest = Stopwatch.StartNew();
    long totalRestBytes = 0;
    for (var i = 0; i < 10; i++)
    {
        var bytes = await http.GetByteArrayAsync("/api/assignments");
        totalRestBytes += bytes.Length;
    }
    swRest.Stop();

    var swGql = Stopwatch.StartNew();
    long totalGqlBytes = 0;
    for (var i = 0; i < 10; i++)
    {
        using var resp = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(idTitleQuery));
        var bytes = await resp.Content.ReadAsByteArrayAsync();
        totalGqlBytes += bytes.Length;
    }
    swGql.Stop();

    Console.WriteLine("BT3 - Do hieu nang 10 lan goi (id, title)");
    Console.WriteLine($"REST    10 lan : {totalRestBytes} byte | {swRest.Elapsed.TotalMilliseconds:F1} ms");
    Console.WriteLine($"GraphQL 10 lan : {totalGqlBytes} byte | {swGql.Elapsed.TotalMilliseconds:F1} ms");
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);
