# BookGraphql

Small .NET 10 REST/GraphQL exercise. The API uses only ASP.NET Core and the
base-class-library `Regex`; it does not depend on a GraphQL package.

## Đề bài Bài 4

![Ảnh đề bài Book GraphQL](./assets/bai-4-book-graphql.png)

![Phần A – lọc sách theo thể loại Web](./assets/bai-4-phan-a.png)

![Phần B – truy vấn sách theo ID và biến](./assets/bai-4-phan-b.png)

![Phần C – mutation thêm sách](./assets/bai-4-phan-c.png)

## Run with PowerShell

Open two terminals. In the first:

```powershell
Set-Location C:\Bai4\BookGraphql
dotnet build .\BookGraphql.slnx
dotnet run --project .\BookGraphql.Api\BookGraphql.Api.csproj --urls http://localhost:5200
```

In the second:

```powershell
Set-Location C:\Bai4\BookGraphql
dotnet run --project .\BookGraphql.Client\BookGraphql.Client.csproj -- http://localhost:5200/
```

The API status document is `GET http://localhost:5200/`. Send GraphQL JSON to
`POST http://localhost:5200/graphql`, for example:

```json
{
  "query": "query { books { id title } }"
}
```

The API supports `books` selections, filtering that list by `genre`, looking up
a single `book` by ID (including an `$id` variable), and the `addBook` mutation.
Supported, case-sensitive result fields are `id`, `title`, `author`, `year`,
and `genre`; each result contains only the requested fields. The `addBook`
mutation requires `title` and `author`; `year` and `genre` are optional. The
small parser is not a complete GraphQL implementation and does not support
aliases or nested selections. Invalid requests return HTTP 400 with an
`errors` array. The executable client demonstrates all three operations.

## Requests and phá thử

Open `requests.http` with the VS Code REST Client extension to run the requests.
The table records the observed results from the API on `http://localhost:5200`.

| Thao tác | Dự đoán | Kết quả thật | Giải thích |
|---|---|---|---|
| `POST /graphql` with `{ books { id title } }` | HTTP 200; each book has only `id`, `title` | HTTP 200; 6 books, each has those 2 fields | `ShapeBook` returns only the selected fields. |
| `POST /graphql` with all 5 supported fields | HTTP 200; all book fields returned | HTTP 200; 6 books, each has all 5 fields | Every requested field is in the supported-field set. |
| `POST /graphql` with `{ books(genre: "Web") { title } }` | HTTP 200; only Web books | HTTP 200; `ASP.NET Core in Action` | The genre argument filters the list. |
| `POST /graphql` with `book(id: $id)` and `variables: {"id":"3"}` | HTTP 200; book 3 details | HTTP 200; `Clean Code`, Robert C. Martin, 2008 | `$id` is resolved from the JSON variables object. |
| `POST /graphql` with `addBook(title: "Clean Architecture", author: "Robert C. Martin")` | HTTP 200; newly added book | HTTP 200; `Clean Architecture`, Robert C. Martin | The mutation assigns the next available ID. |
| `POST /graphql` requesting `price` | HTTP 400 and `errors` | HTTP 400, `{"errors":["Truong khong ho tro: price."]}` | `price` is not in the supported-field set. |
| `POST /graphql` with an empty query | HTTP 400 and `errors` | HTTP 400, `{"errors":["Truy van GraphQL khong duoc rong."]}` | The empty-query validation runs first. |
| `POST /graphql` with a missing closing brace | HTTP 400 and `errors` | HTTP 400, `{"errors":["Truy van khong dung dinh dang. Dung: query { books { id title } }."]}` | The anchored Regex rejects malformed syntax. |
| `POST /graphql` requesting `Title` | HTTP 400 and `errors` | HTTP 400, `{"errors":["Truong khong ho tro: Title."]}` | Field names are checked with ordinal, case-sensitive comparison. |
| `GET /graphql` | HTTP 405 | HTTP 405 | Only the POST route is mapped. |

## Build verification

`dotnet build .\BookGraphql.slnx --no-restore` completed successfully with
0 warnings and 0 errors. The API and console client demonstrate filtered
queries, ID-variable lookup, the add-book mutation, and the HTTP 400 GraphQL
error for `price`.
