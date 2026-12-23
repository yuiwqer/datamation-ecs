using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace Game.Server.Core
{
    /// <summary>
    /// 轻量 JSON 序列化器（纯 C#，不依赖 UnityEngine）：把值类型组件按公开字段写成 JSON 对象字符串，再按组件类型读回。
    /// 支持的值字段：int / long / short / byte（及其无符号） / float / double / decimal / bool / string / enum / 嵌套 struct（如 Vector3 的 x,y,z）。
    /// 不支持引用类型字段（string / 枚举 / 值类型以外的一切）：组件必须是纯值数据。
    /// </summary>
    public static class JsonComponentSerializer
    {
        // ---------------------------------------------------------------- 编码：值 → JSON 字符串

        /// <summary>把组件（装箱的值类型）序列化成 JSON 对象字符串，字段名即结构里的公开字段名。</summary>
        public static string ToJson(object component)
        {
            if (component == null)
                return "null";

            var sb = new StringBuilder();
            WriteValue(sb, component);
            return sb.ToString();
        }

        /// <summary>把 JSON 字符串反序列化成组件；JSON 非法或字段类型不匹配时抛 <see cref="FormatException"/> / <see cref="NotSupportedException"/>。</summary>
        public static object FromJson(string json, Type componentType)
        {
            if (componentType == null)
                throw new ArgumentNullException(nameof(componentType));
            if (string.IsNullOrEmpty(json))
                throw new FormatException("JSON 文本为空");

            var parser = new Parser(json);
            object node = parser.Parse();
            return ConvertTo(node, componentType);
        }

        /// <summary>泛型反序列化：JSON 字符串 → 值类型组件。</summary>
        public static T FromJson<T>(string json) where T : struct
        {
            return (T)FromJson(json, typeof(T));
        }

        private static void WriteValue(StringBuilder sb, object value)
        {
            if (value == null)
            {
                sb.Append("null");
                return;
            }

            Type type = value.GetType();

            if (type == typeof(string))
            {
                WriteString(sb, (string)value);
                return;
            }

            if (type == typeof(bool))
            {
                sb.Append((bool)value ? "true" : "false");
                return;
            }

            if (type.IsEnum)
            {
                sb.Append(Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture));
                return;
            }

            if (type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(sbyte) ||
                type == typeof(byte) || type == typeof(uint) || type == typeof(ulong) || type == typeof(ushort))
            {
                sb.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                return;
            }

            if (type == typeof(float))
            {
                float f = (float)value;
                if (float.IsNaN(f) || float.IsInfinity(f))
                    sb.Append("null");
                else
                    sb.Append(f.ToString("R", CultureInfo.InvariantCulture));
                return;
            }

            if (type == typeof(double))
            {
                double d = (double)value;
                if (double.IsNaN(d) || double.IsInfinity(d))
                    sb.Append("null");
                else
                    sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
                return;
            }

            if (type == typeof(decimal))
            {
                sb.Append(((decimal)value).ToString(CultureInfo.InvariantCulture));
                return;
            }

            if (type.IsValueType)
            {
                WriteObject(sb, value, type);
                return;
            }

            throw new NotSupportedException(
                $"JSON codec 不支持字段类型 {type.FullName}：组件只能是值类型字段（string / 枚举 / 嵌套 struct 除外不允许引用类型）");
        }

        private static void WriteObject(StringBuilder sb, object value, Type type)
        {
            FieldInfo[] fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
            sb.Append('{');
            for (int i = 0; i < fields.Length; i++)
            {
                if (i > 0)
                    sb.Append(',');

                WriteString(sb, fields[i].Name);
                sb.Append(':');
                WriteValue(sb, fields[i].GetValue(value));
            }
            sb.Append('}');
        }

        private static void WriteString(StringBuilder sb, string text)
        {
            sb.Append('"');
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        // ---------------------------------------------------------------- 解码：JSON 节点 → 组件

        private static object ConvertTo(object node, Type type)
        {
            if (type == typeof(string))
            {
                if (node == null)
                    return null;
                if (node is string s)
                    return s;
                throw new FormatException($"JSON 值不是字符串，无法转成 {type.Name}");
            }

            if (type == typeof(bool))
            {
                if (node is bool b)
                    return b;
                throw new FormatException("JSON 值不是布尔值");
            }

            if (type.IsEnum)
            {
                object number = Enum.ToObject(type, ToInt64(node));
                return number;
            }

            if (type == typeof(int))
                return checked((int)ToInt64(node));
            if (type == typeof(long))
                return ToInt64(node);
            if (type == typeof(short))
                return checked((short)ToInt64(node));
            if (type == typeof(sbyte))
                return checked((sbyte)ToInt64(node));
            if (type == typeof(byte))
                return checked((byte)ToInt64(node));
            if (type == typeof(ushort))
                return checked((ushort)ToInt64(node));
            if (type == typeof(uint))
                return checked((uint)ToInt64(node));
            if (type == typeof(ulong))
                return checked((ulong)ToInt64(node));
            if (type == typeof(float))
                return ToSingle(node);
            if (type == typeof(double))
                return ToDouble(node);
            if (type == typeof(decimal))
            {
                if (node is JsonNumber nd && decimal.TryParse(nd.Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal m))
                    return m;
                throw new FormatException("JSON 值不是数字");
            }

            if (type.IsValueType)
            {
                if (!(node is Dictionary<string, object> obj))
                    throw new FormatException($"JSON 值不是对象，无法转成结构 {type.Name}");

                object boxed = Activator.CreateInstance(type);
                FieldInfo[] fields = type.GetFields(BindingFlags.Public | BindingFlags.Instance);
                for (int i = 0; i < fields.Length; i++)
                {
                    FieldInfo field = fields[i];
                    if (!obj.TryGetValue(field.Name, out object fieldNode))
                        continue; // 缺省字段保留默认值

                    field.SetValue(boxed, ConvertTo(fieldNode, field.FieldType));
                }
                return boxed;
            }

            throw new NotSupportedException($"JSON codec 不支持字段类型 {type.FullName}");
        }

        private static long ToInt64(object node)
        {
            if (node is JsonNumber number)
            {
                if (long.TryParse(number.Raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long value))
                    return value;

                // 兼容 1.0 / 1e3 这种整数写法
                if (double.TryParse(number.Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)
                    && d == Math.Truncate(d) && d >= long.MinValue && d <= long.MaxValue)
                    return (long)d;
            }

            throw new FormatException("JSON 值不是整数");
        }

        private static float ToSingle(object node)
        {
            if (node == null)
                return 0f;

            if (node is JsonNumber number && float.TryParse(number.Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
                return value;

            throw new FormatException("JSON 值不是数字");
        }

        private static double ToDouble(object node)
        {
            if (node == null)
                return 0d;

            if (node is JsonNumber number && double.TryParse(number.Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                return value;

            throw new FormatException("JSON 值不是数字");
        }

        /// <summary>JSON 数字令牌：保留原始文本，按目标字段类型再解析（避免 int / float 精度损失）。</summary>
        private readonly struct JsonNumber
        {
            public readonly string Raw;

            public JsonNumber(string raw)
            {
                Raw = raw;
            }
        }

        // ---------------------------------------------------------------- 极简 JSON 解析器

        private sealed class Parser
        {
            private readonly string _text;
            private int _pos;

            public Parser(string text)
            {
                _text = text;
            }

            public object Parse()
            {
                SkipWhitespace();
                object value = ParseValue();
                SkipWhitespace();
                if (_pos != _text.Length)
                    throw new FormatException("JSON 末尾有多余字符");
                return value;
            }

            private object ParseValue()
            {
                SkipWhitespace();
                if (_pos >= _text.Length)
                    throw new FormatException("JSON 意外结束");

                char c = _text[_pos];
                switch (c)
                {
                    case '{': return ParseObject();
                    case '[': return ParseArray();
                    case '"': return ParseString();
                    case 't': Expect("true"); return true;
                    case 'f': Expect("false"); return false;
                    case 'n': Expect("null"); return null;
                    default: return ParseNumber();
                }
            }

            private Dictionary<string, object> ParseObject()
            {
                _pos++; // {
                var obj = new Dictionary<string, object>(StringComparer.Ordinal);
                SkipWhitespace();
                if (Peek('}'))
                {
                    _pos++;
                    return obj;
                }

                while (true)
                {
                    SkipWhitespace();
                    if (_pos >= _text.Length || _text[_pos] != '"')
                        throw new FormatException("JSON 对象的键必须是字符串");

                    string key = ParseString();
                    SkipWhitespace();
                    if (_pos >= _text.Length || _text[_pos] != ':')
                        throw new FormatException("JSON 对象缺少冒号");
                    _pos++;

                    object value = ParseValue();
                    obj[key] = value;

                    SkipWhitespace();
                    if (_pos >= _text.Length)
                        throw new FormatException("JSON 对象没有结束大括号");

                    char next = _text[_pos++];
                    if (next == ',')
                        continue;
                    if (next == '}')
                        return obj;

                    throw new FormatException("JSON 对象成员之间缺少逗号或大括号");
                }
            }

            private List<object> ParseArray()
            {
                _pos++; // [
                var array = new List<object>();
                SkipWhitespace();
                if (Peek(']'))
                {
                    _pos++;
                    return array;
                }

                while (true)
                {
                    array.Add(ParseValue());
                    SkipWhitespace();
                    if (_pos >= _text.Length)
                        throw new FormatException("JSON 数组没有结束中括号");

                    char next = _text[_pos++];
                    if (next == ',')
                        continue;
                    if (next == ']')
                        return array;

                    throw new FormatException("JSON 数组元素之间缺少逗号或中括号");
                }
            }

            private string ParseString()
            {
                _pos++; // 开头的引号
                var sb = new StringBuilder();
                while (true)
                {
                    if (_pos >= _text.Length)
                        throw new FormatException("JSON 字符串没有结束引号");

                    char c = _text[_pos++];
                    if (c == '"')
                        return sb.ToString();

                    if (c != '\\')
                    {
                        if (c < 0x20)
                            throw new FormatException("JSON 字符串里不能有未转义的控制字符");
                        sb.Append(c);
                        continue;
                    }

                    if (_pos >= _text.Length)
                        throw new FormatException("JSON 转义序列不完整");

                    char escape = _text[_pos++];
                    switch (escape)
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
                                throw new FormatException("JSON \\u 转义不完整");
                            string hex = _text.Substring(_pos, 4);
                            if (!ushort.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort code))
                                throw new FormatException("JSON \\u 转义不是十六进制");
                            sb.Append((char)code);
                            _pos += 4;
                            break;
                        default:
                            throw new FormatException($"JSON 转义字符非法：\\{escape}");
                    }
                }
            }

            private JsonNumber ParseNumber()
            {
                int start = _pos;
                while (_pos < _text.Length && "+-0123456789.eE".IndexOf(_text[_pos]) >= 0)
                    _pos++;

                if (_pos == start)
                    throw new FormatException("JSON 值非法");

                return new JsonNumber(_text.Substring(start, _pos - start));
            }

            private void Expect(string literal)
            {
                if (_pos + literal.Length > _text.Length || string.CompareOrdinal(_text, _pos, literal, 0, literal.Length) != 0)
                    throw new FormatException($"JSON 值非法：期望 {literal}");

                _pos += literal.Length;
            }

            private bool Peek(char c)
            {
                return _pos < _text.Length && _text[_pos] == c;
            }

            private void SkipWhitespace()
            {
                while (_pos < _text.Length)
                {
                    char c = _text[_pos];
                    if (c == ' ' || c == '\t' || c == '\n' || c == '\r')
                        _pos++;
                    else
                        break;
                }
            }
        }
    }
}