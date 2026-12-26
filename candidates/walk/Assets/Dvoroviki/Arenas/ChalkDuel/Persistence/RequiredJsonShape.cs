#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Dvoroviki.Arenas.ChalkDuel
{
    internal static class RequiredJsonShape
    {
        private const int MaximumJsonLength = 32768;
        private const int MaximumDepth = 64;

        public static bool TryValidateChalkDuelSave(string json, out string messageCode)
        {
            if (json.Length > MaximumJsonLength)
            {
                messageCode = "invalid_json";
                return false;
            }

            JsonNode root;
            try
            {
                root = new Parser(json).Parse();
            }
            catch (FormatException)
            {
                messageCode = "invalid_json";
                return false;
            }

            if (root.Kind != JsonNodeKind.Object ||
                !HasInt32(root, "schema_version") ||
                !Has(root, "rules_version", JsonNodeKind.String) ||
                !Has(root, "bot_policy_version", JsonNodeKind.String) ||
                !Has(root, "mode", JsonNodeKind.String) ||
                !HasInt32(root, "round_index") ||
                !Has(root, "player_mark", JsonNodeKind.String) ||
                !Has(root, "moves", JsonNodeKind.Array) ||
                !Has(root, "snapshot", JsonNodeKind.Object))
            {
                messageCode = "missing_required_field";
                return false;
            }

            JsonNode moves = root.Properties!["moves"];
            foreach (JsonNode move in moves.Items!)
            {
                if (move.Kind != JsonNodeKind.Object ||
                    !Has(move, "mark", JsonNodeKind.String) ||
                    !HasInt32(move, "row") ||
                    !HasInt32(move, "column"))
                {
                    messageCode = "missing_required_field";
                    return false;
                }
            }

            JsonNode snapshot = root.Properties["snapshot"];
            if (!Has(snapshot, "board", JsonNodeKind.String) ||
                !Has(snapshot, "next_player", JsonNodeKind.String) ||
                !Has(snapshot, "outcome", JsonNodeKind.String) ||
                !HasInt32(snapshot, "move_count"))
            {
                messageCode = "missing_required_field";
                return false;
            }

            messageCode = string.Empty;
            return true;
        }

        private static bool Has(JsonNode node, string name, JsonNodeKind kind)
        {
            return node.Properties != null &&
                node.Properties.TryGetValue(name, out JsonNode value) &&
                value.Kind == kind;
        }

        private static bool HasInt32(JsonNode node, string name)
        {
            return node.Properties != null &&
                node.Properties.TryGetValue(name, out JsonNode value) &&
                value.Kind == JsonNodeKind.Number &&
                int.TryParse(value.NumberText, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _);
        }

        private enum JsonNodeKind { Object, Array, String, Number, Literal }

        private sealed class JsonNode
        {
            private JsonNode(JsonNodeKind kind)
            {
                Kind = kind;
            }

            public JsonNodeKind Kind { get; }
            public Dictionary<string, JsonNode>? Properties { get; private set; }
            public List<JsonNode>? Items { get; private set; }
            public string? NumberText { get; private set; }

            public static JsonNode Object(Dictionary<string, JsonNode> properties)
            {
                return new JsonNode(JsonNodeKind.Object) { Properties = properties };
            }

            public static JsonNode Array(List<JsonNode> items)
            {
                return new JsonNode(JsonNodeKind.Array) { Items = items };
            }

            public static JsonNode Scalar(JsonNodeKind kind)
            {
                return new JsonNode(kind);
            }

            public static JsonNode Number(string value)
            {
                return new JsonNode(JsonNodeKind.Number) { NumberText = value };
            }
        }

        private sealed class Parser
        {
            private readonly string text;
            private int index;

            public Parser(string text)
            {
                this.text = text;
            }

            public JsonNode Parse()
            {
                JsonNode value = ParseValue(0);
                SkipWhitespace();
                if (index != text.Length) throw Invalid("Unexpected trailing JSON content.");
                return value;
            }

            private JsonNode ParseValue(int depth)
            {
                if (depth > MaximumDepth) throw Invalid("JSON nesting is too deep.");
                SkipWhitespace();
                if (index >= text.Length) throw Invalid("JSON value is missing.");
                char current = text[index];
                if (current == '{') return ParseObject(depth + 1);
                if (current == '[') return ParseArray(depth + 1);
                if (current == '"')
                {
                    ParseString();
                    return JsonNode.Scalar(JsonNodeKind.String);
                }
                if (current == '-' || IsDigit(current))
                {
                    int start = index;
                    ParseNumber();
                    return JsonNode.Number(text.Substring(start, index - start));
                }
                if (TryConsumeLiteral("true") || TryConsumeLiteral("false") || TryConsumeLiteral("null"))
                    return JsonNode.Scalar(JsonNodeKind.Literal);
                throw Invalid("Unsupported JSON token.");
            }

            private JsonNode ParseObject(int depth)
            {
                Expect('{');
                var properties = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
                SkipWhitespace();
                if (TryConsume('}')) return JsonNode.Object(properties);
                while (true)
                {
                    SkipWhitespace();
                    if (index >= text.Length || text[index] != '"') throw Invalid("JSON object key is missing.");
                    string name = ParseString();
                    SkipWhitespace();
                    Expect(':');
                    JsonNode value = ParseValue(depth);
                    if (!properties.TryAdd(name, value)) throw Invalid("JSON object contains a duplicate key.");
                    SkipWhitespace();
                    if (TryConsume('}')) return JsonNode.Object(properties);
                    Expect(',');
                }
            }

            private JsonNode ParseArray(int depth)
            {
                Expect('[');
                var items = new List<JsonNode>();
                SkipWhitespace();
                if (TryConsume(']')) return JsonNode.Array(items);
                while (true)
                {
                    items.Add(ParseValue(depth));
                    SkipWhitespace();
                    if (TryConsume(']')) return JsonNode.Array(items);
                    Expect(',');
                }
            }

            private string ParseString()
            {
                Expect('"');
                var value = new StringBuilder();
                while (index < text.Length)
                {
                    char current = text[index++];
                    if (current == '"') return value.ToString();
                    if (current < ' ') throw Invalid("JSON string contains a control character.");
                    if (current != '\\')
                    {
                        value.Append(current);
                        continue;
                    }
                    if (index >= text.Length) throw Invalid("JSON escape is incomplete.");
                    char escaped = text[index++];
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
                        case 'u': value.Append(ParseUnicodeEscape()); break;
                        default: throw Invalid("JSON escape is invalid.");
                    }
                }
                throw Invalid("JSON string is unterminated.");
            }

            private char ParseUnicodeEscape()
            {
                if (index + 4 > text.Length) throw Invalid("JSON unicode escape is incomplete.");
                int value = 0;
                for (int offset = 0; offset < 4; offset++)
                {
                    char current = text[index++];
                    value = checked(value * 16 + HexValue(current));
                }
                return (char)value;
            }

            private void ParseNumber()
            {
                if (TryConsume('-') && index >= text.Length) throw Invalid("JSON number is incomplete.");
                if (TryConsume('0'))
                {
                    if (index < text.Length && IsDigit(text[index])) throw Invalid("JSON number has a leading zero.");
                }
                else
                {
                    if (index >= text.Length || text[index] < '1' || text[index] > '9')
                        throw Invalid("JSON number is invalid.");
                    while (index < text.Length && IsDigit(text[index])) index++;
                }
                if (TryConsume('.'))
                {
                    int start = index;
                    while (index < text.Length && IsDigit(text[index])) index++;
                    if (index == start) throw Invalid("JSON fraction is incomplete.");
                }
                if (index < text.Length && (text[index] == 'e' || text[index] == 'E'))
                {
                    index++;
                    if (index < text.Length && (text[index] == '+' || text[index] == '-')) index++;
                    int start = index;
                    while (index < text.Length && IsDigit(text[index])) index++;
                    if (index == start) throw Invalid("JSON exponent is incomplete.");
                }
            }

            private bool TryConsumeLiteral(string literal)
            {
                if (index + literal.Length > text.Length ||
                    string.CompareOrdinal(text, index, literal, 0, literal.Length) != 0)
                    return false;
                index += literal.Length;
                return true;
            }

            private bool TryConsume(char expected)
            {
                if (index >= text.Length || text[index] != expected) return false;
                index++;
                return true;
            }

            private void Expect(char expected)
            {
                if (!TryConsume(expected)) throw Invalid("Expected JSON token: " + expected);
            }

            private void SkipWhitespace()
            {
                while (index < text.Length && char.IsWhiteSpace(text[index])) index++;
            }

            private static bool IsDigit(char value)
            {
                return value >= '0' && value <= '9';
            }

            private static int HexValue(char value)
            {
                if (value >= '0' && value <= '9') return value - '0';
                if (value >= 'a' && value <= 'f') return value - 'a' + 10;
                if (value >= 'A' && value <= 'F') return value - 'A' + 10;
                throw Invalid("JSON unicode escape contains a non-hex character.");
            }

            private static FormatException Invalid(string message)
            {
                return new FormatException(message);
            }
        }
    }
}
