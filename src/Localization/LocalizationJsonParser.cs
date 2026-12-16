using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GOILauncher.Multiplayer.Localization;

/// <summary>
/// 零依赖且兼容 .NET 3.5 的扁平字符串词典 JSON 解析器（顶层为 <c>{ "key": "value" }</c>）。
/// 严格校验重复 key、非字符串值与非法转义，并提供行列号错误信息。
/// </summary>
internal static class LocalizationJsonParser
{
    public static Dictionary<string, string> ParseStringMap(string json)
    {
        if (AppLanguage.IsNullOrWhiteSpace(json))
            throw new FormatException("Localization JSON content is empty.");

        var parser = new Parser(json);
        Dictionary<string, string> result = parser.ParseRootObject();
        parser.SkipWhitespace();
        if (!parser.IsAtEnd)
            throw parser.Error($"Unexpected trailing character '{parser.Current}'.");

        return result;
    }

    private sealed class Parser
    {
        private readonly string _text;
        private int _pos;
        private int _line = 1;
        private int _col = 1;

        public Parser(string text)
        {
            _text = text;
            // 跳过可选 UTF-8 BOM
            if (_text.Length > 0 && _text[0] == '\uFEFF')
            {
                _pos = 1;
                _col = 2;
            }
        }

        public bool IsAtEnd => _pos >= _text.Length;
        public char Current => _text[_pos];

        public Dictionary<string, string> ParseRootObject()
        {
            SkipWhitespace();
            Expect('{');

            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            SkipWhitespace();
            if (!IsAtEnd && Current == '}')
            {
                Advance();
                return map;
            }

            while (true)
            {
                SkipWhitespace();
                if (IsAtEnd || Current != '"')
                    throw Error("Expected a string key in localization JSON object.");

                int keyLine = _line;
                int keyCol = _col;
                string key = ParseString();
                if (key.Length == 0)
                    throw new FormatException($"Localization key cannot be empty at line {keyLine}, column {keyCol}.");

                SkipWhitespace();
                Expect(':');

                SkipWhitespace();
                if (IsAtEnd || Current != '"')
                    throw Error($"Expected a string value for key '{key}'.");

                string value = ParseString();

                if (map.ContainsKey(key))
                    throw new FormatException($"Duplicate localization key '{key}' at line {keyLine}, column {keyCol}.");

                map.Add(key, value);

                SkipWhitespace();
                if (IsAtEnd)
                    throw Error("Unexpected end of JSON while reading object.");

                if (Current == ',')
                {
                    Advance();
                    continue;
                }

                if (Current == '}')
                {
                    Advance();
                    return map;
                }

                throw Error($"Expected ',' or '}}' after entry '{key}', got '{Current}'.");
            }
        }

        private string ParseString()
        {
            Expect('"');
            var sb = new StringBuilder();

            while (!IsAtEnd)
            {
                char ch = Advance();
                if (ch == '"')
                    return sb.ToString();

                if (ch == '\\')
                {
                    if (IsAtEnd)
                        throw Error("Unexpected end of JSON inside string escape.");

                    char esc = Advance();
                    switch (esc)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            sb.Append(ParseUnicodeEscape());
                            break;
                        default:
                            throw Error($"Invalid escape sequence '\\{esc}'.");
                    }

                    continue;
                }

                if (ch < 0x20)
                    throw Error($"Unescaped control character (0x{(int)ch:X2}) in string.");

                sb.Append(ch);
            }

            throw Error("Unterminated string literal.");
        }

        private char ParseUnicodeEscape()
        {
            if (_pos + 4 > _text.Length)
                throw Error("Incomplete '\\uXXXX' unicode escape.");

            string hex = _text.Substring(_pos, 4);
            for (int i = 0; i < 4; i++)
                Advance();

            if (!ushort.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort codeUnit))
                throw Error($"Invalid unicode escape '\\u{hex}'.");

            return (char)codeUnit;
        }

        private void Expect(char expected)
        {
            if (IsAtEnd)
                throw Error($"Expected '{expected}', but reached end of input.");

            char actual = Advance();
            if (actual != expected)
                throw Error($"Expected '{expected}', got '{actual}'.");
        }

        public void SkipWhitespace()
        {
            while (!IsAtEnd)
            {
                char ch = Current;
                if (ch == ' ' || ch == '\t' || ch == '\r' || ch == '\n')
                    Advance();
                else
                    break;
            }
        }

        private char Advance()
        {
            char ch = _text[_pos++];
            if (ch == '\n')
            {
                _line++;
                _col = 1;
            }
            else
            {
                _col++;
            }

            return ch;
        }

        public FormatException Error(string message)
        {
            return new FormatException($"{message} (line {_line}, column {_col})");
        }
    }
}
