
# GraphqlSubmissionSystem

## 1. Thong tin sinh vien
- Ho ten: Ha Duc Minh
- MSSV: DTC245200002
- Lop: CNTTK23E

## 2. Muc tieu
Xay dung GraphQL API cho he thong EduSubmit, cho phep sinh vien va giang vien truy van thong tin bai tap theo cac truong can thiet.

## 3. Du lieu Assignment
Assignment gom:
- id
- title
- description
- dueDate
- isOpen
- submissionCount

Mot Assignment co the co nhieu Submission.

## 4. Thiet ke GraphQL

### Cau 1: Cac truong du lieu
Sinh vien can id, title, isOpen de xem danh sach bai tap.
Giang vien can id, title, dueDate, submissionCount de theo doi bai tap va luot nop.

### Cau 2: Kieu du lieu
Assignment gom cac truong id, title, description, dueDate, isOpen va submissionCount.
Mot Assignment co nhieu Submission.

### Cau 3: Query
Su dung Query.assignments, khong co tham so.
Client gui truy van bang POST /graphql.

### Cau 4: Xu ly du lieu
- Cac truong co san duoc doc tu Assignment.
- dueDate duoc dinh dang yyyy-MM-dd.
- submissionCount duoc tinh tu Submissions.Count.

### Cau 5: Xu ly loi
Truy van rong hoac truong khong ho tro tra ve HTTP 400 va errors.
Truy van hop le tra ve HTTP 200 va data.

## 5. Vi sao dung Dictionary?
Dictionary giup tao ket qua linh hoat theo cac truong ma client yeu cau, tranh tra ve toan bo thuoc tinh cua doi tuong.

## 6. Vi sao dung JsonElement?
JsonElement giup doc va xu ly du lieu JSON linh hoat khi can phan tich phan hoi tu API ma khong can tao nhieu lop DTO rieng.

## 7. REST va GraphQL
REST thuong tra ve cac truong du lieu duoc dinh nghia san trong endpoint.
GraphQL cho phep client chon cac truong can lay trong mot truy van.
Trong EduSubmit, GraphQL phu hop khi sinh vien va giang vien can cac tap truong khac nhau.

## 8. Thuc nghiem
Ket qua thuc te duoc ghi nhan trong bang sau khi chay cac TEST trong requests.http.

| Thao tac | Du doan | Ket qua thuc te | Giai thich |
|---|---|---|---|
| Query sinh vien | HTTP 200 | 200 | Tra ve id, title, isOpen |
| Query giang vien | HTTP 200 | 200 | Tra ve dueDate va submissionCount |
| Truong score | HTTP 400 | 400 | Truong khong ho tro |
| Query rong | HTTP 400 | Chua ghi nhan | Truy van rong |
| Sai chu hoa Title | HTTP 400 | Chua ghi nhan | Phan biet chu hoa va chu thuong |

## 9. Cach chay

### Chay API
```powershell
dotnet run --project .\src\Submission.GraphqlApi\Submission.GraphqlApi.csproj --urls http://localhost:5000
```

### Chay Client
Mo cua so PowerShell moi:
```powershell
dotnet run --project .\src\Submission.GraphqlClient\Submission.GraphqlClient.csproj
```

### Kiem tra
Mo requests.http bang VS Code va chay cac TEST.
