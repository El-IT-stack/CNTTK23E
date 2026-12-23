using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0] : "http://localhost:5000";
using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };

var jsonOptions = new JsonSerializerOptions { WriteIndented = true };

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
    // Phần 1: Hai màn hình + BT1 maxPoints + truy vấn lỗi
    await SendGraphqlQueryAsync(http, "Truy van gon cho danh sach bai tap", compactQuery, jsonOptions);
    await SendGraphqlQueryAsync(http, "Truy van cho bang dieu khien giang vien", dashboardQuery, jsonOptions);
    await SendGraphqlQueryAsync(http, "BT1 - Truy van kem truong maxPoints", maxPointsQuery, jsonOptions);
    await SendGraphqlQueryAsync(http, "Truy van loi - truong khong ho tro", invalidQuery, jsonOptions);

    // Phần 2: So sánh kích thước phản hồi REST vs GraphQL cho màn hình danh sách
    await ComparePayloadSizesAsync(http, compactQuery);

    // Phần 3: BT3 - Đo hiệu năng 10 lần gọi REST và GraphQL (id, title)
    await BenchmarkTenCallsAsync(http);
}
catch (HttpRequestException ex)
{
    Console.WriteLine($"Khong the ket noi den may chu tai {baseUrl}. Hay kiem tra Submission.GraphqlApi da chay chua.");
    Console.WriteLine($"Chi tiet: {ex.Message}");
}

static async Task SendGraphqlQueryAsync(
    HttpClient http,
    string title,
    string query,
    JsonSerializerOptions jsonOptions)
{
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
    GraphqlResponse? body = null;
    try
    {
        body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();
    }
    catch
    {
        // Phản hồi không phải JSON hợp lệ
    }

    if (!response.IsSuccessStatusCode)
    {
        var errorText = body?.Errors is { Length: > 0 }
            ? string.Join("; ", body.Errors)
            : await response.Content.ReadAsStringAsync();
        Console.WriteLine($"Loi {(int)response.StatusCode}: {errorText}");
        Console.WriteLine();
        return;
    }

    if (body?.Errors is { Length: > 0 })
    {
        Console.WriteLine($"Co loi trong phan hoi: {string.Join("; ", body.Errors)}");
    }

    Console.WriteLine(JsonSerializer.Serialize(body?.Data, jsonOptions));
    Console.WriteLine();
}

static async Task ComparePayloadSizesAsync(HttpClient http, string compactQuery)
{
    var restResponse = await http.GetAsync("/api/assignments");
    var restRaw = await restResponse.Content.ReadAsStringAsync();
    var restBytes = Encoding.UTF8.GetByteCount(restRaw);

    var gqlResponse = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(compactQuery));
    var gqlRaw = await gqlResponse.Content.ReadAsStringAsync();
    var gqlBytes = Encoding.UTF8.GetByteCount(gqlRaw);

    var savingsPercent = restBytes > 0
        ? (1.0 - (double)gqlBytes / restBytes) * 100.0
        : 0.0;

    Console.WriteLine("So sanh kich thuoc phan hoi cho man hinh danh sach");
    Console.WriteLine("--------------------------------------------------");
    Console.WriteLine($"REST    GET  /api/assignments : {restBytes} byte (du moi truong)");
    Console.WriteLine($"GraphQL POST /graphql         : {gqlBytes} byte (id, title, isOpen)");
    Console.WriteLine($"Tiet kiem bang thong          : {savingsPercent:F1}%");
    Console.WriteLine();
}

static async Task BenchmarkTenCallsAsync(HttpClient http)
{
    const int iterations = 10;
    var benchmarkQuery = "query { assignments { id title } }";

    // Làm ấm (warm-up) 1 lần để loại trừ chi phí JIT/kết nối lần đầu
    await http.GetStringAsync("/api/assignments");
    await http.PostAsJsonAsync("/graphql", new GraphqlRequest(benchmarkQuery));

    long restTotalBytes = 0;
    var swRest = Stopwatch.StartNew();
    for (int i = 0; i < iterations; i++)
    {
        var raw = await http.GetStringAsync("/api/assignments");
        restTotalBytes += Encoding.UTF8.GetByteCount(raw);
    }
    swRest.Stop();

    long gqlTotalBytes = 0;
    var swGql = Stopwatch.StartNew();
    for (int i = 0; i < iterations; i++)
    {
        var resp = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(benchmarkQuery));
        var raw = await resp.Content.ReadAsStringAsync();
        gqlTotalBytes += Encoding.UTF8.GetByteCount(raw);
    }
    swGql.Stop();

    Console.WriteLine($"BT3 - Do hieu nang {iterations} lan goi (id, title)");
    Console.WriteLine("------------------------------------------");
    Console.WriteLine($"REST    GET  /api/assignments : {restTotalBytes} byte | {swRest.Elapsed.TotalMilliseconds:F2} ms");
    Console.WriteLine($"GraphQL POST /graphql         : {gqlTotalBytes} byte | {swGql.Elapsed.TotalMilliseconds:F2} ms");
    Console.WriteLine();
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);
