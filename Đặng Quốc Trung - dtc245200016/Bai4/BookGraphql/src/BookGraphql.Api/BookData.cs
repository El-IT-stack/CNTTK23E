internal sealed record Book(
    int Id,
    string Title,
    string Author,
    int Year,
    string Genre);

internal static class BookData
{
    internal static readonly IReadOnlyList<Book> Books =
    [
        new(1, "C# in Depth", "Jon Skeet", 2019, "Programming"),
        new(2, "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Architecture"),
        new(3, "ASP.NET Core in Action", "Andrew Lock", 2023, "Web"),
        new(4, "Clean Code", "Robert C. Martin", 2008, "Programming"),
        new(5, "JavaScript: The Definitive Guide", "David Flanagan", 2020, "Web")
    ];
}
