using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.FirstOrDefault() ?? "http://localhost:5000/";
if (!baseUrl.EndsWith('/'))
{
    baseUrl += "/";
}

using var http = new HttpClient
{
    BaseAddress = new Uri(baseUrl),
    Timeout = TimeSpan.FromSeconds(15)
};

const string compactQuery = """
    query {
      assignments {
        id
        title
        isOpen
      }
    }
    """;

const string dashboardQuery = """
    query {
      assignments {
        id
        title
        dueDate
        submissionCount
      }
    }
    """;

const string invalidQuery = """
    query {
      assignments {
        id
        score
      }
    }
    """;

const string maxPointsQuery = """
    query {
      assignments {
        id
        title
        maxPoints
      }
    }
    """;

try
{
    await SendGraphqlQueryAsync(
        http,
        "Truy van gon cho danh sach bai tap",
        compactQuery);
    await SendGraphqlQueryAsync(
        http,
        "Truy van cho bang dieu khien giang vien",
        dashboardQuery);
    await SendGraphqlQueryAsync(
        http,
        "Truy van loi - truong khong ho tro",
        invalidQuery);
    await SendGraphqlQueryAsync(
        http,
        "Truy van BT1 - truong maxPoints",
        maxPointsQuery);

    var restBytes = await GetResponseSizeAsync(http, "api/assignments");
    var graphqlBytes = await GetGraphqlResponseSizeAsync(http, compactQuery);
    var reduction = restBytes == 0
        ? 0
        : (1d - (double)graphqlBytes / restBytes) * 100;

    Console.WriteLine("So sanh kich thuoc phan hoi cho man hinh danh sach");
    Console.WriteLine($"REST    GET  /api/assignments : {restBytes} byte");
    Console.WriteLine($"GraphQL POST /graphql         : {graphqlBytes} byte");
    Console.WriteLine($"GraphQL giam {reduction:F1}% so voi REST (tinh tren body JSON).");
}
catch (HttpRequestException exception)
{
    Console.Error.WriteLine(
        $"Khong ket noi duoc toi {baseUrl}. Hay chay API truoc. Chi tiet: {exception.Message}");
    Environment.ExitCode = 1;
}

static async Task SendGraphqlQueryAsync(
    HttpClient http,
    string title,
    string query)
{
    Console.WriteLine();
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    using var response = await http.PostAsJsonAsync(
        "graphql",
        new GraphqlRequest(query));
    var payload = await response.Content.ReadAsByteArrayAsync();
    var body = JsonSerializer.Deserialize<ClientGraphqlResponse>(
        payload,
        JsonSerializerOptions.Web);

    if (!response.IsSuccessStatusCode)
    {
        var errors = body?.Errors is { Length: > 0 }
            ? string.Join("; ", body.Errors)
            : "Khong co noi dung loi.";
        Console.WriteLine($"Loi {(int)response.StatusCode}: {errors}");
        return;
    }

    Console.WriteLine(JsonSerializer.Serialize(
        body?.Data,
        new JsonSerializerOptions { WriteIndented = true }));
}

static async Task<int> GetResponseSizeAsync(HttpClient http, string path)
{
    using var response = await http.GetAsync(path);
    response.EnsureSuccessStatusCode();
    var body = await response.Content.ReadAsByteArrayAsync();
    return body.Length;
}

static async Task<int> GetGraphqlResponseSizeAsync(
    HttpClient http,
    string query)
{
    using var response = await http.PostAsJsonAsync(
        "graphql",
        new GraphqlRequest(query));
    response.EnsureSuccessStatusCode();
    var body = await response.Content.ReadAsByteArrayAsync();
    return body.Length;
}

sealed record GraphqlRequest(string Query);

sealed record ClientGraphqlResponse(JsonElement? Data, string[]? Errors);
