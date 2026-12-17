# PI 4.2 — Ba truy vấn BookGraphql mở rộng

Các truy vấn dưới đây dùng các mở rộng của project: tra cứu một sách theo `id`, lọc danh sách theo thể loại/tác giả/năm và bí danh trường.

## A — Danh sách sách lập trình xuất bản từ 2015

```graphql
query {
  books(genre: "Programming", minYear: 2015) {
    id
    title
    year
  }
}
```

Dự đoán: trả về `C# in Depth` và `The Pragmatic Programmer`.

## B — Chi tiết sách có id 2

```graphql
query {
  book(id: 2) {
    title
    author
    year
    genre
  }
}
```

Dự đoán: trả về `Designing Data-Intensive Applications` của Martin Kleppmann.

## C — Lọc theo tác giả, dùng bí danh cho trường

```graphql
query {
  recentBooks: books(author: "Martin Fowler", minYear: 2010) {
    name: title
    published: year
    category: genre
  }
}
```

Dự đoán: `recentBooks` có một phần tử; bí danh trong kết quả là `name`, `published`, `category`.
