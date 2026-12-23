public sealed record Book(int Id, string Title, string Author, int Year, string Genre);
public static class BookData
{
    public static List<Book> Create() =>
    [
        new(1, "C# in Depth", "Jon Skeet", 2019, "Programming"),
        new(2, "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Architecture"),
        new(3, "Learning Web Design", "Jennifer Niederst Robbins", 2018, "Web"),
        new(4, "Clean Code", "Robert C. Martin", 2008, "Programming"),
        new(5, "You Don't Know JS Yet", "Kyle Simpson", 2020, "Web")
    ];
}
