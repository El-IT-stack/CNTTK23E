using System.Net.Http.Json;
using System.Text.Json;

static class GraphqlClient
{
    public static async Task<int?> SendAsync(HttpClient http, string query)
    {
        Console.WriteLine(query);
        try
        {
            using var response = await http.PostAsJsonAsync("/graphql", new { query });
            Console.WriteLine($"HTTP {(int)response.StatusCode}");
            var payload = await response.Content.ReadAsByteArrayAsync();
            using var json = JsonDocument.Parse(payload);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                Console.WriteLine("Phản hồi phải là một đối tượng JSON.");
                return null;
            }
            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0)
            {
                foreach (var error in errors.EnumerateArray())
                    Console.WriteLine(error.ValueKind == JsonValueKind.Object && error.TryGetProperty("message", out var message) ? message.ToString() : error.ToString());
                return null;
            }
            if (!response.IsSuccessStatusCode)
            {
                Console.WriteLine("Máy chủ trả lỗi HTTP.");
                return null;
            }
            if (root.TryGetProperty("data", out var data))
            {
                Console.WriteLine(data.GetRawText());
                return payload.Length;
            }
            Console.WriteLine("Missing data.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            Console.WriteLine($"Không đọc được phản hồi: {ex.Message}");
        }
        return null;
    }
}
