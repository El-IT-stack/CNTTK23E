using System.Net.Http.Json;
using System.Text.Json;

var serverUrl = args.Length > 0
    ? args[0]
    : "http://localhost:5000";

using var http = new HttpClient
{
    BaseAddress = new Uri(serverUrl)
};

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

var invalidQuery = """
query {
    assignments {
        id
        score
    }
}
""";

await SendGraphqlQueryAsync(http,
    "Truy van gon cho danh sach bai tap",
    compactQuery);

await SendGraphqlQueryAsync(http,
    "Truy van cho bang dieu khien giang vien",
    dashboardQuery);

await SendGraphqlQueryAsync(http,
    "Truy van loi - truong khong ho tro",
    invalidQuery);

await CompareResponseSizeAsync(http, compactQuery);

static async Task SendGraphqlQueryAsync(
    HttpClient http, string title, string query)
{
    Console.WriteLine();
    Console.WriteLine(title);
    Console.WriteLine("--------------------------------------");

    using var response = await http.PostAsJsonAsync(
        "/graphql", new GraphqlRequest(query));

    var body = await response.Content
        .ReadFromJsonAsync<GraphqlResponse>();

    if (!response.IsSuccessStatusCode)
    {
        Console.WriteLine(
            $"Loi {(int)response.StatusCode}: {string.Join(", ", body?.Errors ?? [])}");

        return;
    }

    Console.WriteLine(JsonSerializer.Serialize(
        body?.Data,
        new JsonSerializerOptions
        {
            WriteIndented = true
        }));
}

static async Task CompareResponseSizeAsync(
    HttpClient http, string query)
{
    using var restResponse =
        await http.GetAsync("/api/assignments");

    using var graphqlResponse =
        await http.PostAsJsonAsync(
            "/graphql", new GraphqlRequest(query));

    restResponse.EnsureSuccessStatusCode();
    graphqlResponse.EnsureSuccessStatusCode();

    var restBytes = (await restResponse.Content
        .ReadAsByteArrayAsync()).Length;

    var graphqlBytes = (await graphqlResponse.Content
        .ReadAsByteArrayAsync()).Length;

    var savedBytes = restBytes - graphqlBytes;

    var reduction = restBytes > 0
        ? savedBytes * 100.0 / restBytes
        : 0;

    Console.WriteLine();
    Console.WriteLine("So sanh kich thuoc phan hoi");
    Console.WriteLine("--------------------------------------");

    Console.WriteLine(
        $"REST    GET /api/assignments : {restBytes} byte");

    Console.WriteLine(
        $"GraphQL POST /graphql        : {graphqlBytes} byte");

    Console.WriteLine(
        $"Tiet kiem: {savedBytes} byte");

    Console.WriteLine(
        $"Ty le giam: {reduction:F2}%");
}

record GraphqlRequest(string Query);

record GraphqlResponse(
    JsonElement? Data,
    string[]? Errors);  