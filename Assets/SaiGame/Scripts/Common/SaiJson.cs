using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SaiGame.Services
{
    /// <summary>
    /// A small JSON document model used where JsonUtility cannot help: free-form objects,
    /// raw JSON fields and recursive trees. Parse reads RFC 8259 JSON; ToJson writes compact JSON.
    /// Object keys keep their insertion order.
    /// </summary>
    public sealed class SaiJson
    {
        private const int MaxDepth = 128;

        private readonly SaiJsonKind kind;
        private readonly bool boolean;
        private readonly string text;
        private readonly List<SaiJson> items;
        private readonly List<string> keys;
        private readonly Dictionary<string, SaiJson> members;

        private SaiJson(SaiJsonKind kind, bool boolean = false, string text = null)
        {
            this.kind = kind;
            this.boolean = boolean;
            this.text = text;
            if (kind == SaiJsonKind.Array)
                this.items = new List<SaiJson>();
            if (kind == SaiJsonKind.Object)
            {
                this.keys = new List<string>();
                this.members = new Dictionary<string, SaiJson>(StringComparer.Ordinal);
            }
        }

        public static SaiJson Null => new SaiJson(SaiJsonKind.Null);

        public SaiJsonKind Kind => this.kind;

        public bool IsNull => this.kind == SaiJsonKind.Null;

        /// <summary>Text of a string; the literal of a number or boolean; null otherwise.</summary>
        public string AsString
        {
            get
            {
                switch (this.kind)
                {
                    case SaiJsonKind.String:
                    case SaiJsonKind.Number:
                        return this.text;
                    case SaiJsonKind.Boolean:
                        return this.boolean ? "true" : "false";
                    default:
                        return null;
                }
            }
        }

        /// <summary>The value of a boolean; null for any other kind.</summary>
        public bool? AsBool => this.kind == SaiJsonKind.Boolean ? this.boolean : (bool?)null;

        /// <summary>The value of a whole number that fits in an int; null otherwise.</summary>
        public int? AsInt =>
            this.kind == SaiJsonKind.Number &&
            int.TryParse(this.text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
                ? value
                : (int?)null;

        /// <summary>Elements of an array; empty for any other kind.</summary>
        public IReadOnlyList<SaiJson> Items => this.items ?? (IReadOnlyList<SaiJson>)Array.Empty<SaiJson>();

        /// <summary>Member of an object, or null when missing or when this is not an object. Setting null stores JSON null.</summary>
        public SaiJson this[string key]
        {
            get
            {
                if (this.members == null || key == null)
                    return null;
                return this.members.TryGetValue(key, out SaiJson value) ? value : null;
            }
            set
            {
                if (this.members == null)
                    throw new InvalidOperationException("Only a JSON object has members.");
                if (key == null)
                    throw new ArgumentNullException(nameof(key));
                if (!this.members.ContainsKey(key))
                    this.keys.Add(key);
                this.members[key] = value ?? Null;
            }
        }

        public static SaiJson NewObject() => new SaiJson(SaiJsonKind.Object);

        public static SaiJson NewArray() => new SaiJson(SaiJsonKind.Array);

        public void Add(SaiJson value)
        {
            if (this.items == null)
                throw new InvalidOperationException("Only a JSON array has elements.");
            this.items.Add(value ?? Null);
        }

        public static implicit operator SaiJson(string value) =>
            value == null ? Null : new SaiJson(SaiJsonKind.String, text: value);

        public static implicit operator SaiJson(bool value) => new SaiJson(SaiJsonKind.Boolean, value);

        public static implicit operator SaiJson(int value) =>
            new SaiJson(SaiJsonKind.Number, text: value.ToString(CultureInfo.InvariantCulture));

        public static implicit operator SaiJson(long value) =>
            new SaiJson(SaiJsonKind.Number, text: value.ToString(CultureInfo.InvariantCulture));

        /// <summary>Parses any JSON value. Throws FormatException on invalid JSON.</summary>
        public static SaiJson Parse(string json)
        {
            if (json == null)
                throw new FormatException("JSON is null.");
            Reader reader = new Reader(json);
            reader.SkipWhitespace();
            SaiJson value = reader.ReadValue(0);
            reader.SkipWhitespace();
            if (!reader.AtEnd)
                throw reader.Error("Unexpected text after the JSON value");
            return value;
        }

        /// <summary>Parses JSON that must be an object. Throws FormatException otherwise.</summary>
        public static SaiJson ParseObject(string json) => ParseKind(json, SaiJsonKind.Object, "a JSON object");

        /// <summary>Parses JSON that must be an array. Throws FormatException otherwise.</summary>
        public static SaiJson ParseArray(string json) => ParseKind(json, SaiJsonKind.Array, "a JSON array");

        /// <summary>Compact JSON text of this value.</summary>
        public string ToJson()
        {
            StringBuilder builder = new StringBuilder();
            this.Write(builder);
            return builder.ToString();
        }

        public override string ToString() => this.ToJson();

        private static SaiJson ParseKind(string json, SaiJsonKind expected, string description)
        {
            SaiJson value = Parse(json);
            if (value.kind != expected)
                throw new FormatException($"Expected {description}.");
            return value;
        }

        private void Write(StringBuilder builder)
        {
            switch (this.kind)
            {
                case SaiJsonKind.Null:
                    builder.Append("null");
                    break;
                case SaiJsonKind.Boolean:
                    builder.Append(this.boolean ? "true" : "false");
                    break;
                case SaiJsonKind.Number:
                    builder.Append(this.text);
                    break;
                case SaiJsonKind.String:
                    WriteString(builder, this.text);
                    break;
                case SaiJsonKind.Array:
                    builder.Append('[');
                    for (int i = 0; i < this.items.Count; i++)
                    {
                        if (i > 0)
                            builder.Append(',');
                        this.items[i].Write(builder);
                    }
                    builder.Append(']');
                    break;
                case SaiJsonKind.Object:
                    builder.Append('{');
                    for (int i = 0; i < this.keys.Count; i++)
                    {
                        if (i > 0)
                            builder.Append(',');
                        WriteString(builder, this.keys[i]);
                        builder.Append(':');
                        this.members[this.keys[i]].Write(builder);
                    }
                    builder.Append('}');
                    break;
            }
        }

        private static void WriteString(StringBuilder builder, string value)
        {
            builder.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\b': builder.Append("\\b"); break;
                    case '\f': builder.Append("\\f"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (c < ' ')
                            builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            builder.Append(c);
                        break;
                }
            }
            builder.Append('"');
        }

        /// <summary>Recursive-descent reader over the JSON text.</summary>
        private sealed class Reader
        {
            private readonly string json;
            private int position;

            public Reader(string json)
            {
                this.json = json;
            }

            public bool AtEnd => this.position >= this.json.Length;

            public FormatException Error(string message) =>
                new FormatException($"{message} at position {this.position}.");

            public void SkipWhitespace()
            {
                while (!this.AtEnd)
                {
                    char c = this.json[this.position];
                    if (c != ' ' && c != '\t' && c != '\n' && c != '\r')
                        return;
                    this.position++;
                }
            }

            public SaiJson ReadValue(int depth)
            {
                if (depth > MaxDepth)
                    throw this.Error("JSON is nested too deeply");
                if (this.AtEnd)
                    throw this.Error("Unexpected end of JSON");

                char c = this.json[this.position];
                switch (c)
                {
                    case '{': return this.ReadObject(depth);
                    case '[': return this.ReadArray(depth);
                    case '"': return new SaiJson(SaiJsonKind.String, text: this.ReadString());
                    case 't': this.Expect("true"); return new SaiJson(SaiJsonKind.Boolean, true);
                    case 'f': this.Expect("false"); return new SaiJson(SaiJsonKind.Boolean, false);
                    case 'n': this.Expect("null"); return Null;
                    default:
                        if (c == '-' || (c >= '0' && c <= '9'))
                            return new SaiJson(SaiJsonKind.Number, text: this.ReadNumber());
                        throw this.Error($"Unexpected character '{c}'");
                }
            }

            private SaiJson ReadObject(int depth)
            {
                SaiJson value = NewObject();
                this.position++;
                this.SkipWhitespace();
                if (this.TryConsume('}'))
                    return value;
                while (true)
                {
                    this.SkipWhitespace();
                    if (this.AtEnd || this.json[this.position] != '"')
                        throw this.Error("Expected a property name");
                    string key = this.ReadString();
                    this.SkipWhitespace();
                    if (!this.TryConsume(':'))
                        throw this.Error("Expected ':'");
                    this.SkipWhitespace();
                    value[key] = this.ReadValue(depth + 1);
                    this.SkipWhitespace();
                    if (this.TryConsume('}'))
                        return value;
                    if (!this.TryConsume(','))
                        throw this.Error("Expected ',' or '}'");
                }
            }

            private SaiJson ReadArray(int depth)
            {
                SaiJson value = NewArray();
                this.position++;
                this.SkipWhitespace();
                if (this.TryConsume(']'))
                    return value;
                while (true)
                {
                    this.SkipWhitespace();
                    value.Add(this.ReadValue(depth + 1));
                    this.SkipWhitespace();
                    if (this.TryConsume(']'))
                        return value;
                    if (!this.TryConsume(','))
                        throw this.Error("Expected ',' or ']'");
                }
            }

            private string ReadString()
            {
                this.position++;
                StringBuilder builder = new StringBuilder();
                while (true)
                {
                    if (this.AtEnd)
                        throw this.Error("Unterminated string");
                    char c = this.json[this.position++];
                    if (c == '"')
                        return builder.ToString();
                    if (c < ' ')
                        throw this.Error("Control character in string");
                    if (c != '\\')
                    {
                        builder.Append(c);
                        continue;
                    }
                    if (this.AtEnd)
                        throw this.Error("Unterminated escape");
                    char escape = this.json[this.position++];
                    switch (escape)
                    {
                        case '"': builder.Append('"'); break;
                        case '\\': builder.Append('\\'); break;
                        case '/': builder.Append('/'); break;
                        case 'b': builder.Append('\b'); break;
                        case 'f': builder.Append('\f'); break;
                        case 'n': builder.Append('\n'); break;
                        case 'r': builder.Append('\r'); break;
                        case 't': builder.Append('\t'); break;
                        case 'u':
                            if (this.position + 4 > this.json.Length ||
                                !int.TryParse(this.json.Substring(this.position, 4), NumberStyles.HexNumber,
                                    CultureInfo.InvariantCulture, out int code))
                                throw this.Error("Invalid unicode escape");
                            builder.Append((char)code);
                            this.position += 4;
                            break;
                        default:
                            throw this.Error($"Invalid escape '\\{escape}'");
                    }
                }
            }

            private string ReadNumber()
            {
                int start = this.position;
                this.TryConsume('-');
                if (this.TryConsume('0'))
                {
                    // A leading zero cannot be followed by more digits.
                }
                else if (!this.ConsumeDigits())
                    throw this.Error("Invalid number");
                if (this.TryConsume('.') && !this.ConsumeDigits())
                    throw this.Error("Invalid number fraction");
                if (this.TryConsume('e') || this.TryConsume('E'))
                {
                    if (!this.TryConsume('+'))
                        this.TryConsume('-');
                    if (!this.ConsumeDigits())
                        throw this.Error("Invalid number exponent");
                }
                return this.json.Substring(start, this.position - start);
            }

            private bool ConsumeDigits()
            {
                int start = this.position;
                while (!this.AtEnd && this.json[this.position] >= '0' && this.json[this.position] <= '9')
                    this.position++;
                return this.position > start;
            }

            private bool TryConsume(char c)
            {
                if (this.AtEnd || this.json[this.position] != c)
                    return false;
                this.position++;
                return true;
            }

            private void Expect(string literal)
            {
                if (string.CompareOrdinal(this.json, this.position, literal, 0, literal.Length) != 0)
                    throw this.Error($"Expected '{literal}'");
                this.position += literal.Length;
            }
        }
    }
}
