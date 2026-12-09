using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DeliveryRider.Editor
{
    // Minimal JSON writer for one-line records (no package dependency). Values: null, bool, numbers, string,
    // IDictionary<string, object>, IEnumerable.
    internal static class MeasureJson3
    {
        public static string Write(object value)
        {
            var text = new StringBuilder(4096);
            Append(text, value);
            return text.ToString();
        }

        private static void Append(StringBuilder text, object value)
        {
            switch (value)
            {
                case null: text.Append("null"); break;
                case bool b: text.Append(b ? "true" : "false"); break;
                case string s: AppendString(text, s); break;
                case float f: AppendNumber(text, f); break;
                case double d: AppendNumber(text, d); break;
                case int or long or short or byte: text.Append(Convert.ToString(value, CultureInfo.InvariantCulture)); break;
                case IDictionary<string, object> map:
                    text.Append('{');
                    bool firstKey = true;
                    foreach (var pair in map)
                    {
                        if (!firstKey) text.Append(',');
                        firstKey = false;
                        AppendString(text, pair.Key);
                        text.Append(':');
                        Append(text, pair.Value);
                    }
                    text.Append('}');
                    break;
                case IDictionary<string, int> counts:
                    text.Append('{');
                    bool firstCount = true;
                    foreach (var pair in counts)
                    {
                        if (!firstCount) text.Append(',');
                        firstCount = false;
                        AppendString(text, pair.Key);
                        text.Append(':').Append(pair.Value.ToString(CultureInfo.InvariantCulture));
                    }
                    text.Append('}');
                    break;
                case IEnumerable list:
                    text.Append('[');
                    bool firstItem = true;
                    foreach (var item in list)
                    {
                        if (!firstItem) text.Append(',');
                        firstItem = false;
                        Append(text, item);
                    }
                    text.Append(']');
                    break;
                default: AppendString(text, value.ToString()); break;
            }
        }

        private static void AppendNumber(StringBuilder text, double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) { text.Append("null"); return; }
            text.Append(Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture));
        }

        private static void AppendString(StringBuilder text, string value)
        {
            text.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': text.Append("\\\""); break;
                    case '\\': text.Append("\\\\"); break;
                    case '\n': text.Append("\\n"); break;
                    case '\r': text.Append("\\r"); break;
                    case '\t': text.Append("\\t"); break;
                    default:
                        if (c < 0x20) text.Append("\\u").Append(((int)c).ToString("x4"));
                        else text.Append(c);
                        break;
                }
            }
            text.Append('"');
        }
    }
}
