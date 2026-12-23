using System.Text;

namespace NetWorth.Lib;

/// <summary>
/// Reads a CSV file the way the bank writes it, not only the way the strict rules describe it. A
/// quote closes a field only before the delimiter, a line end, or whitespace up to one of those;
/// anywhere else it is a literal character, so a lone unescaped quote in a real export still reads.
/// The delimiter is the one the first line holds most of, a comma or a semicolon.
/// </summary>
public static class CsvParser
{
    public static List<string[]> Parse(string text)
    {
        var delimiter = DelimiterOf(text);
        var rows = new List<string[]>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var index = 0;
        var quoted = false;
        var unquoted = false;
        var fieldOpen = false;

        void EndRow()
        {
            rows.Add(fields.ToArray());
            fields.Clear();
            fieldOpen = false;
        }

        while (index < text.Length)
        {
            var c = text[index];
            if (quoted)
            {
                if (c != '"')
                {
                    field.Append(c);
                    index++;
                    continue;
                }

                if (index + 1 < text.Length && text[index + 1] == '"')
                {
                    field.Append('"');
                    index += 2;
                    continue;
                }

                // A single quote: closing only when just whitespace follows up to the delimiter,
                // a line end or the end of the text. Otherwise it is a literal character.
                var ahead = index + 1;
                while (ahead < text.Length && text[ahead] is ' ' or '\t')
                {
                    ahead++;
                }

                if (ahead >= text.Length || text[ahead] == delimiter || text[ahead] is '\r' or '\n')
                {
                    fields.Add(field.ToString());
                    field.Clear();
                    quoted = false;
                    fieldOpen = false;
                    index = ahead;
                    if (index >= text.Length)
                    {
                        EndRow();
                    }
                    else if (text[index] == delimiter)
                    {
                        index++;
                        fieldOpen = true;
                    }
                    else
                    {
                        index = PastLineEnd(text, index);
                        EndRow();
                    }
                }
                else
                {
                    field.Append('"');
                    index++;
                }

                continue;
            }

            if (c == delimiter)
            {
                fields.Add(field.ToString());
                field.Clear();
                fieldOpen = true;
                unquoted = false;
                index++;
                continue;
            }

            if (c is '\r' or '\n')
            {
                if (unquoted || fieldOpen)
                {
                    fields.Add(field.ToString());
                    field.Clear();
                }

                index = PastLineEnd(text, index);
                EndRow();
                unquoted = false;
                continue;
            }

            if (c == '"' && !unquoted && field.Length == 0)
            {
                quoted = true;
                fieldOpen = true;
                index++;
                continue;
            }

            field.Append(c);
            unquoted = true;
            fieldOpen = true;
            index++;
        }

        if (quoted || unquoted || fieldOpen || fields.Count > 0)
        {
            if (quoted || unquoted)
            {
                fields.Add(field.ToString());
            }
            else if (fieldOpen)
            {
                fields.Add("");
            }

            EndRow();
        }

        return rows;
    }

    private static int PastLineEnd(string text, int index)
    {
        if (text[index] == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
        {
            return index + 2;
        }

        return index + 1;
    }

    private static char DelimiterOf(string text)
    {
        var firstLine = text.Split('\r', '\n')[0];
        var commas = firstLine.Count(c => c == ',');
        var semicolons = firstLine.Count(c => c == ';');
        return semicolons > commas ? ';' : ',';
    }
}
