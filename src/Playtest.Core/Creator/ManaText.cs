using System.Text;

namespace Playtest.Core.Creator;

/// <summary>Symbols are codes in curly brackets, such as {2} or {W/U}.</summary>
public static class ManaText
{
    private const string Colours = "WUBRG";

    /// <summary>The code without brackets and where the text carries on, or null if no symbol starts here.</summary>
    public static (string Code, int Next)? SymbolAt(string text, int start)
    {
        if (start >= text.Length || text[start] != '{')
            return null;
        var end = text.IndexOf('}', start);
        if (end < start + 2 || end - start > 12)
            return null;
        var code = text[(start + 1)..end];
        return code.Any(c => char.IsWhiteSpace(c) || c == '{') ? null : (code.ToUpperInvariant(), end + 1);
    }

    public static IEnumerable<string> SymbolsIn(string text) =>
        Enumerable.Range(0, text.Length).Select(i => SymbolAt(text, i)?.Code).OfType<string>();

    /// <summary>Also accepts the quick way of typing it, such as 2GG.</summary>
    public static IReadOnlyList<string> Cost(string cost)
    {
        var codes = new List<string>();
        var number = new StringBuilder();
        for (var i = 0; i < cost.Length;)
        {
            if (char.IsAsciiDigit(cost[i]))
            {
                number.Append(cost[i++]);
                continue;
            }
            EndNumber();
            if (SymbolAt(cost, i) is { } symbol)
            {
                codes.Add(symbol.Code);
                i = symbol.Next;
            }
            else if (char.IsWhiteSpace(cost[i]) || cost[i] is '{' or '}' or '/')
                i++;
            else
                codes.Add(char.ToUpperInvariant(cost[i++]).ToString());
        }
        EndNumber();
        return codes;

        void EndNumber()
        {
            if (number.Length > 0) codes.Add(number.ToString());
            number.Clear();
        }
    }

    /// <summary>Always in the order WUBRG.</summary>
    public static string ColoursIn(string cost)
    {
        var used = Cost(cost).SelectMany(c => c.Split('/')).ToHashSet();
        return string.Concat(Colours.Where(c => used.Contains(c.ToString())));
    }
}
