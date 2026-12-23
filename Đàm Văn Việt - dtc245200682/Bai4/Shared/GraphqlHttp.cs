using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Bai4.Client;

internal sealed record QueryResult(bool Success, HttpStatusCode Status, int Bytes, string[] Errors);

internal static class GraphqlHttp
{
    public static HttpClient CreateClient(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "http" && uri.Scheme != "https"))
            throw new ArgumentException("URL phai bat dau bang http:// hoac https://.");
        return new HttpClient { BaseAddress = uri, Timeout = TimeSpan.FromSeconds(5) };
    }

    public static async Task<QueryResult> SendQueryAsync(HttpClient http, string title, string query)
    {
        Console.WriteLine($"\n{title}\n{new string('-', 50)}");
        using var response = await http.PostAsJsonAsync("/graphql", new { query });
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Console.WriteLine($"POST /graphql -> HTTP {(int)response.StatusCode}; {bytes.Length} byte UTF-8");
        try
        {
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new JsonException("Phong bi phan hoi phai la object.");
            var errors = new List<string>();
            if (root.TryGetProperty("errors", out var errorArray) && errorArray.ValueKind != JsonValueKind.Null)
            {
                if (errorArray.ValueKind != JsonValueKind.Array)
                    throw new JsonException("errors phai la mang.");
                foreach (var error in errorArray.EnumerateArray())
                    errors.Add(error.ValueKind == JsonValueKind.String ? error.GetString()!
                        : error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var message)
                            ? message.ToString() : error.ToString());
            }
            // Đọc errors trước data, kể cả HTTP 200 hoặc dữ liệu một phần.
            foreach (var error in errors)
                Console.WriteLine($"Loi {(int)response.StatusCode}: {error}");
            if (!response.IsSuccessStatusCode)
            {
                if (errors.Count == 0) Console.WriteLine($"Loi HTTP {(int)response.StatusCode}: {Encoding.UTF8.GetString(bytes)}");
                return new(false, response.StatusCode, bytes.Length, errors.ToArray());
            }
            var hasData = root.TryGetProperty("data", out var data) && data.ValueKind != JsonValueKind.Null;
            if (hasData)
                Console.WriteLine(JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
            else if (errors.Count == 0)
                Console.WriteLine("Loi giao thuc: thieu data va errors.");
            return new(hasData && errors.Count == 0, response.StatusCode, bytes.Length, errors.ToArray());
        }
        catch (JsonException exception)
        {
            Console.WriteLine($"Loi phan hoi JSON (HTTP {(int)response.StatusCode}): {exception.Message}");
            return new(false, response.StatusCode, bytes.Length, ["JSON khong hop le"]);
        }
    }

    public static void PrintFailure(Exception exception)
    {
        Console.WriteLine(exception switch
        {
            HttpRequestException => $"Loi ket noi/HTTP: {exception.Message}",
            TaskCanceledException => "Loi timeout: may chu khong phan hoi trong 5 giay.",
            _ => $"Loi cau hinh: {exception.Message}"
        });
    }
}
