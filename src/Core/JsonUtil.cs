using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace VcManager.Core
{
    internal static class JsonUtil
    {
        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            return serializer;
        }

        public static string ToJson(object value)
        {
            return CreateSerializer().Serialize(value);
        }

        public static T FromJson<T>(string json)
        {
            if (string.IsNullOrEmpty(json)) return default(T);
            return CreateSerializer().Deserialize<T>(json);
        }

        public static string ReadFile(string path)
        {
            if (!File.Exists(PathUtil.Long(path))) return null;
            return File.ReadAllText(PathUtil.Long(path), Encoding.UTF8);
        }

        public static T ReadFile<T>(string path)
        {
            string json = ReadFile(path);
            return FromJson<T>(json);
        }

        public static void WriteFile(string path, object value)
        {
            string parent = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(PathUtil.Long(parent));
            string json = ToJson(value);
            File.WriteAllText(PathUtil.Long(path), json, new UTF8Encoding(false));
        }

        public static void AppendLine(string path, object value)
        {
            string parent = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(PathUtil.Long(parent));
            File.AppendAllText(PathUtil.Long(path), ToJson(value) + "\r\n", new UTF8Encoding(false));
        }

        public static string Canonical(object value)
        {
            StringBuilder builder = new StringBuilder();
            AppendCanonical(builder, value);
            return builder.ToString();
        }

        private static void AppendCanonical(StringBuilder builder, object value)
        {
            if (value == null)
            {
                builder.Append("null");
                return;
            }

            if (value is string)
            {
                builder.Append(Quote((string)value));
                return;
            }

            if (value is bool)
            {
                builder.Append(((bool)value) ? "true" : "false");
                return;
            }

            if (value is DateTime)
            {
                builder.Append(Quote(((DateTime)value).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)));
                return;
            }

            if (value is char)
            {
                builder.Append(Quote(value.ToString()));
                return;
            }

            if (value is byte || value is short || value is ushort || value is int || value is uint || value is long || value is ulong || value is float || value is double || value is decimal)
            {
                builder.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                return;
            }

            IDictionary dictionary = value as IDictionary;
            if (dictionary != null)
            {
                List<string> keys = new List<string>();
                foreach (object key in dictionary.Keys) keys.Add(Convert.ToString(key, CultureInfo.InvariantCulture));
                keys.Sort(StringComparer.Ordinal);
                builder.Append('{');
                for (int i = 0; i < keys.Count; i++)
                {
                    if (i > 0) builder.Append(',');
                    builder.Append(Quote(keys[i]));
                    builder.Append(':');
                    AppendCanonical(builder, dictionary[keys[i]]);
                }
                builder.Append('}');
                return;
            }

            IEnumerable enumerable = value as IEnumerable;
            if (enumerable != null)
            {
                builder.Append('[');
                bool first = true;
                foreach (object item in enumerable)
                {
                    if (!first) builder.Append(',');
                    first = false;
                    AppendCanonical(builder, item);
                }
                builder.Append(']');
                return;
            }

            Dictionary<string, object> properties = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (System.Reflection.PropertyInfo property in value.GetType().GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                if (property.CanRead && property.GetIndexParameters().Length == 0)
                {
                    properties[property.Name] = property.GetValue(value, null);
                }
            }
            AppendCanonical(builder, properties);
        }

        private static string Quote(string value)
        {
            StringBuilder builder = new StringBuilder();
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
                        if (c < 0x20) builder.Append("\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else builder.Append(c);
                        break;
                }
            }
            builder.Append('"');
            return builder.ToString();
        }

        public static string Sha256Utf8(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes);
                return FileUtil.Hex(hash);
            }
        }
    }
}
