sealed record Field(string Name, IReadOnlyList<Field>? Selection);

// BT2: parser tập con GraphQL, chỉ query + field selection lồng nhau.
// Không hỗ trợ argument, variable, alias, fragment, directive hay mutation.
sealed class GraphqlParser(string query)
{
    private int position;
    private int fieldCount;

    public IReadOnlyList<Field> Parse()
    {
        SkipTrivia();
        if (position < query.Length && query[position] != '{')
        {
            if (ReadName() != "query") throw new FormatException("Chi ho tro thao tac query.");
            SkipTrivia();
            if (position < query.Length && IsNameStart(query[position])) ReadName();
        }
        var fields = ParseSelectionSet(1);
        SkipTrivia();
        if (position != query.Length) throw new FormatException("Du ky tu sau truy van.");
        return fields;
    }

    private IReadOnlyList<Field> ParseSelectionSet(int depth)
    {
        if (depth > 8) throw new FormatException("Vuot gioi han do sau 8.");
        Expect('{');
        var fields = new List<Field>();
        while (true)
        {
            SkipTrivia();
            if (position == query.Length) throw new FormatException("Truy van ket thuc dot ngot, thieu }.");
            if (query[position] == '}') { position++; break; }
            if (++fieldCount > 128) throw new FormatException("Vuot gioi han 128 truong.");
            var name = ReadName();
            SkipTrivia();
            IReadOnlyList<Field>? children = position < query.Length && query[position] == '{'
                ? ParseSelectionSet(depth + 1) : null;
            fields.Add(new(name, children));
        }
        if (fields.Count == 0) throw new FormatException("Tap chon truong khong duoc rong.");
        return Merge(fields);
    }

    private static IReadOnlyList<Field> Merge(IEnumerable<Field> fields)
    {
        var merged = new Dictionary<string, Field>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            if (!merged.TryGetValue(field.Name, out var previous)) merged[field.Name] = field;
            else if ((previous.Selection is null) != (field.Selection is null))
                throw new FormatException($"Truong {field.Name} co tap chon mau thuan.");
            else if (previous.Selection is not null && field.Selection is not null)
                merged[field.Name] = new(field.Name, Merge(previous.Selection.Concat(field.Selection)));
        }
        return merged.Values.ToArray();
    }

    private string ReadName()
    {
        SkipTrivia();
        if (position == query.Length || !IsNameStart(query[position]))
            throw new FormatException($"Can ten truong tai vi tri {position}; argument/variable/alias chua duoc ho tro.");
        var start = position++;
        while (position < query.Length && (IsNameStart(query[position]) || char.IsAsciiDigit(query[position]))) position++;
        return query[start..position];
    }

    private static bool IsNameStart(char c) => char.IsAsciiLetter(c) || c == '_';

    private void Expect(char c)
    {
        SkipTrivia();
        if (position == query.Length || query[position] != c)
            throw new FormatException($"Can ky tu '{c}' tai vi tri {position}.");
        position++;
    }

    private void SkipTrivia()
    {
        while (position < query.Length)
        {
            if (char.IsWhiteSpace(query[position]) || query[position] == ',') position++;
            else if (query[position] == '#')
                while (position < query.Length && query[position] != '\n') position++;
            else break;
        }
    }
}
