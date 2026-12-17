using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Bai4.Client;

Console.OutputEncoding = Encoding.UTF8;
try
{
    using var http = GraphqlHttp.CreateClient(args.FirstOrDefault() ?? "http://localhost:5000");
    var compactQuery = """
        query { assignments { id title isOpen } }
        """;
    var dashboardQuery = """
        query { assignments { id title dueDate submissionCount } }
        """;
    var invalidQuery = """
        query { assignments { id score } }
        """;
    var compact = await GraphqlHttp.SendQueryAsync(http, "Truy van gon cho danh sach bai tap", compactQuery);
    var dashboard = await GraphqlHttp.SendQueryAsync(http, "Truy van cho bang dieu khien giang vien", dashboardQuery);
    var invalid = await GraphqlHttp.SendQueryAsync(http, "Truy van loi - truong khong ho tro", invalidQuery);
    var expectedError = invalid.Status == HttpStatusCode.BadRequest && invalid.Errors.Any(e => e.Contains("score"));
    if (!compact.Success || !dashboard.Success || !expectedError) return 1;

    using var rest = await http.GetAsync("/api/assignments");
    rest.EnsureSuccessStatusCode();
    var restBytes = (await rest.Content.ReadAsByteArrayAsync()).Length;
    Console.WriteLine("\nSo sanh kich thuoc phan hoi cho man hinh danh sach (toan bo body UTF-8)");
    Console.WriteLine($"REST    GET  /api/assignments: {restBytes} byte");
    Console.WriteLine($"GraphQL POST /graphql: {compact.Bytes} byte (id, title, isOpen; gom data/errors)");
    Console.WriteLine($"Giam {(1.0 - (double)compact.Bytes / restBytes) * 100:F2}% byte; khong tinh HTTP header.");

    var points = await GraphqlHttp.SendQueryAsync(http, "BT1 - maxPoints", "{ assignments { id title maxPoints } }");
    var nested = await GraphqlHttp.SendQueryAsync(http, "BT2 - Truy van long", "{ assignments { title submissions { studentCode status } } }");

    const string performanceQuery = "{ assignments { id title } }";
    // Warm-up mỗi đường một lần; không cộng vào số đo 10 lần bên dưới.
    await ReadRestAsync(http);
    await ReadGraphqlAsync(http, performanceQuery);
    var restMeasure = await MeasureAsync(() => ReadRestAsync(http));
    var graphqlMeasure = await MeasureAsync(() => ReadGraphqlAsync(http, performanceQuery));
    Console.WriteLine("\nBT3 - 10 lan moi loai, tuan tu, cung may, sau warm-up");
    Console.WriteLine($"REST: {restMeasure.Bytes} byte; {restMeasure.Elapsed.TotalMilliseconds:F3} ms");
    Console.WriteLine($"GraphQL (id, title): {graphqlMeasure.Bytes} byte; {graphqlMeasure.Elapsed.TotalMilliseconds:F3} ms");
    Console.WriteLine("Thoi gian gom HTTP, doc body va parser phia API; khong ket luan GraphQL luon nhanh hon.");
    return points.Success && nested.Success ? 0 : 1;
}
catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or ArgumentException)
{
    GraphqlHttp.PrintFailure(exception);
    return 1;
}

static async Task<int> ReadRestAsync(HttpClient http)
{
    using var response = await http.GetAsync("/api/assignments");
    response.EnsureSuccessStatusCode();
    return (await response.Content.ReadAsByteArrayAsync()).Length;
}

static async Task<int> ReadGraphqlAsync(HttpClient http, string query)
{
    using var response = await http.PostAsJsonAsync("/graphql", new { query });
    response.EnsureSuccessStatusCode();
    return (await response.Content.ReadAsByteArrayAsync()).Length;
}

static async Task<(long Bytes, TimeSpan Elapsed)> MeasureAsync(Func<Task<int>> action)
{
    long total = 0;
    var stopwatch = Stopwatch.StartNew();
    for (var i = 0; i < 10; i++) total += await action();
    stopwatch.Stop();
    return (total, stopwatch.Elapsed);
}
