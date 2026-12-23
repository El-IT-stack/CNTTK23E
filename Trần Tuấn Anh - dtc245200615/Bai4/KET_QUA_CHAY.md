# Kết quả chạy

## BookGraphql

Output thực tế của client với query rút gọn, query đầy đủ và query sai field `price`:

![Kết quả chạy BookGraphql](docs/images/ket-qua-bookgraphql.png)

## EduSubmit GraphQL

Output thực tế của client với hai màn hình, lỗi field `score`, field BT1 `maxPoints` và phép đo byte:

![Kết quả chạy EduSubmit GraphQL](docs/images/ket-qua-client.png)

Phép đo body JSON EduSubmit: REST **627 byte**, GraphQL **175 byte** (giảm **72,1%** trên dữ liệu mẫu).
