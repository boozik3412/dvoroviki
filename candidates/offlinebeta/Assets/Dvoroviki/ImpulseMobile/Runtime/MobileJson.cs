#nullable enable
using System;
using System.Collections.Generic;
using System.Text;

namespace Dvoroviki.ImpulseMobile
{
    internal readonly struct MobileJsonNumber
    {
        public MobileJsonNumber(string text) { Text = text; }
        public string Text { get; }
    }

    internal sealed class MobileJson
    {
        private const int HardMaximumBytes = 1048576;
        private const int MaximumDepth = 32;
        private const int MaximumNodes = 20000;
        private readonly string source;
        private int cursor;
        private int nodes;

        private MobileJson(string source) { this.source = source; }

        public static Dictionary<string, object?> Parse(byte[] bytes, int maximumBytes = 65536)
        {
            if (maximumBytes < 1 || maximumBytes > HardMaximumBytes)
                throw new MobilePackageException(MobileLoadFailure.InvalidArgument);
            if (bytes == null || bytes.Length == 0 || bytes.Length > maximumBytes)
                throw new MobilePackageException(MobileLoadFailure.ManifestInvalid);
            string text;
            try { text = new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException)
            { throw new MobilePackageException(MobileLoadFailure.ManifestInvalid); }
            if (text.Length == 0 || text[0] == '\ufeff')
                throw new MobilePackageException(MobileLoadFailure.ManifestInvalid);
            var reader = new MobileJson(text);
            object? value = reader.ReadValue(0);
            reader.SkipSpace();
            if (reader.cursor != text.Length || !(value is Dictionary<string, object?> root))
                throw new MobilePackageException(MobileLoadFailure.ManifestInvalid);
            return root;
        }

        private object? ReadValue(int depth)
        {
            if (depth > MaximumDepth || ++nodes > MaximumNodes)
                throw new MobilePackageException(MobileLoadFailure.ManifestInvalid);
            SkipSpace();
            if (cursor >= source.Length) Bad();
            char token = source[cursor];
            if (token == '{') return ReadObject(depth + 1);
            if (token == '[') return ReadArray(depth + 1);
            if (token == '"') return ReadString();
            if (token == '-' || IsDigit(token)) return ReadNumber();
            if (Consume("true")) return true;
            if (Consume("false")) return false;
            if (Consume("null")) return null;
            Bad();
            return null;
        }

        private Dictionary<string, object?> ReadObject(int depth)
        {
            Expect('{');
            var values = new Dictionary<string, object?>(StringComparer.Ordinal);
            SkipSpace();
            if (Take('}')) return values;
            while (true)
            {
                SkipSpace();
                if (cursor >= source.Length || source[cursor] != '"') Bad();
                string key = ReadString();
                if (key.Length == 0 || values.ContainsKey(key)) Bad();
                SkipSpace();
                Expect(':');
                values.Add(key, ReadValue(depth));
                SkipSpace();
                if (Take('}')) return values;
                Expect(',');
            }
        }

        private List<object?> ReadArray(int depth)
        {
            Expect('[');
            var values = new List<object?>();
            SkipSpace();
            if (Take(']')) return values;
            while (true)
            {
                values.Add(ReadValue(depth));
                SkipSpace();
                if (Take(']')) return values;
                Expect(',');
            }
        }

        private string ReadString()
        {
            Expect('"');
            var result = new StringBuilder();
            while (cursor < source.Length)
            {
                char value = source[cursor++];
                if (value == '"') return result.ToString();
                if (value < 0x20) Bad();
                if (value != '\\')
                {
                    result.Append(value);
                    continue;
                }
                if (cursor >= source.Length) Bad();
                char escaped = source[cursor++];
                switch (escaped)
                {
                    case '"': result.Append('"'); break;
                    case '\\': result.Append('\\'); break;
                    case '/': result.Append('/'); break;
                    case 'b': result.Append('\b'); break;
                    case 'f': result.Append('\f'); break;
                    case 'n': result.Append('\n'); break;
                    case 'r': result.Append('\r'); break;
                    case 't': result.Append('\t'); break;
                    case 'u':
                        int first = ReadHex4();
                        if (char.IsHighSurrogate((char)first))
                        {
                            if (!Take('\\') || !Take('u')) Bad();
                            int second = ReadHex4();
                            if (!char.IsLowSurrogate((char)second)) Bad();
                            result.Append((char)first).Append((char)second);
                        }
                        else
                        {
                            if (char.IsLowSurrogate((char)first)) Bad();
                            result.Append((char)first);
                        }
                        break;
                    default: Bad(); break;
                }
            }
            Bad();
            return string.Empty;
        }

        private MobileJsonNumber ReadNumber()
        {
            int start = cursor;
            Take('-');
            if (Take('0'))
            {
                if (cursor < source.Length && IsDigit(source[cursor])) Bad();
            }
            else
            {
                if (cursor >= source.Length || source[cursor] < '1' || source[cursor] > '9') Bad();
                while (cursor < source.Length && IsDigit(source[cursor])) cursor++;
            }
            if (Take('.'))
            {
                int fraction = cursor;
                while (cursor < source.Length && IsDigit(source[cursor])) cursor++;
                if (cursor == fraction) Bad();
            }
            if (cursor < source.Length && (source[cursor] == 'e' || source[cursor] == 'E'))
            {
                cursor++;
                if (cursor < source.Length && (source[cursor] == '+' || source[cursor] == '-')) cursor++;
                int exponent = cursor;
                while (cursor < source.Length && IsDigit(source[cursor])) cursor++;
                if (cursor == exponent) Bad();
            }
            return new MobileJsonNumber(source.Substring(start, cursor - start));
        }

        private int ReadHex4()
        {
            if (cursor + 4 > source.Length) Bad();
            int value = 0;
            for (int index = 0; index < 4; index++)
            {
                char digit = source[cursor++];
                int number = digit >= '0' && digit <= '9' ? digit - '0' :
                    digit >= 'a' && digit <= 'f' ? digit - 'a' + 10 :
                    digit >= 'A' && digit <= 'F' ? digit - 'A' + 10 : -1;
                if (number < 0) Bad();
                value = value * 16 + number;
            }
            return value;
        }

        private bool Consume(string literal)
        {
            if (cursor + literal.Length > source.Length ||
                string.CompareOrdinal(source, cursor, literal, 0, literal.Length) != 0)
                return false;
            cursor += literal.Length;
            return true;
        }

        private bool Take(char expected)
        {
            if (cursor >= source.Length || source[cursor] != expected) return false;
            cursor++;
            return true;
        }

        private void Expect(char expected)
        {
            if (!Take(expected)) Bad();
        }

        private void SkipSpace()
        {
            while (cursor < source.Length &&
                (source[cursor] == ' ' || source[cursor] == '\r' ||
                 source[cursor] == '\n' || source[cursor] == '\t')) cursor++;
        }

        private static bool IsDigit(char value) => value >= '0' && value <= '9';

        private static void Bad() => throw new MobilePackageException(MobileLoadFailure.ManifestInvalid);
    }
}
