using System.Collections.Immutable;
using Microsoft.VisualBasic.FileIO;

namespace GhCoach.Engine.RulesData;

/// <summary>The English rows of a language CSV, and the 1-based numbers of the lines skipped as malformed.</summary>
public sealed record LocalizationCsvResult(ImmutableArray<KeyValuePair<string, string>> Entries, ImmutableArray<long> MalformedLines);

/// <summary>Reads the game's language CSVs: RFC 4180 quoting, including line breaks inside quotes.</summary>
public static class LocalizationCsv
{
    /// <summary>
    /// Column 0 is the key whatever its header says ("Key" or "Keys"); English is the column whose header starts with "English".
    /// Rows with an empty English cell are skipped, so a DLC update can't wipe text from the base file.
    /// <para>
    /// A malformed row costs only the line it starts on: reading resumes on the next line, so an unclosed quote can't
    /// swallow the rest of the file. A row with more filled columns than the header (an unquoted comma in the text)
    /// is malformed too, because its columns have shifted.
    /// </para>
    /// </summary>
    /// <exception cref="RulesDataException">The header row is missing, malformed, or has no English column.</exception>
    public static LocalizationCsvResult ParseEnglish(string csvText)
    {
        ArgumentNullException.ThrowIfNull(csvText);
        var lines = csvText.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var parser = Open(lines, 0);
        try
        {
            var header = ReadHeader(parser);
            var english = Array.FindIndex(header, name => name.StartsWith("English", StringComparison.OrdinalIgnoreCase));
            if (english <= 0)
                throw new RulesDataException("The language CSV has no English column.");

            var entries = ImmutableArray.CreateBuilder<KeyValuePair<string, string>>();
            var malformed = ImmutableArray.CreateBuilder<long>();
            var offset = 0; // lines that come before the current parser's first line
            while (!parser.EndOfData)
            {
                var line = offset + parser.LineNumber;
                string[]? fields;
                try
                {
                    fields = parser.ReadFields();
                }
                catch (MalformedLineException ex)
                {
                    // ex.LineNumber is where the bad row starts; resume on the line after it.
                    malformed.Add(offset + ex.LineNumber);
                    offset += (int)Math.Max(1, ex.LineNumber);
                    parser.Dispose();
                    parser = Open(lines, offset);
                    continue;
                }

                if (fields is null)
                    continue;
                if (fields.Skip(header.Length).Any(field => field.Length > 0))
                    malformed.Add(line);
                else if (fields.Length > english && fields[0].Trim() is { Length: > 0 } key && fields[english].Length > 0)
                    entries.Add(KeyValuePair.Create(key, fields[english]));
            }
            return new LocalizationCsvResult(entries.ToImmutable(), malformed.ToImmutable());
        }
        finally
        {
            parser.Dispose();
        }
    }

    private static string[] ReadHeader(TextFieldParser parser)
    {
        try
        {
            return parser.ReadFields() ?? throw new RulesDataException("The language CSV has no header row.");
        }
        catch (MalformedLineException ex)
        {
            throw new RulesDataException($"The language CSV header is malformed: {ex.Message}", ex);
        }
    }

    private static TextFieldParser Open(string[] lines, int firstLine)
    {
        var parser = new TextFieldParser(new StringReader(string.Join('\n', lines[firstLine..])))
        {
            TextFieldType = FieldType.Delimited,
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = false,
        };
        parser.SetDelimiters(",");
        return parser;
    }
}
