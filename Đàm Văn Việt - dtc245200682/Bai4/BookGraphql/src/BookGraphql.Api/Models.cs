using System.Text.Json.Serialization;

record Book(int Id, string Title, string Author, int Year, string Genre);
record GraphqlRequest(string? Query);
sealed record GraphqlResponse(Dictionary<string, object?>? Data, string[]? Errors)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };
    public static GraphqlResponse FromData(Dictionary<string, object?> data) => new(data, null);
    public static GraphqlResponse FromError(string message) => new(null, [message]);
}

static class BookStore
{
    public static readonly IReadOnlyList<Book> Books =
    [
        new(1, "C# in Depth", "Jon Skeet", 2019, "Programming"),
        new(2, "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Architecture"),
        new(3, "ASP.NET Core in Action", "Andrew Lock", 2023, "Web"),
        new(4, "Clean Code", "Robert C. Martin", 2008, "Programming"),
        new(5, "HTTP: The Definitive Guide", "David Gourley, Brian Totty", 2002, "Web")
    ];
}
