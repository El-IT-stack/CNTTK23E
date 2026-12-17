using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

var baseAddress = args.Length > 0 ? new Uri(args[0]) : new Uri("http://localhost:5200/");
using var httpClient = new HttpClient { BaseAddress = baseAddress };

var queries = new[]
{
    (
        Title: "Compact list (id, title)",
        Variables: (object?)null,
        Query: """
               query {
                   books {
                       id
                       title
                   }
               }
               """),
    (
        Title: "Books in the Web genre",
        Variables: (object?)null,
        Query: """
               query {
                   books(genre: "Web") {
                       title
                   }
               }
               """),
    (
        Title: "Find a book by ID variable",
        Variables: (object?)new { id = "3" },
        Query: """
               query ($id: ID!) {
                   book(id: $id) {
                       title
                       author
                       year
                   }
               }
               """),
    (
        Title: "Add a book",
        Variables: (object?)null,
        Query: """
               mutation {
                   addBook(title: "Clean Architecture", author: "Robert C. Martin") {
                       id
                       title
                       author
                       year
                   }
               }
               """),
    (
        Title: "Unsupported field",
        Variables: (object?)null,
        Query: """
               query {
                   books {
                       id
                       title
                       price
                   }
               }
               """)
};

foreach (var (title, variables, query) in queries)
{
    await SendQueryAsync(httpClient, title, query, variables);
}

static async Task SendQueryAsync(
    HttpClient httpClient,
    string title,
    string query,
    object? variables)
{
    Console.WriteLine($"\n--- {title} ---");

    try
    {
        using var response = await httpClient.PostAsJsonAsync(
            "graphql",
            new GraphqlRequest(query, variables));
        var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

        Console.WriteLine($"HTTP {(int)response.StatusCode} {response.StatusCode}");
        if (body?.Errors is { Length: > 0 } errors)
        {
            foreach (var error in errors)
            {
                Console.WriteLine($"Error: {error}");
            }

            return;
        }

        if (body?.Data is JsonElement data)
        {
            Console.WriteLine(JsonSerializer.Serialize(data, new JsonSerializerOptions
            {
                WriteIndented = true
            }));
        }
    }
    catch (HttpRequestException exception)
    {
        Console.WriteLine($"Could not connect to the API: {exception.Message}");
    }
}

sealed record GraphqlRequest(
    string Query,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    object? Variables);

sealed record GraphqlResponse(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    JsonElement? Data,
    string[]? Errors);
