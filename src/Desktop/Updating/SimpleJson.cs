using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace GOILauncher.Multiplayer.Updating;

/// <summary>
/// 零依赖轻量 RFC 8259 JSON 解析器，避免桌面端插件额外携带 Newtonsoft.Json。
/// </summary>
internal static class SimpleJson
{
    public static object Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new FormatException("JSON content is empty.");

        Parser parser = new(json);
        object value = parser.ParseValue();
        parser.SkipWhitespace();
        if (!parser.IsAtEnd)
            throw new FormatException($"Unexpected trailing character at position {parser.Position}.");

        return value;
    }

    private sealed class Parser
    {
        private readonly string _text;
        private int _pos;

        public int Position => _pos;
        public bool IsAtEnd => _pos >= _text.Length;

        public Parser(string text)
        {
            _text = text;
        }

        public object ParseValue()
        {
            SkipWhitespace();
            if (IsAtEnd)
                throw new FormatException("Unexpected end of JSON.");

            char ch = _text[_pos];
            return ch switch
            {
                '{' => ParseObject(),
                '[' => ParseArray(),
                '"' => ParseString(),
                't' => ParseLiteral("true", true),
                'f' => ParseLiteral("false", false),
                'n' => ParseLiteral("null", null),
                '-' or (>= '0' and <= '9') => ParseNumber(),
                _ => throw new FormatException($"Unexpected character '{ch}' at position {_pos}.")
            };
        }

        private Dictionary<string, object> ParseObject()
        {
            _pos++; // '{'
            Dictionary<string, object> obj = new(StringComparer.Ordinal);
            SkipWhitespace();
            if (TryConsume('}'))
                return obj;

            while (true)
            {
                SkipWhitespace();
                if (IsAtEnd || _text[_pos] != '"')
                    throw new FormatException($"Expected string key at position {_pos}.");

                string key = ParseString();
                SkipWhitespace();
                Expect(':');
                object value = ParseValue();
                obj[key] = value;

                SkipWhitespace();
                if (TryConsume('}'))
                    return obj;

                Expect(',');
            }
        }

        private List<object> ParseArray()
        {
            _pos++; // '['
            List<object> list = new();
            SkipWhitespace();
            if (TryConsume(']'))
                return list;

            while (true)
            {
                list.Add(ParseValue());
                SkipWhitespace();
                if (TryConsume(']'))
                    return list;

                Expect(',');
            }
        }

        private string ParseString()
        {
            Expect('"');
            StringBuilder sb = new();

            while (!IsAtEnd)
            {
                char ch = _text[_pos++];
                if (ch == '"')
                    return sb.ToString();

                if (ch != '\\')
                {
                    sb.Append(ch);
                    continue;
                }

                if (IsAtEnd)
                    throw new FormatException("Unterminated escape sequence in JSON string.");

                char esc = _text[_pos++];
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
                        if (_pos + 4 > _text.Length)
                            throw new FormatException("Invalid unicode escape in JSON string.");
                        string hex = _text.Substring(_pos, 4);
                        if (!ushort.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort code))
                            throw new FormatException($"Invalid unicode escape '\\u{hex}'.");
                        sb.Append((char)code);
                        _pos += 4;
                        break;
                    default:
                        throw new FormatException($"Unknown escape '\\{esc}' in JSON string.");
                }
            }

            throw new FormatException("Unterminated JSON string.");
        }

        private object ParseNumber()
        {
            int start = _pos;
            if (_text[_pos] == '-')
                _pos++;

            while (!IsAtEnd && _text[_pos] >= '0' && _text[_pos] <= '9')
                _pos++;

            bool isFloat = false;
            if (!IsAtEnd && _text[_pos] == '.')
            {
                isFloat = true;
                _pos++;
                while (!IsAtEnd && _text[_pos] >= '0' && _text[_pos] <= '9')
                    _pos++;
            }

            if (!IsAtEnd && (_text[_pos] == 'e' || _text[_pos] == 'E'))
            {
                isFloat = true;
                _pos++;
                if (!IsAtEnd && (_text[_pos] == '+' || _text[_pos] == '-'))
                    _pos++;
                while (!IsAtEnd && _text[_pos] >= '0' && _text[_pos] <= '9')
                    _pos++;
            }

            string token = _text.Substring(start, _pos - start);
            if (!isFloat && long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out long longVal))
                return longVal;

            if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double doubleVal))
                return doubleVal;

            throw new FormatException($"Invalid JSON number '{token}'.");
        }

        private object ParseLiteral(string expected, object value)
        {
            if (_pos + expected.Length > _text.Length
                || string.CompareOrdinal(_text, _pos, expected, 0, expected.Length) != 0)
            {
                throw new FormatException($"Expected '{expected}' at position {_pos}.");
            }

            _pos += expected.Length;
            return value;
        }

        public void SkipWhitespace()
        {
            while (!IsAtEnd)
            {
                char ch = _text[_pos];
                if (ch is ' ' or '\t' or '\r' or '\n')
                    _pos++;
                else
                    break;
            }
        }

        private bool TryConsume(char expected)
        {
            if (!IsAtEnd && _text[_pos] == expected)
            {
                _pos++;
                return true;
            }

            return false;
        }

        private void Expect(char expected)
        {
            if (IsAtEnd || _text[_pos] != expected)
                throw new FormatException($"Expected '{expected}' at position {_pos}.");
            _pos++;
        }
    }
}
