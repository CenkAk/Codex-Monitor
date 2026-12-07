using System.Text;

namespace Kesila.Codex;

internal sealed class ProtocolLineReader(TextReader reader)
{
    private const int MaxLineLength = 1024 * 1024;
    private readonly char[] _buffer = new char[4096];
    private int _position;
    private int _length;

    // Only the protocol loop reads this instance. A partial line may span several pipe reads.
    public async Task<string?> ReadAsync(CancellationToken stop)
    {
        StringBuilder? pending = null;
        while (true)
        {
            if (_position == _length)
            {
                _position = 0;
                try { _length = await reader.ReadAsync(_buffer.AsMemory(), stop).ConfigureAwait(false); }
                catch (DecoderFallbackException) { throw new IOException("App Server output was not valid UTF-8."); }
                if (_length == 0) return pending?.ToString().TrimEnd('\r');
            }

            var newline = Array.IndexOf(_buffer, '\n', _position, _length - _position);
            var end = newline < 0 ? _length : newline;
            var length = end - _position;
            if ((pending?.Length ?? 0) + length > MaxLineLength)
                throw new IOException("App Server output exceeded the maximum line length.");
            var start = _position;
            _position = newline < 0 ? end : end + 1;

            if (pending is null && newline >= 0)
            {
                if (length > 0 && _buffer[end - 1] == '\r') length--;
                return new string(_buffer, start, length);
            }

            (pending ??= new StringBuilder()).Append(_buffer, start, length);
            if (newline >= 0) return pending.ToString().TrimEnd('\r');
        }
    }
}
