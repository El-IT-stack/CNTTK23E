using System.Globalization;
using System.Text;

namespace Submission.GraphqlApi;

public sealed record GraphqlDocument(
    string OperationType,
    string? OperationName,
    IReadOnlyDictionary<string, VariableDefinition> Variables,
    IReadOnlyList<SelectionField> Selections);

public sealed record VariableDefinition(string Name, string TypeName, bool IsRequired);

public sealed record SelectionField(
    string? Alias,
    string Name,
    IReadOnlyDictionary<string, object?> Arguments,
    IReadOnlyList<SelectionField>? Selection)
{
    public string ResponseKey => Alias ?? Name;
}

public sealed record VariableRef(string Name);

public sealed class GraphqlSyntaxException(string message) : Exception(message);

/// <summary>
/// Bo phan tich cu phap de quy (Recursive Descent Parser) cho GraphQL trong LoiGiai (BT2 + Argument/Variable/Alias/Mutation).
/// </summary>
public sealed class GraphqlParser
{
    private readonly List<Token> _tokens;
    private int _pos;

    private GraphqlParser(List<Token> tokens) => _tokens = tokens;

    public static GraphqlDocument Parse(string input, Dictionary<string, object?>? variableValues = null)
    {
        var tokens = Tokenize(input);
        var parser = new GraphqlParser(tokens);
        return parser.ParseDocument(variableValues ?? new Dictionary<string, object?>(StringComparer.Ordinal));
    }

    private Token Current => _pos < _tokens.Count ? _tokens[_pos] : new Token(TokenKind.Eof, "");

    private bool Match(TokenKind kind, string? text = null)
    {
        if (Current.Kind != kind) return false;
        if (text != null && Current.Text != text) return false;
        _pos++;
        return true;
    }

    private Token Expect(TokenKind kind, string? text = null)
    {
        if (Current.Kind != kind || (text != null && Current.Text != text))
        {
            var expected = text ?? kind.ToString();
            var actual = Current.Kind == TokenKind.Eof ? "cuoi truy van" : $"'{Current.Text}'";
            throw new GraphqlSyntaxException($"Loi cu phap: cho '{expected}' nhung gap {actual}.");
        }
        var tok = Current;
        _pos++;
        return tok;
    }

    private GraphqlDocument ParseDocument(Dictionary<string, object?> variableValues)
    {
        string opType = "query";
        string? opName = null;
        var varDefs = new Dictionary<string, VariableDefinition>(StringComparer.Ordinal);

        if (Current.Kind == TokenKind.Name && (Current.Text == "query" || Current.Text == "mutation"))
        {
            opType = Current.Text;
            _pos++;

            if (Current.Kind == TokenKind.Name)
            {
                opName = Current.Text;
                _pos++;
            }

            if (Match(TokenKind.Punct, "("))
            {
                while (!Match(TokenKind.Punct, ")"))
                {
                    Expect(TokenKind.Punct, "$");
                    var varName = Expect(TokenKind.Name).Text;
                    Expect(TokenKind.Punct, ":");
                    var typeName = Expect(TokenKind.Name).Text;
                    var isRequired = Match(TokenKind.Punct, "!");
                    varDefs[varName] = new VariableDefinition(varName, typeName, isRequired);
                    Match(TokenKind.Punct, ",");
                }
            }
        }
        else if (Current.Kind != TokenKind.Punct || Current.Text != "{")
        {
            throw new GraphqlSyntaxException("Loi cu phap: truy van phai bat dau bang '{', 'query' hoac 'mutation'.");
        }

        // Kiem tra bien bat buoc
        foreach (var def in varDefs.Values.Where(v => v.IsRequired))
        {
            if (!variableValues.TryGetValue(def.Name, out var val) || val is null)
            {
                throw new GraphqlSyntaxException($"Thieu bien bat buoc '${def.Name}: {def.TypeName}!'.");
            }
        }

        var selections = ParseSelectionSet(variableValues);
        if (Current.Kind != TokenKind.Eof)
        {
            throw new GraphqlSyntaxException($"Loi cu phap: ky tu du thua '{Current.Text}' sau truy van.");
        }

        return new GraphqlDocument(opType, opName, varDefs, selections);
    }

