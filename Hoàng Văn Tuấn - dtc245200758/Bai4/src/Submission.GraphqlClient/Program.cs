using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

var baseAddress = args.FirstOrDefault() ?? "http://localhost:5000";
using var httpClient = new HttpClient { BaseAddress = new Uri(baseAddress, UriKind.Absolute) };
var jsonOptions = new JsonSerializerOptions { WriteIndented = true };

const string studentQuery = """
    query StudentAssignmentList {
      assignments {
        id
        title
        isOpen
      }
    }
    """;

const string lecturerQuery = """
    query LecturerDashboard {
      assignments {
        id
        title
        dueDate
        maxPoints
        submissionCount
      }
    }
    """;

Console.WriteLine($"EduSubmit GraphQL client -> {httpClient.BaseAddress}");

var restResponse = await httpClient.GetAsync("/api/assignments");
restResponse.EnsureSuccessStatusCode();
var restJson = await restResponse.Content.ReadAsStringAsync();

Console.WriteLine("\nREST assignments:");
PrintJson(restJson);

var studentJson = await SendGraphqlAsync(studentQuery);
Console.WriteLine("\nGraphQL student list:");
PrintJson(studentJson);

var lecturerJson = await SendGraphqlAsync(lecturerQuery);
Console.WriteLine("\nGraphQL lecturer dashboard:");
PrintJson(lecturerJson);

Console.WriteLine("\nResponse-size comparison (UTF-8 response body only):");
Console.WriteLine($"REST full assignment list: {Encoding.UTF8.GetByteCount(restJson)} bytes");
Console.WriteLine($"GraphQL student selection: {Encoding.UTF8.GetByteCount(studentJson)} bytes");

var unsupportedResponse = await SendGraphqlResponseAsync(
    """{ "query": "{ assignments { id score } }" }""");
if (unsupportedResponse.StatusCode != HttpStatusCode.BadRequest)
{
    throw new InvalidOperationException(
        $"Expected HTTP 400 for an unsupported field but received {(int)unsupportedResponse.StatusCode}.");
}

var errorJson = await unsupportedResponse.Content.ReadAsStringAsync();
Console.WriteLine("\nUnsupported-field response (expected HTTP 400):");
PrintJson(errorJson);

async Task<string> SendGraphqlAsync(string query)
{
    var requestBody = JsonSerializer.Serialize(new { query });
    using var response = await SendGraphqlResponseAsync(requestBody);
    response.EnsureSuccessStatusCode();
    return await response.Content.ReadAsStringAsync();
}

async Task<HttpResponseMessage> SendGraphqlResponseAsync(string requestBody)
{
    using var content = new StringContent(requestBody, Encoding.UTF8, "application/json");
    content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
    return await httpClient.PostAsync("/graphql", content);
}

void PrintJson(string json)
{
    using var parsedJson = JsonDocument.Parse(json);
    Console.WriteLine(JsonSerializer.Serialize(parsedJson.RootElement, jsonOptions));
}
