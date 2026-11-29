using System.Text;

namespace HackthonSpurs.Documents.Storage;

/// <summary>Apply the same strict UTF-8 CSV grammar at upload admission and local reading.</summary>
public static class CsvSyntax
{
    /// <summary>Check syntax and optionally deliver decoded field characters and the coordinates of completed fields.</summary>
    /// <param name="stream">Original stream positioned at its start, retained by the caller.</param>
    /// <param name="explicitCsv">Whether the upload was declared CSV (required for single-column files).</param>
    /// <param name="cancellationToken">Stop reading when the caller's deadline or shutdown expires.</param>
    /// <param name="append">Optional sink for verbatim field characters after unescaping CSV quotes.</param>
    /// <param name="complete">Optional sink for the one-based logical record and column of each field, including empty ones.</param>
    public static bool Read(Stream stream, bool explicitCsv, CancellationToken cancellationToken,
        Action<char>? append = null, Action<int, int>? complete = null)
    {
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true),
            detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        bool quoted = false, closed = false, untouched = true, comma = false, content = false, pending = false;
        int row = 1, column = 1;
        try
        {
            if (reader.Peek() == 0xfeff) reader.Read();
            int c;
            while ((c = reader.Read()) >= 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (char.IsControl((char)c) && c is not ('\r' or '\n' or '\t')) return false;
                if (!char.IsWhiteSpace((char)c)) content = true;
                if (quoted)
                {
                    if (c != '"') { append?.Invoke((char)c); continue; }
                    if (reader.Peek() == '"') { reader.Read(); append?.Invoke('"'); continue; }
                    quoted = false;
                    closed = true;
                    continue;
                }
                if (c is ',' or '\r' or '\n')
                {
                    complete?.Invoke(row, column);
                    untouched = true;
                    closed = false;
                    pending = c == ',';
                    if (pending) { comma = true; column++; }
                    else
                    {
                        if (c == '\r' && reader.Peek() == '\n') reader.Read();
                        row++;
                        column = 1;
                    }
                    continue;
                }
                if (closed || c == '"' && !untouched) return false;
                if (c == '"') quoted = true;
                else append?.Invoke((char)c);
                untouched = false;
                pending = true;
            }
            if (!content || quoted || (!comma && !explicitCsv)) return false;
            if (pending) complete?.Invoke(row, column);
            return true;
        }
        catch (DecoderFallbackException) { return false; }
    }
}
