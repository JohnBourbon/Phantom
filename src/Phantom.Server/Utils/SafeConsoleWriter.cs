using System.Text;

namespace Phantom.Server.Utils;

/// <summary>Console writer that swallows I/O errors (e.g. broken stdout pipe).</summary>
public sealed class SafeConsoleWriter(TextWriter inner) : TextWriter
{
    private volatile bool _broken;

    public override Encoding Encoding => inner.Encoding;

    private void Guard(Action a)
    {
        if (_broken) return;
        try { a(); } catch (IOException) { _broken = true; } catch (ObjectDisposedException) { _broken = true; }
    }

    public override void Write(char value) => Guard(() => inner.Write(value));
    public override void Write(string? value) => Guard(() => inner.Write(value));
    public override void Write(char[] buffer, int index, int count) => Guard(() => inner.Write(buffer, index, count));
    public override void WriteLine(string? value) => Guard(() => inner.WriteLine(value));
    public override void Flush() => Guard(inner.Flush);
}
