using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace FloppyConsole;

// Steam libraryfolders.vdf and appmanifest_*.acf share Valve's text KeyValues format.
internal sealed class SteamKeyValues : Dictionary<string, object>
{
    private SteamKeyValues() : base(StringComparer.OrdinalIgnoreCase) { }

    internal string? Text(string key) => this.GetValueOrDefault(key) as string;
    internal SteamKeyValues? Section(string key) => this.GetValueOrDefault(key) as SteamKeyValues;

    internal static SteamKeyValues Read(string path, int limit, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var file = File.OpenRead(path);
        if (file.Length > limit) throw new InvalidDataException();
        var buffer = new byte[(int)file.Length];
        file.ReadExactly(buffer);
        var text = new UTF8Encoding(false, true).GetString(buffer);
        return new Parser(text, token).ReadObject(0);
    }

    private sealed class Parser(string text, CancellationToken token)
    {
        private int _pos = text.StartsWith('\uFEFF') ? 1 : 0;

        private void SkipSpace()
        {
            while (_pos < text.Length)
            {
                if (char.IsWhiteSpace(text[_pos])) _pos++;
                else if (text.AsSpan(_pos).StartsWith("//"))
                {
                    while (_pos < text.Length && text[_pos] is not ('\r' or '\n')) _pos++;
                }
                else break;
            }
        }

        private string ReadString()
        {
            if (text[_pos] != '"')
            {
                int start = _pos;
                while (_pos < text.Length && !char.IsWhiteSpace(text[_pos]) && text[_pos] is not ('{' or '}' or '"'))
                    _pos++;
                if (start == _pos) throw new InvalidDataException();
                return text[start.._pos];
            }
            _pos++;
            var value = new StringBuilder();
            while (_pos < text.Length)
            {
                char c = text[_pos++];
                if (c == '"') return value.ToString();
                if (c == '\\' && _pos < text.Length && text[_pos] is '\\' or '"') c = text[_pos++];
                value.Append(c);
            }
            throw new InvalidDataException();
        }

        internal SteamKeyValues ReadObject(int depth)
        {
            if (depth > 32) throw new InvalidDataException();
            var result = new SteamKeyValues();
            while (true)
            {
                token.ThrowIfCancellationRequested();
                SkipSpace();
                if (_pos == text.Length)
                    return depth == 0 ? result : throw new InvalidDataException();
                if (text[_pos] == '}')
                {
                    if (depth == 0) throw new InvalidDataException();
                    _pos++;
                    return result;
                }
                var key = ReadString();
                SkipSpace();
                if (_pos == text.Length || result.ContainsKey(key)) throw new InvalidDataException();
                if (text[_pos] == '{')
                {
                    _pos++;
                    result.Add(key, ReadObject(depth + 1));
                }
                else result.Add(key, ReadString());
            }
        }
    }
}
