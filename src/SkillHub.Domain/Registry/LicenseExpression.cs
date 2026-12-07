namespace SkillHub.Domain.Registry;

/// <summary>
/// SPDX 授權運算式（data-model LicenseExpression）：<c>AND</c> 優先於 <c>OR</c>、括號、<c>WITH</c> 例外以主授權判斷。
/// 無法解析、<c>LicenseRef-*</c>、<c>UNLICENSED</c>、<c>SEE LICENSE IN</c> → <see cref="TryParse"/> 回傳 null（查不到授權，SH-E305）。
/// </summary>
public abstract record LicenseExpression
{
    private LicenseExpression()
    {
    }

    public sealed record Id(string Value) : LicenseExpression;

    public sealed record And(LicenseExpression Left, LicenseExpression Right) : LicenseExpression;

    public sealed record Or(LicenseExpression Left, LicenseExpression Right) : LicenseExpression;

    public bool IsApproved(IReadOnlySet<string> approved) => this switch
    {
        Id id => approved.Contains(id.Value),
        And and => and.Left.IsApproved(approved) && and.Right.IsApproved(approved),
        Or or => or.Left.IsApproved(approved) || or.Right.IsApproved(approved),
        _ => false,
    };

    public static LicenseExpression? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        if (trimmed.StartsWith("SEE LICENSE IN", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var tokens = Tokenize(trimmed);
        if (tokens is null)
        {
            return null;
        }

        var parser = new Parser(tokens);
        var result = parser.ParseOr();
        return result is not null && parser.AtEnd ? result : null;
    }

    private static List<string>? Tokenize(string text)
    {
        var tokens = new List<string>();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (c is '(' or ')')
            {
                tokens.Add(c.ToString());
                i++;
            }
            else
            {
                var start = i;
                while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not '(' and not ')')
                {
                    i++;
                }

                var word = text[start..i];
                if (!word.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '.' or '+' or ':'))
                {
                    return null;
                }

                tokens.Add(word);
            }
        }

        return tokens;
    }

    private sealed class Parser(List<string> tokens)
    {
        private int _position;

        public bool AtEnd => _position == tokens.Count;

        private string? Peek => _position < tokens.Count ? tokens[_position] : null;

        private bool IsKeyword(string keyword) => string.Equals(Peek, keyword, StringComparison.OrdinalIgnoreCase);

        public LicenseExpression? ParseOr()
        {
            var left = ParseAnd();
            while (left is not null && IsKeyword("OR"))
            {
                _position++;
                var right = ParseAnd();
                left = right is null ? null : new Or(left, right);
            }

            return left;
        }

        private LicenseExpression? ParseAnd()
        {
            var left = ParseAtom();
            while (left is not null && IsKeyword("AND"))
            {
                _position++;
                var right = ParseAtom();
                left = right is null ? null : new And(left, right);
            }

            return left;
        }

        private LicenseExpression? ParseAtom()
        {
            var token = Peek;
            if (token is null)
            {
                return null;
            }

            if (token == "(")
            {
                _position++;
                var inner = ParseOr();
                if (inner is null || Peek != ")")
                {
                    return null;
                }

                _position++;
                return inner;
            }

            if (token == ")" || IsKeyword("AND") || IsKeyword("OR") || IsKeyword("WITH"))
            {
                return null;
            }

            _position++;
            if (IsKeyword("WITH"))
            {
                _position++;
                var exception = Peek;
                if (exception is null or "(" or ")")
                {
                    return null;
                }

                _position++;
            }

            if (token.StartsWith("LicenseRef-", StringComparison.OrdinalIgnoreCase)
                || token.StartsWith("DocumentRef-", StringComparison.OrdinalIgnoreCase)
                || string.Equals(token, "UNLICENSED", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return new Id(token);
        }
    }
}
