using System;
using System.Buffers.Binary;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;

namespace Viam.Core.App
{
    /// <summary>
    /// A 12-byte MongoDB ObjectId, as found in the <c>_id</c> field of documents returned by MQL and SQL queries.
    /// </summary>
    public readonly struct BsonObjectId : IEquatable<BsonObjectId>
    {
        private readonly byte[]? _bytes;

        /// <summary>Create an ObjectId from its 12 bytes.</summary>
        public BsonObjectId(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length != 12)
                throw new ArgumentException("An ObjectId is 12 bytes long", nameof(bytes));
            _bytes = bytes.ToArray();
        }

        /// <summary>The ObjectId's 12 bytes.</summary>
        public ReadOnlySpan<byte> Bytes => _bytes ?? new byte[12];

        /// <summary>Parse an ObjectId from its 24-character hexadecimal form.</summary>
        public static BsonObjectId Parse(string hex) => new(Convert.FromHexString(hex));

        /// <summary>The ObjectId in its 24-character lowercase hexadecimal form.</summary>
        public override string ToString() => Convert.ToHexString(Bytes).ToLowerInvariant();

        /// <inheritdoc />
        public bool Equals(BsonObjectId other) => Bytes.SequenceEqual(other.Bytes);

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is BsonObjectId other && Equals(other);

        /// <summary>Compare two ObjectIds for equality.</summary>
        public static bool operator ==(BsonObjectId left, BsonObjectId right) => left.Equals(right);

        /// <summary>Compare two ObjectIds for inequality.</summary>
        public static bool operator !=(BsonObjectId left, BsonObjectId right) => !left.Equals(right);

