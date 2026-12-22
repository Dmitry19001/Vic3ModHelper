using System.Text;

namespace Vic3ModManager.Essentials;

internal static class ParadoxText
{
    public static string Quote(string value)
    {
        // Quoted values can contain escaped quotes, backslashes and line breaks.
        return '"' + value.Replace("\\", "\\\\").Replace("\"", "\\\"")
            .Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t") + '"';
    }

    public static string Unescape(string value)
    {
        var result = new StringBuilder();
        for (int index = 0; index < value.Length; index++)
        {
            char character = value[index];
            if (character != '\\' || index == value.Length - 1)
            {
                result.Append(character);
                continue;
            }

            char escaped = value[++index];
            switch (escaped)
            {
                case '"': result.Append('"'); break;
                case '\\': result.Append('\\'); break;
                case 'r': result.Append('\r'); break;
                case 'n': result.Append('\n'); break;
                case 't': result.Append('\t'); break;
                default: result.Append('\\').Append(escaped); break;
            }
        }

        return result.ToString();
    }
}
