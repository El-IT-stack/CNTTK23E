using System.Net.Http.Json;
using System.Text.Json;

var serverUrl = args.Length > 0
    ? args[0]
    : "http://localhost:5200";

using var http = new HttpClient
{
    BaseAddress = new Uri(serverUrl)
};

var compactQuery = """
query {
    books {
        id
        title
    }
}
""";

var fullQuery = """
query {
    books {
        id
        title
        author
        year
        genre
    }
}
""";

var invalidQuery = """
query {
    books {
        price
    }
}
""";

await SendQueryAsync(http,
    "Truy van rut gon - chi can id va title",
    compactQuery);

await SendQueryAsync(http,
    "Truy van day du - tat ca cac truong",
    fullQuery);

await SendQueryAsync(http,
    "Truy van loi - yeu cau truong khong ho tro",
    invalidQuery);

static async Task SendQueryAsync(
    HttpClient http, string title, string query)
{
    Console.WriteLine();
    Console.WriteLine(title);
    Console.WriteLine("--------------------------------------");

    var response = await http.PostAsJsonAsync(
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

record GraphqlRequest(string Query);

record GraphqlResponse(
    JsonElement? Data,
    string[]? Errors);