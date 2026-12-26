#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Dvoroviki.ImpulseMotion
{
    // A bounded, strict reader for the pinned DVMOT001 index. No executable JSON model.
    internal sealed class ImpulseMotionJson
    {
        private readonly string source;
        private int cursor, nodes;
        private ImpulseMotionJson(string source) { this.source = source; }

        public static Dictionary<string, object?> Parse(byte[] utf8)
        {
            if (utf8.Length == 0 || utf8.Length > 2 * 1024 * 1024)
                throw MotionFailure.Of(ImpulseMotionError.IndexLimit);
            string value;
            try { value = new UTF8Encoding(false, true).GetString(utf8); }
            catch (DecoderFallbackException)
            { throw MotionFailure.Of(ImpulseMotionError.IndexJson); }
            if (value.Length > 2 * 1024 * 1024 || value[0] == '\ufeff')
                throw MotionFailure.Of(ImpulseMotionError.IndexJson);
            var reader = new ImpulseMotionJson(value);
            object? root = reader.Value(0);
            reader.Space();
            if (reader.cursor != value.Length || !(root is Dictionary<string, object?> obj))
                throw MotionFailure.Of(ImpulseMotionError.IndexJson);
            return obj;
        }

        private object? Value(int depth)
        {
            if (depth > 32 || ++nodes > 20000)
                throw MotionFailure.Of(ImpulseMotionError.IndexLimit);
            Space();
            if (cursor >= source.Length) Bad();
            char c = source[cursor];
            if (c == '{') return Object(depth + 1);
            if (c == '[') return Array(depth + 1);
            if (c == '"') return String();
            if (c == '-' || c >= '0' && c <= '9') return Number();
            if (Consume("true")) return true;
            if (Consume("false")) return false;
            if (Consume("null")) return null;
            Bad(); return null;
        }

        private Dictionary<string, object?> Object(int depth)
        {
            cursor++;
            var result = new Dictionary<string, object?>(StringComparer.Ordinal);
            Space();
            if (Take('}')) return result;
            while (true)
            {
                Space();
                if (cursor >= source.Length || source[cursor] != '"') Bad();
                string key = String();
                if (key.Length == 0 || result.ContainsKey(key)) Bad();
                Space();
                if (!Take(':')) Bad();
                result.Add(key, Value(depth));
                Space();
                if (Take('}')) return result;
                if (!Take(',')) Bad();
            }
        }

        private List<object?> Array(int depth)
        {
            cursor++;
            var result = new List<object?>();
            Space();
            if (Take(']')) return result;
            while (true)
            {
                result.Add(Value(depth));
                Space();
                if (Take(']')) return result;
                if (!Take(',')) Bad();
            }
        }

        private string String()
        {
            cursor++;
            var value = new StringBuilder();
            while (cursor < source.Length)
            {
                char c = source[cursor++];
                if (c == '"') return value.ToString();
                if (c < 0x20) Bad();
                if (c != '\\') value.Append(c);
                else
                {
                    if (cursor >= source.Length) Bad();
                    char escaped = source[cursor++];
                    switch (escaped)
                    {
                        case '"': value.Append('"'); break;
                        case '\\': value.Append('\\'); break;
                        case '/': value.Append('/'); break;
                        case 'b': value.Append('\b'); break;
                        case 'f': value.Append('\f'); break;
                        case 'n': value.Append('\n'); break;
                        case 'r': value.Append('\r'); break;
                        case 't': value.Append('\t'); break;
                        case 'u':
                            if (cursor + 4 > source.Length) Bad();
                            if (!ushort.TryParse(source.Substring(cursor, 4),
                                    NumberStyles.AllowHexSpecifier,
                                    CultureInfo.InvariantCulture, out ushort code)) Bad();
                            cursor += 4;
                            value.Append((char)code);
                            break;
                        default: Bad(); break;
                    }
                }
                if (value.Length > 65536) Bad();
            }
            Bad(); return string.Empty;
        }

        private MotionNumber Number()
        {
            int start = cursor;
            if (Take('-') && cursor >= source.Length) Bad();
            if (Take('0'))
            { if (cursor < source.Length && char.IsDigit(source[cursor])) Bad(); }
            else
            {
                if (cursor >= source.Length || source[cursor] < '1' || source[cursor] > '9') Bad();
                do { cursor++; } while (cursor < source.Length &&
                    source[cursor] >= '0' && source[cursor] <= '9');
            }
            if (Take('.'))
            {
                int digits = cursor;
                while (cursor < source.Length && source[cursor] >= '0' && source[cursor] <= '9') cursor++;
                if (cursor == digits) Bad();
            }
            if (Take('e') || Take('E'))
            {
                if (!Take('+')) Take('-');
                int digits = cursor;
                while (cursor < source.Length && source[cursor] >= '0' && source[cursor] <= '9') cursor++;
                if (cursor == digits) Bad();
            }
            if (cursor - start > 64) Bad();
            return new MotionNumber(source.Substring(start, cursor - start));
        }

        private bool Consume(string text)
        {
            if (cursor + text.Length > source.Length ||
                string.CompareOrdinal(source, cursor, text, 0, text.Length) != 0)
                return false;
            cursor += text.Length; return true;
        }
        private bool Take(char value)
        {
            if (cursor >= source.Length || source[cursor] != value) return false;
            cursor++; return true;
        }
        private void Space()
        {
            while (cursor < source.Length &&
                (source[cursor] == ' ' || source[cursor] == '\n' ||
                 source[cursor] == '\r' || source[cursor] == '\t')) cursor++;
        }
        private static void Bad() => throw MotionFailure.Of(ImpulseMotionError.IndexJson);

        internal readonly struct MotionNumber
        {
            public MotionNumber(string raw) { Raw = raw; }
            public string Raw { get; }
        }
    }

    internal static class MotionJsonFields
    {
        public static Dictionary<string, object?> Object(object? value, ImpulseMotionError error)
        {
            if (value is Dictionary<string, object?> obj) return obj;
            throw MotionFailure.Of(error);
        }
        public static List<object?> Array(object? value, ImpulseMotionError error)
        {
            if (value is List<object?> array) return array;
            throw MotionFailure.Of(error);
        }
        public static void Exact(Dictionary<string, object?> obj, ImpulseMotionError error,
            params string[] keys)
        {
            if (obj.Count != keys.Length) throw MotionFailure.Of(error);
            foreach (string key in keys)
                if (!obj.ContainsKey(key)) throw MotionFailure.Of(error);
        }
        public static object? Field(Dictionary<string, object?> obj, string key,
            ImpulseMotionError error)
        {
            if (!obj.TryGetValue(key, out object? value)) throw MotionFailure.Of(error);
            return value;
        }
        public static string Text(object? value, ImpulseMotionError error)
        {
            if (value is string text && text.Length <= 65536) return text;
            throw MotionFailure.Of(error);
        }
        public static bool Boolean(object? value, ImpulseMotionError error)
        {
            if (value is bool yes) return yes;
            throw MotionFailure.Of(error);
        }
        public static ulong UInt(object? value, ulong low, ulong high, ImpulseMotionError error)
        {
            if (!(value is ImpulseMotionJson.MotionNumber number) ||
                number.Raw.IndexOfAny(new[] { '.', 'e', 'E', '-' }) >= 0 ||
                !ulong.TryParse(number.Raw, NumberStyles.None,
                    CultureInfo.InvariantCulture, out ulong result) ||
                result < low || result > high) throw MotionFailure.Of(error);
            return result;
        }
        public static double FiniteNumber(object? value, ImpulseMotionError error)
        {
            if (!(value is ImpulseMotionJson.MotionNumber number) ||
                !double.TryParse(number.Raw, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double result) ||
                double.IsNaN(result) || double.IsInfinity(result))
                throw MotionFailure.Of(error);
            return result;
        }
        public static string Sha(object? value, ImpulseMotionError error)
        {
            string text = Text(value, error);
            if (text.Length != 64) throw MotionFailure.Of(error);
            foreach (char c in text)
                if (!(c >= '0' && c <= '9' || c >= 'a' && c <= 'f'))
                    throw MotionFailure.Of(error);
            return text;
        }
    }
}
