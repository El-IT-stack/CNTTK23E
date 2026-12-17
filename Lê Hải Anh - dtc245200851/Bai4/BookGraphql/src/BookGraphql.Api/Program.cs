var builder = WebApplication.CreateBuilder(args);
if (builder.Configuration["urls"] is null) builder.WebHost.UseUrls("http://localhost:5200");
var app = builder.Build();
Book[] rows =
[
    new(1, "C# in Depth", "Jon Skeet", 2019, "Programming"),
    new(2, "Designing Data-Intensive Applications", "Martin Kleppmann", 2017, "Systems"),
    new(3, "Clean Code", "Robert Martin", 2008, "Programming"),
    new(4, "Dune", "Frank Herbert", 1965, "Fiction"),
    new(5, "The Hobbit", "J.R.R. Tolkien", 1937, "Fantasy")
];
var executor = new SimpleGraphqlExecutor<Book>("books", rows, new()
{
    ["id"] = row => row.Id,
    ["title"] = row => row.Title,
    ["author"] = row => row.Author,
    ["year"] = row => row.Year,
    ["genre"] = row => row.Genre
});
app.MapGet("/", () => Results.Ok(new { endpoint = "/graphql", method = "POST" }));
app.MapPost("/graphql", executor.HandleAsync);
app.Run();

record Book(int Id, string Title, string Author, int Year, string Genre);