    private List<SelectionField> ParseSelectionSet(Dictionary<string, object?> variableValues)
    {
        Expect(TokenKind.Punct, "{");
        var fields = new List<SelectionField>();
        while (!(Current.Kind == TokenKind.Punct && Current.Text == "}"))
        {
            if (Current.Kind == TokenKind.Eof)
                throw new GraphqlSyntaxException("Loi cu phap: Truy van ket thuc dot ngot (thieu '}').");
            fields.Add(ParseField(variableValues));
        }
        Expect(TokenKind.Punct, "}");
        if (fields.Count == 0)
            throw new GraphqlSyntaxException("Loi cu phap: Khoi '{ }' khong duoc rong.");
        return fields;
    }

    private SelectionField ParseField(Dictionary<string, object?> variableValues)
    {
        var first = Expect(TokenKind.Name).Text;
        string? alias = null;
        string name = first;

        if (Match(TokenKind.Punct, ":"))
        {
            alias = first;
            name = Expect(TokenKind.Name).Text;
        }

        var args = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (Match(TokenKind.Punct, "("))
        {
            while (!Match(TokenKind.Punct, ")"))
            {
                var argName = Expect(TokenKind.Name).Text;
                Expect(TokenKind.Punct, ":");
                var argValue = ParseValue(variableValues);
                args[argName] = argValue;
                Match(TokenKind.Punct, ",");
            }
        }

        List<SelectionField>? selection = null;
        if (Current.Kind == TokenKind.Punct && Current.Text == "{")
        {
            selection = ParseSelectionSet(variableValues);
        }

        return new SelectionField(alias, name, args, selection);
    }

    private object? ParseValue(Dictionary<string, object?> variableValues)
    {
        if (Match(TokenKind.Punct, "$"))
        {
            var varName = Expect(TokenKind.Name).Text;
            return variableValues.TryGetValue(varName, out var val) ? val : null;
        }

        if (Current.Kind == TokenKind.String)
        {
            var text = Current.Text;
            _pos++;
            return text;
        }

        if (Current.Kind == TokenKind.Int)
        {
            var val = int.Parse(Current.Text, CultureInfo.InvariantCulture);
            _pos++;
            return val;
        }

        if (Current.Kind == TokenKind.Name)
        {
            var text = Current.Text;
            _pos++;
            return text switch
            {
                "true" => true,
                "false" => false,
                "null" => null,
                _ => throw new GraphqlSyntaxException($"Loi cu phap: gia tri '{text}' khong hop le (chuoi phai dat trong dau ngoac kep).")
            };
        }

        throw new GraphqlSyntaxException($"Loi cu phap: khong doc duoc gia tri tai '{Current.Text}'.");
    }

    private static List<Token> Tokenize(string input)
    {
        var tokens = new List<Token>();
        int i = 0;
        while (i < input.Length)
        {
            char c = input[i];
            if (char.IsWhiteSpace(c) || c == ',')
            {
                i++;
                continue;
            }
            if (c == '#')
            {
                while (i < input.Length && input[i] != '\n') i++;
                continue;
            }
            if ("{}():!$".Contains(c))
            {
                tokens.Add(new Token(TokenKind.Punct, c.ToString()));
                i++;
                continue;
            }
            if (c == '"')
            {
                i++;
                var sb = new StringBuilder();
                while (i < input.Length && input[i] != '"')
                {
                    if (input[i] == '\\' && i + 1 < input.Length)
                    {
                        i++;
                    }
                    sb.Append(input[i]);
                    i++;
                }
                if (i >= input.Length)
                    throw new GraphqlSyntaxException("Loi cu phap: chuoi chua dong dau ngoac kep.");
                i++; // skip closing quote
                tokens.Add(new Token(TokenKind.String, sb.ToString()));
                continue;
            }
            if (char.IsDigit(c) || (c == '-' && i + 1 < input.Length && char.IsDigit(input[i + 1])))
            {
                int start = i;
                if (c == '-') i++;
                while (i < input.Length && char.IsDigit(input[i])) i++;
                tokens.Add(new Token(TokenKind.Int, input[start..i]));
                continue;
            }
            if (char.IsLetter(c) || c == '_')
            {
                int start = i;
                while (i < input.Length && (char.IsLetterOrDigit(input[i]) || input[i] == '_')) i++;
                tokens.Add(new Token(TokenKind.Name, input[start..i]));
                continue;
            }

            throw new GraphqlSyntaxException($"Loi cu phap: ky tu khong hop le '{c}'.");
        }
        return tokens;
    }

    private enum TokenKind { Name, Int, String, Punct, Eof }
    private sealed record Token(TokenKind Kind, string Text);
}
