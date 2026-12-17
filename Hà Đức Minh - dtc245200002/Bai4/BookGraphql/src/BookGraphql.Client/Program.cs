
using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.Length > 0
    ? args[0]
    : "http://localhost:5200";

using var http = new HttpClient
{
    BaseAddress = new Uri(baseUrl)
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
        id
        title
        price
    }
}
""";

await SendQueryAsync(http, "TRUY VAN 1 - Chi lay ID va Title", compactQuery);
await SendQueryAsync(http, "TRUY VAN 2 - Lay day du thong tin", fullQuery);
await SendQueryAsync(http, "TRUY VAN 3 - Truong khong ho tro", invalidQuery);

static async Task SendQueryAsync(
    HttpClient http,
    string title,
    string query)
{
    Console.WriteLine();
    Console.WriteLine("========================================");
    Console.WriteLine(title);
    Console.WriteLine("========================================");

    try
    {
        using var response = await http.PostAsJsonAsync(
            "/graphql",
            new GraphqlRequest(query));

        var body = await response.Content
            .ReadFromJsonAsync<GraphqlResponse>();

        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine($"HTTP {(int)response.StatusCode}");

            if (body?.Errors is not null)
            {
                foreach (var error in body.Errors)
                    Console.WriteLine("Loi: " + error);
            }

            return;
        }

        Console.WriteLine(
            JsonSerializer.Serialize(
                body?.Data,
                new JsonSerializerOptions
                {
                    WriteIndented = true
                }));
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine("Khong ket noi duoc API: " + ex.Message);
    }
}

record GraphqlRequest(string Query);

record GraphqlResponse(JsonElement? Data, string[]? Errors);
