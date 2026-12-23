using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Google.Protobuf.WellKnownTypes;

namespace Viam.Core.App
{
    /// <summary>
    /// Converts between protobuf <see cref="Struct"/>s and plain dictionaries, recursively, as the Python SDK's
    /// <c>struct_to_dict</c> and <c>dict_to_struct</c> do.
    /// </summary>
    internal static class StructConversions
    {
        public static Dictionary<string, object?> ToDictionary(this Struct? value) =>
            value?.Fields.ToDictionary(kvp => kvp.Key, kvp => ToObject(kvp.Value)) ?? new Dictionary<string, object?>();

        public static object? ToObject(Value? value) =>
            value?.KindCase switch
            {
                Value.KindOneofCase.NumberValue => value.NumberValue,
                Value.KindOneofCase.StringValue => value.StringValue,
                Value.KindOneofCase.BoolValue => value.BoolValue,
                Value.KindOneofCase.StructValue => value.StructValue.ToDictionary(),
                Value.KindOneofCase.ListValue => value.ListValue.Values.Select(ToObject).ToList(),
                _ => null
            };

        public static Struct ToStruct(this IEnumerable<KeyValuePair<string, object?>> dictionary)
        {
            var result = new Struct();
            foreach (var (key, value) in dictionary)
                result.Fields[key] = ToValue(value);
            return result;
        }

        public static Value ToValue(object? value) =>
            value switch
            {
                null => Value.ForNull(),
                Value v => v,
                Struct s => Value.ForStruct(s),
                string s => Value.ForString(s),
                bool b => Value.ForBool(b),
                double or float or decimal or int or long or short or byte or sbyte or uint or ulong or ushort =>
                    Value.ForNumber(Convert.ToDouble(value)),
                System.Enum e => Value.ForString(e.ToString()),
                IEnumerable<KeyValuePair<string, object?>> d => Value.ForStruct(d.ToStruct()),
                IDictionary d => Value.ForStruct(d.Cast<DictionaryEntry>()
                    .Select(e => new KeyValuePair<string, object?>(
                        e.Key as string ?? throw new ArgumentException("Struct keys must be strings"), e.Value))
                    .ToStruct()),
                IEnumerable items => Value.ForList(items.Cast<object?>().Select(ToValue).ToArray()),
                _ => throw new ArgumentException($"Cannot convert a value of type {value.GetType().Name} to a Struct value")
            };

        public static DateTime ToDateTimeOrEpoch(this Timestamp? timestamp) =>
            timestamp?.ToDateTime() ?? DateTime.UnixEpoch;

        public static Timestamp ToTimestamp(this DateTime dateTime) =>
            Timestamp.FromDateTime(dateTime.Kind == DateTimeKind.Utc
                ? dateTime
                : dateTime.Kind == DateTimeKind.Local
                    ? dateTime.ToUniversalTime()
                    : DateTime.SpecifyKind(dateTime, DateTimeKind.Utc));
    }
}
