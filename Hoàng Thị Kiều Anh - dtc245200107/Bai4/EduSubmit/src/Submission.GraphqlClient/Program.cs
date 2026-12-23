using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0] : "http://localhost:5000";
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

try
{
    var compactBytes = await SendGraphqlQueryAsync(
        http, "Truy van gon cho danh sach bai tap", compactQuery);
    await SendGraphqlQueryAsync(http, "Truy van cho bang dieu khien giang vien", dashboardQuery);
    await SendGraphqlQueryAsync(http, "Truy van loi - truong khong ho tro", invalidQuery);

    using var restResponse = await http.GetAsync("/api/assignments");
    Console.WriteLine("So sanh kich thuoc phan hoi cho man hinh danh sach");
    if (!restResponse.IsSuccessStatusCode || compactBytes is null)
    {
        Console.Error.WriteLine($"Khong do duoc ca hai phan hoi (REST HTTP {(int)restResponse.StatusCode}).");
        return 1;
    }

    var restBytes = (await restResponse.Content.ReadAsByteArrayAsync()).Length;
    Console.WriteLine($"REST    GET  /api/assignments : {restBytes} byte (du moi truong)");
    Console.WriteLine($"GraphQL POST /graphql         : {compactBytes} byte (id, title, isOpen)");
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

async Task<int?> SendGraphqlQueryAsync(HttpClient client, string title, string query)
{
    Console.WriteLine(title);
    using var response = await client.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
    var status = (int)response.StatusCode;
    var bytes = await response.Content.ReadAsByteArrayAsync();

    GraphqlResponse? body = null;
    if (response.Content.Headers.ContentType?.MediaType == "application/json")
    {
        try
        {
            body = JsonSerializer.Deserialize<GraphqlResponse>(bytes, JsonSerializerOptions.Web);
        }
        catch (JsonException)
        {
            Console.WriteLine($"Phan hoi HTTP {status} khong co JSON hop le.");
        }
    }

    if (!response.IsSuccessStatusCode || body?.Errors is { Length: > 0 })
    {
        var message = body?.Errors is { Length: > 0 } errors
            ? string.Join(" ", errors)
            : response.ReasonPhrase;
        Console.WriteLine($"Loi {status}: {message}");
        Console.WriteLine();
        return null;
    }

    if (body?.Data is not { } data)
    {
        Console.WriteLine("Phan hoi khong co du lieu GraphQL.");
        Console.WriteLine();
        return null;
    }

    Console.WriteLine(JsonSerializer.Serialize(data, jsonOptions));
    Console.WriteLine();
    return bytes.Length;
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);
