using System.Net;
using System.Text;
using Bai4.Client;

Console.OutputEncoding = Encoding.UTF8;
try
{
    using var http = GraphqlHttp.CreateClient(args.FirstOrDefault() ?? "http://localhost:5200");
    var compactQuery = """
        query { books { id title } }
        """;
    var fullQuery = """
        query { books { id title author year genre } }
        """;
    var invalidQuery = """
        query { books { id price } }
        """;
    var compact = await GraphqlHttp.SendQueryAsync(http, "Truy van rut gon - chi can id va title", compactQuery);
    var full = await GraphqlHttp.SendQueryAsync(http, "Truy van day du - tat ca cac truong", fullQuery);
    var invalid = await GraphqlHttp.SendQueryAsync(http, "Truy van loi - yeu cau truong khong ho tro", invalidQuery);
    var expectedError = invalid.Status == HttpStatusCode.BadRequest && invalid.Errors.Any(e => e.Contains("price"));
    return compact.Success && full.Success && expectedError ? 0 : 1;
}
catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or ArgumentException)
{
    GraphqlHttp.PrintFailure(exception);
    return 1;
}