        /// <inheritdoc />
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.AddBytes(Bytes);
            return hash.ToHashCode();
        }
    }

    /// <summary>
    /// A BSON regular expression: a pattern and its option flags (for example <c>i</c> for case-insensitive).
    /// </summary>
    public sealed record BsonRegularExpression(string Pattern, string Options = "");

    /// <summary>
    /// A minimal BSON encoder and decoder for MQL queries, query results and index specifications.
    /// </summary>
    /// <remarks>
    /// Documents decode to <see cref="Dictionary{TKey,TValue}"/> of string to object, arrays to <see cref="List{T}"/>
    /// of object, dates to UTC <see cref="DateTime"/>s, binary data to byte arrays (or <see cref="Guid"/> for UUIDs),
    /// 32 and 64-bit integers to <see cref="int"/> and <see cref="long"/>, and decimal128 to <see cref="decimal"/>
    /// where it fits (otherwise <see cref="double"/>).
    /// </remarks>
    internal static class Bson
    {
        private static readonly UTF8Encoding Utf8 = new(false, true);

        public static byte[] Encode(object document)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream, Utf8, leaveOpen: true);
            WriteDocument(writer, Entries(document)
                              ?? throw new ArgumentException(
                                  $"A BSON document must be a dictionary with string keys, not {document.GetType().Name}",
                                  nameof(document)));
            writer.Flush();
            return stream.ToArray();
        }

        public static Dictionary<string, object?> Decode(ReadOnlySpan<byte> bytes)
        {
            var position = 0;
            var document = ReadDocument(bytes, ref position);
            if (position != bytes.Length)
                throw new FormatException("Trailing bytes after the BSON document");
            return document;
        }

        // Returns the key/value pairs of a dictionary-like object, or null if it is not one.
        private static IEnumerable<KeyValuePair<string, object?>>? Entries(object value)
        {
            switch (value)
            {
                case IEnumerable<KeyValuePair<string, object?>> pairs:
                    return pairs;
                case IDictionary dictionary:
                    return DictionaryEntries(dictionary);
                default:
                    return null;
            }

            static IEnumerable<KeyValuePair<string, object?>> DictionaryEntries(IDictionary dictionary)
            {
                foreach (DictionaryEntry entry in dictionary)
                {
                    if (entry.Key is not string key)
                        throw new ArgumentException("BSON document keys must be strings");
                    yield return new KeyValuePair<string, object?>(key, entry.Value);
                }
            }
        }

        private static void WriteDocument(BinaryWriter writer, IEnumerable<KeyValuePair<string, object?>> entries)
        {
            var start = writer.BaseStream.Position;
            writer.Write(0); // length placeholder
            foreach (var (key, value) in entries)
                WriteElement(writer, key, value);
            writer.Write((byte)0);
            var end = writer.BaseStream.Position;
            writer.BaseStream.Position = start;
            writer.Write(checked((int)(end - start)));
            writer.BaseStream.Position = end;
        }

        private static void WriteArray(BinaryWriter writer, IEnumerable items)
        {
            var index = 0;
            WriteDocument(writer, Indexed());
            return;

            IEnumerable<KeyValuePair<string, object?>> Indexed()
            {
                foreach (var item in items)
                    yield return new KeyValuePair<string, object?>((index++).ToString(), item);
            }
        }

        private static void WriteCString(BinaryWriter writer, string value)
        {
            if (value.Contains('\0'))
                throw new ArgumentException("BSON keys and regular expressions cannot contain null characters");
            writer.Write(Utf8.GetBytes(value));
            writer.Write((byte)0);
        }

        private static void WriteString(BinaryWriter writer, string value)
        {
            var bytes = Utf8.GetBytes(value);
            writer.Write(bytes.Length + 1);
            writer.Write(bytes);
            writer.Write((byte)0);
        }

        private static void WriteBinary(BinaryWriter writer, byte subtype, ReadOnlySpan<byte> bytes)
        {
            writer.Write(bytes.Length);
            writer.Write(subtype);
            writer.Write(bytes);
        }

        private static void WriteElement(BinaryWriter writer, string key, object? value)
        {
            void Header(byte type)
            {
                writer.Write(type);
                WriteCString(writer, key);
            }

            switch (value)
            {
                case null:
                    Header(0x0A);
                    break;
                case string s:
                    Header(0x02);
                    WriteString(writer, s);
                    break;
                case bool b:
                    Header(0x08);
                    writer.Write(b ? (byte)1 : (byte)0);
                    break;
                case double or float:
                    Header(0x01);
                    writer.Write(Convert.ToDouble(value));
                    break;
                case int or short or ushort or byte or sbyte:
                    Header(0x10);
                    writer.Write(Convert.ToInt32(value));
                    break;
                case long or uint:
                    Header(0x12);
                    writer.Write(Convert.ToInt64(value));
                    break;
                case ulong u:
                    Header(0x12);
                    writer.Write(checked((long)u));
                    break;
                case DateTime dt:
                    Header(0x09);
                    writer.Write(new DateTimeOffset(dt.Kind == DateTimeKind.Unspecified
                        ? DateTime.SpecifyKind(dt, DateTimeKind.Utc)
                        : dt.ToUniversalTime()).ToUnixTimeMilliseconds());
                    break;
                case DateTimeOffset dto:
                    Header(0x09);
                    writer.Write(dto.ToUnixTimeMilliseconds());
                    break;
                case BsonObjectId id:
                    Header(0x07);
                    writer.Write(id.Bytes);
                    break;
                case BsonRegularExpression regex:
                    Header(0x0B);
                    WriteCString(writer, regex.Pattern);
                    WriteCString(writer, regex.Options);
                    break;
                case Guid guid:
                    Header(0x05);
                    WriteBinary(writer, 0x04, guid.ToByteArray(bigEndian: true));
                    break;
                case byte[] bytes:
                    Header(0x05);
                    WriteBinary(writer, 0x00, bytes);
                    break;
                case ReadOnlyMemory<byte> memory:
                    Header(0x05);
                    WriteBinary(writer, 0x00, memory.Span);
                    break;
                case Enum e:
                    Header(0x02);
                    WriteString(writer, e.ToString());
                    break;
                default:
                    if (Entries(value) is { } entries)
                    {
                        Header(0x03);
                        WriteDocument(writer, entries);
                    }
                    else if (value is IEnumerable items)
                    {
                        Header(0x04);
                        WriteArray(writer, items);
                    }
                    else
                    {
                        throw new ArgumentException(
                            $"Cannot encode a value of type {value.GetType().Name} as BSON (field '{key}')");
                    }

                    break;
            }
        }

        private static ReadOnlySpan<byte> Take(ReadOnlySpan<byte> bytes, ref int position, int count)
        {
            if (count < 0 || position + count > bytes.Length)
                throw new FormatException("Truncated BSON document");
            var slice = bytes.Slice(position, count);
            position += count;
            return slice;
        }

        private static int ReadInt32(ReadOnlySpan<byte> bytes, ref int position) =>
            BinaryPrimitives.ReadInt32LittleEndian(Take(bytes, ref position, 4));

        private static long ReadInt64(ReadOnlySpan<byte> bytes, ref int position) =>
            BinaryPrimitives.ReadInt64LittleEndian(Take(bytes, ref position, 8));

        private static string ReadCString(ReadOnlySpan<byte> bytes, ref int position)
        {
            var length = bytes[position..].IndexOf((byte)0);
            if (length < 0)
                throw new FormatException("Unterminated BSON string");
            var value = Utf8.GetString(Take(bytes, ref position, length));
            position++; // terminator
            return value;
        }

        private static string ReadString(ReadOnlySpan<byte> bytes, ref int position)
        {
            var length = ReadInt32(bytes, ref position);
            if (length < 1)
                throw new FormatException("Invalid BSON string length");
            var value = Utf8.GetString(Take(bytes, ref position, length - 1));
            if (Take(bytes, ref position, 1)[0] != 0)
                throw new FormatException("Unterminated BSON string");
            return value;
        }

        private static IEnumerable<(string Key, object? Value)> ReadElements(ReadOnlySpan<byte> bytes,
            ref int position)
        {
            var start = position;
            var length = ReadInt32(bytes, ref position);
            var end = start + length;
            if (length < 5 || end > bytes.Length)
                throw new FormatException("Invalid BSON document length");

            var elements = new List<(string, object?)>();
            while (position < end - 1)
            {
                var type = bytes[position++];
                var key = ReadCString(bytes, ref position);
                elements.Add((key, ReadValue(bytes, ref position, type, key)));
            }

            if (position != end - 1 || bytes[position] != 0)
                throw new FormatException("Invalid BSON document terminator");
            position = end;
            return elements;
        }

        private static Dictionary<string, object?> ReadDocument(ReadOnlySpan<byte> bytes, ref int position)
        {
            var document = new Dictionary<string, object?>();
            foreach (var (key, value) in ReadElements(bytes, ref position))
                document[key] = value;
            return document;
        }

        private static object? ReadValue(ReadOnlySpan<byte> bytes, ref int position, byte type, string key)
        {
            switch (type)
            {
                case 0x01:
                    return BinaryPrimitives.ReadDoubleLittleEndian(Take(bytes, ref position, 8));
                case 0x02:
                case 0x0D: // JavaScript code
                case 0x0E: // symbol
                    return ReadString(bytes, ref position);
                case 0x03:
                    return ReadDocument(bytes, ref position);
                case 0x04:
                    var list = new List<object?>();
                    foreach (var (_, item) in ReadElements(bytes, ref position))
                        list.Add(item);
                    return list;
                case 0x05:
                    var length = ReadInt32(bytes, ref position);
                    var subtype = Take(bytes, ref position, 1)[0];
                    var data = Take(bytes, ref position, length);
                    if (subtype == 0x02) // old binary: a nested length prefix
                        data = data[4..];
                    return subtype == 0x04 && data.Length == 16 ? new Guid(data, bigEndian: true) : data.ToArray();
                case 0x06: // undefined
                case 0x0A:
                    return null;
                case 0x07:
                    return new BsonObjectId(Take(bytes, ref position, 12));
                case 0x08:
                    return Take(bytes, ref position, 1)[0] != 0;
                case 0x09:
                    return DateTimeOffset.FromUnixTimeMilliseconds(ReadInt64(bytes, ref position)).UtcDateTime;
                case 0x0B:
                    var pattern = ReadCString(bytes, ref position);
                    return new BsonRegularExpression(pattern, ReadCString(bytes, ref position));
                case 0x10:
                    return ReadInt32(bytes, ref position);
                case 0x11: // internal MongoDB timestamp
                    return (ulong)ReadInt64(bytes, ref position);
                case 0x12:
                    return ReadInt64(bytes, ref position);
                case 0x13:
                    var low = (ulong)ReadInt64(bytes, ref position);
                    var high = (ulong)ReadInt64(bytes, ref position);
                    return DecodeDecimal128(low, high);
                default:
                    throw new FormatException($"Unsupported BSON type 0x{type:X2} in field '{key}'");
            }
        }

        private static object DecodeDecimal128(ulong low, ulong high)
        {
            var negative = (high & 0x8000_0000_0000_0000) != 0;
            if ((high & 0x7C00_0000_0000_0000) == 0x7C00_0000_0000_0000)
                return double.NaN;
            if ((high & 0x7800_0000_0000_0000) == 0x7800_0000_0000_0000)
                return negative ? double.NegativeInfinity : double.PositiveInfinity;

            int exponent;
            BigInteger coefficient;
            if ((high & 0x6000_0000_0000_0000) == 0x6000_0000_0000_0000)
            {
                // The coefficient would exceed the maximum, which is defined to mean zero.
                exponent = (int)((high >> 47) & 0x3FFF) - 6176;
                coefficient = BigInteger.Zero;
            }
            else
            {
                exponent = (int)((high >> 49) & 0x3FFF) - 6176;
                coefficient = ((BigInteger)(high & 0x0001_FFFF_FFFF_FFFF) << 64) | low;
            }

            if (exponent <= 0 && exponent >= -28 && coefficient < (BigInteger.One << 96))
            {
                var bits = coefficient.ToByteArray(isUnsigned: true, isBigEndian: false);
                Array.Resize(ref bits, 12);
                return new decimal(BitConverter.ToInt32(bits, 0), BitConverter.ToInt32(bits, 4),
                    BitConverter.ToInt32(bits, 8), negative, (byte)-exponent);
            }

            var magnitude = (double)coefficient * Math.Pow(10, exponent);
            return negative ? -magnitude : magnitude;
        }
    }
}
