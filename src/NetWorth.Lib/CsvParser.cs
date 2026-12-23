using System.Text;

namespace NetWorth.Lib;

/// <summary>
/// Reads a CSV file the way the bank writes it, not only the way the strict rules describe it. A
/// quote closes a field only before the delimiter, a line end, or whitespace up to one of those;
/// anywhere else it is a literal character, so a lone unescaped quote in a real export still reads.
/// The delimiter is a comma, the only one the bank's exports use.
/// </summary>
public static class CsvParser
{
    public static List<string[]> Parse(string text)
    {
        var rows = new List<string[]>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;

        void EndField()
        {
            fields.Add(field.ToString());
            field.Clear();
        }

        void EndRow()
        {
            EndField();
            rows.Add(fields.ToArray());
            fields.Clear();
        }

        for (var index = 0; index < text.Length; index++)
        {
            var c = text[index];
            if (quoted)
            {
                if (c != '"')
                {
                    field.Append(c);
                    continue;
                }

                if (index + 1 < text.Length && text[index + 1] == '"')
                {
                    // "" is one quote.
                    field.Append('"');
                    index++;
                    continue;
                }

                // A single quote closes the field only when just whitespace follows, up to the
                // delimiter, a line end or the end of the text. Otherwise it is a literal character.
                var ahead = index + 1;
                while (ahead < text.Length && text[ahead] is ' ' or '\t')
                {
                    ahead++;
                }

                if (ahead >= text.Length || text[ahead] is ',' or '\r' or '\n')
                {
                    // The delimiter or line end after the whitespace ends the field, so skip the
                    // whitespace and let the next round do that.
                    quoted = false;
                    index = ahead - 1;
                }
                else
                {
                    field.Append('"');
                }

                continue;
            }

            if (c == '"' && field.Length == 0)
            {
                quoted = true;
            }
            else if (c == ',')
            {
                EndField();
            }
            else if (c is '\r' or '\n')
            {
                // A lone \r ends a row too. In \r\n the \n is skipped, so the pair ends one row.
                if (c == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
                {
                    index++;
                }

                EndRow();
            }
            else
            {
                field.Append(c);
            }
        }

        if (field.Length > 0 || fields.Count > 0)
        {
            EndRow();
        }

        return rows;
    }
}
