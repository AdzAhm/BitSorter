using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace UnityEngine
{
    /// <summary>
    /// JSON by a class's fields, by the rules the save and the exercises were written for: a key a file does not have leaves the
    /// field as its class made it, no string and no object is null in what is written, and an enum is its number.
    /// </summary>
    public static class JsonUtility
    {
        private static readonly Dictionary<Type, FieldInfo[]> Known = new Dictionary<Type, FieldInfo[]>();

        private static FieldInfo[] FieldsOf(Type type)
        {
            if (Known.TryGetValue(type, out FieldInfo[] fields))
                return fields;
            var all = new List<FieldInfo>();
            for (Type t = type; t != null && t != typeof(object); t = t.BaseType)
            {
                var own = new List<FieldInfo>();
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!f.IsNotSerialized && !f.IsInitOnly && (f.IsPublic || f.IsDefined(typeof(SerializeField), false)) && Kept(f.FieldType))
                        own.Add(f);
                all.InsertRange(0, own);
            }
            return Known[type] = all.ToArray();
        }

        private static bool Kept(Type t)
        {
            Type item = ItemOf(t);
            if (item != null)
                return ItemOf(item) == null && Kept(item);
            return t == typeof(string) || t.IsPrimitive || t.IsEnum || t.IsDefined(typeof(SerializableAttribute), false);
        }

        private static Type ItemOf(Type t) =>
            t.IsArray ? t.GetElementType() : t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>) ? t.GetGenericArguments()[0] : null;

        public static T FromJson<T>(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return default;
            try
            {
                using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                return (T)Read(typeof(T), document.RootElement, null);
            }
            catch (JsonException e)
            {
                throw new ArgumentException("JSON parse error: " + e.Message, e);
            }
        }

        private static object Read(Type type, JsonElement from, object was)
        {
            if (from.ValueKind == JsonValueKind.Null)
                return type == typeof(string) ? "" : was;
            if (type == typeof(string))
                return from.ValueKind == JsonValueKind.String ? from.GetString() : from.GetRawText();
            if (type == typeof(bool))
                return from.ValueKind == JsonValueKind.True;
            if (type.IsPrimitive || type.IsEnum)
            {
                Type number = type.IsEnum ? Enum.GetUnderlyingType(type) : type;
                if (from.ValueKind != JsonValueKind.Number)
                    return was ?? Activator.CreateInstance(type);
                object value = number == typeof(float) || number == typeof(double) ? Convert.ChangeType(from.GetDouble(), number, CultureInfo.InvariantCulture)
                    : from.TryGetInt64(out long whole) ? Convert.ChangeType(whole, number, CultureInfo.InvariantCulture)
                    : Convert.ChangeType(from.GetDouble(), number, CultureInfo.InvariantCulture);
                return type.IsEnum ? Enum.ToObject(type, value) : value;
            }

            Type item = ItemOf(type);
            if (item != null)
            {
                if (from.ValueKind != JsonValueKind.Array)
                    return was;
                int count = from.GetArrayLength(), i = 0;
                IList list = type.IsArray ? Array.CreateInstance(item, count) : (IList)Activator.CreateInstance(type);
                foreach (JsonElement each in from.EnumerateArray())
                {
                    object made = Read(item, each, null);
                    if (type.IsArray)
                        list[i++] = made;
                    else
                        list.Add(made);
                }
                return list;
            }

            if (from.ValueKind != JsonValueKind.Object)
                return was;
            object into = was ?? Activator.CreateInstance(type, true);
            foreach (FieldInfo f in FieldsOf(type))
                if (from.TryGetProperty(f.Name, out JsonElement value))
                    f.SetValue(into, Read(f.FieldType, value, f.GetValue(into)));
            return into;
        }

        public static string ToJson(object from, bool pretty = false)
        {
            var text = new StringBuilder();
            Write(text, from.GetType(), from, pretty, 0, 0);
            return text.ToString();
        }

        private static void Write(StringBuilder text, Type type, object value, bool pretty, int indent, int depth)
        {
            if (type == typeof(string))
            {
                Quote(text, (string)value ?? "");
                return;
            }
            if (type == typeof(bool))
            {
                text.Append((bool)value ? "true" : "false");
                return;
            }
            if (type.IsEnum)
            {
                text.Append(Convert.ToInt64(value).ToString(CultureInfo.InvariantCulture));
                return;
            }
            if (type.IsPrimitive)
            {
                text.Append(value is float f ? ((double)f).ToString("R", CultureInfo.InvariantCulture)
                    : value is char c ? ((int)c).ToString(CultureInfo.InvariantCulture) : Convert.ToString(value, CultureInfo.InvariantCulture));
                return;
            }

            void Line(int at)
            {
                if (pretty)
                    text.Append('\n').Append(' ', at * 4);
            }

            Type item = ItemOf(type);
            if (item != null)
            {
                text.Append('[');
                if (value is IList list)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (i > 0)
                            text.Append(',');
                        Line(indent + 1);
                        Write(text, item, list[i], pretty, indent + 1, depth + 1);
                    }
                    if (list.Count > 0)
                        Line(indent);
                }
                text.Append(']');
                return;
            }

            if (depth > 10)   // no object is null in what is written, so a class of its own kind would never end
            {
                text.Append("{}");
                return;
            }
            value ??= Activator.CreateInstance(type, true);
            text.Append('{');
            FieldInfo[] fields = FieldsOf(type);
            for (int i = 0; i < fields.Length; i++)
            {
                if (i > 0)
                    text.Append(',');
                Line(indent + 1);
                Quote(text, fields[i].Name);
                text.Append(pretty ? ": " : ":");
                Write(text, fields[i].FieldType, fields[i].GetValue(value), pretty, indent + 1, depth + 1);
            }
            if (fields.Length > 0)
                Line(indent);
            text.Append('}');
        }

        private static void Quote(StringBuilder text, string value)
        {
            text.Append('"');
            foreach (char c in value)
                switch (c)
                {
                    case '"': text.Append("\\\""); break;
                    case '\\': text.Append("\\\\"); break;
                    case '\n': text.Append("\\n"); break;
                    case '\r': text.Append("\\r"); break;
                    case '\t': text.Append("\\t"); break;
                    default:
                        if (c < ' ' || char.IsSurrogate(c))
                            text.Append("\\u").Append(((int)c).ToString("x4"));
                        else
                            text.Append(c);
                        break;
                }
            text.Append('"');
        }
    }
}
