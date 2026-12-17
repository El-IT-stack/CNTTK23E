using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

Console.OutputEncoding = Encoding.UTF8;

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5000";
using var http = new HttpClient { BaseAddress = new Uri(serverUrl) };

// Man hinh 1: Danh sach gon cho sinh vien (chi can 3 truong)
var compactQuery = """
query {
  assignments {
    id
    title
    isOpen
  }
}
""";

// Man hinh 2: Bang dieu khien giang vien (can them dueDate va truong tinh ra submissionCount)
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

// Bai tap 1: Truy van co truong maxPoints
var maxPointsQuery = """
query {
  assignments {
    id
    title
    maxPoints
  }
}
""";

// Truy van loi: hoi truong 'score' khong co trong luoc do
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
await SendGraphqlQueryAsync(http, "Truy van BT1 - lay id, title, maxPoints", maxPointsQuery);
await SendGraphqlQueryAsync(http, "Truy van loi - truong khong ho tro", invalidQuery);

// Buoc 7: Do kich thuoc phan hoi (byte) giua REST GET /api/assignments va GraphQL POST /graphql
await CompareResponseBytesAsync(http, compactQuery);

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
            var errMsg = body?.Errors is { Length: > 0 }
                ? string.Join("; ", body.Errors)
                : await response.Content.ReadAsStringAsync();
            Console.WriteLine($"Loi {(int)response.StatusCode}: {errMsg}");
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
        Console.WriteLine($"Loi ket noi toi may chu {http.BaseAddress}: {ex.Message}");
        Console.WriteLine();
    }
}

static async Task CompareResponseBytesAsync(HttpClient http, string compactQuery)
{
    Console.WriteLine("So sanh kich thuoc phan hoi cho man hinh danh sach");
    Console.WriteLine("-------------------------------------------------");

    try
    {
        var restJson = await http.GetStringAsync("/api/assignments");
        var graphqlRes = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(compactQuery));
        var graphqlJson = await graphqlRes.Content.ReadAsStringAsync();

        var restBytes = Encoding.UTF8.GetByteCount(restJson);
        var graphqlBytes = Encoding.UTF8.GetByteCount(graphqlJson);
        var savedPct = restBytes > 0 ? Math.Round((1.0 - (double)graphqlBytes / restBytes) * 100, 1) : 0;

        Console.WriteLine($"REST    GET  /api/assignments : {restBytes} byte (du moi truong)");
        Console.WriteLine($"GraphQL POST /graphql         : {graphqlBytes} byte (id, title, isOpen)");
        Console.WriteLine($"Tiet kiem bang thong         : {savedPct}%");
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Khong the so sanh do loi ket noi: {ex.Message}");
    }
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);
