using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0] : "http://localhost:5200";
if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseAddress)
    || (baseAddress.Scheme != Uri.UriSchemeHttp && baseAddress.Scheme != Uri.UriSchemeHttps))
{
    Console.Error.WriteLine("Dia chi may chu phai la mot URL HTTP hoac HTTPS hop le.");
    return 1;
}

using var http = new HttpClient { BaseAddress = baseAddress };
var jsonOptions = new JsonSerializerOptions { WriteIndented = true };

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
            price
        }
    }
    """;

try
{
    await SendQueryAsync(http, jsonOptions, "Truy van rut gon - chi can id va title", compactQuery);
    await SendQueryAsync(http, jsonOptions, "Truy van day du - tat ca cac truong", fullQuery);
    await SendQueryAsync(http, jsonOptions, "Truy van loi - yeu cau truong khong ho tro", invalidQuery);
    return 0;
}
catch (HttpRequestException ex)
{
    Console.Error.WriteLine($"Loi ket noi den {baseAddress}: {ex.Message}");
    return 1;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine($"Het thoi gian cho phan hoi tu {baseAddress}.");
    return 1;
}

static async Task SendQueryAsync(HttpClient http, JsonSerializerOptions jsonOptions, string title, string query)
{
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    using var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
    GraphqlResponse? body = null;
    if (response.Content.Headers.ContentType?.MediaType == "application/json")
    {
        try
        {
            body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();
        }
        catch (JsonException)
        {
            Console.WriteLine($"Phan hoi HTTP {(int)response.StatusCode} khong co JSON hop le.");
            Console.WriteLine();
            return;
        }
    }

    if (body?.Errors is { Length: > 0 } errors)
        Console.WriteLine($"Loi {(int)response.StatusCode}: {string.Join(" ", errors)}");
    else if (!response.IsSuccessStatusCode)
        Console.WriteLine($"Loi {(int)response.StatusCode}: {response.ReasonPhrase}");

    if (response.IsSuccessStatusCode)
    {
        if (body?.Data is { } data)
            Console.WriteLine(JsonSerializer.Serialize(data, jsonOptions));
        else if (body?.Errors is not { Length: > 0 })
            Console.WriteLine("Phan hoi khong co du lieu GraphQL.");
    }

    Console.WriteLine();
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);
