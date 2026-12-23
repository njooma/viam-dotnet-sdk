using Viam.App.Data.V1;
using Viam.Core.App;

namespace Viam.Core.Test.App
{
    public class BsonTests
    {
        [Test]
        public void EncodesTheSpecificationExample()
        {
            // {"hello": "world"}, from the BSON specification.
            var expected = new byte[]
            {
                0x16, 0x00, 0x00, 0x00, 0x02, (byte)'h', (byte)'e', (byte)'l', (byte)'l', (byte)'o', 0x00,
                0x06, 0x00, 0x00, 0x00, (byte)'w', (byte)'o', (byte)'r', (byte)'l', (byte)'d', 0x00, 0x00
            };

            Assert.That(Bson.Encode(new Dictionary<string, object?> { ["hello"] = "world" }), Is.EqualTo(expected));
            Assert.That(Bson.Decode(expected), Is.EqualTo(new Dictionary<string, object?> { ["hello"] = "world" }));
        }

        [Test]
        public void RoundTripsSupportedTypes()
        {
            var id = BsonObjectId.Parse("507f1f77bcf86cd799439011");
            var guid = Guid.NewGuid();
            var when = new DateTime(2024, 5, 6, 7, 8, 9, 123, DateTimeKind.Utc);
            var document = new Dictionary<string, object?>
            {
                ["double"] = 1.5,
                ["string"] = "text ✓",
                ["document"] = new Dictionary<string, object?> { ["nested"] = true },
                ["array"] = new object?[] { 1, "two", null },
                ["binary"] = new byte[] { 1, 2, 3 },
                ["guid"] = guid,
                ["objectId"] = id,
                ["false"] = false,
                ["date"] = when,
                ["null"] = null,
                ["regex"] = new BsonRegularExpression("^a", "i"),
                ["int32"] = 42,
                ["int64"] = 1L << 40
            };

            var decoded = Bson.Decode(Bson.Encode(document));

            Assert.That(decoded.Keys, Is.EqualTo(document.Keys));
            Assert.That(decoded["double"], Is.EqualTo(1.5));
            Assert.That(decoded["string"], Is.EqualTo("text ✓"));
            Assert.That(decoded["document"], Is.EqualTo(new Dictionary<string, object?> { ["nested"] = true }));
            Assert.That(decoded["array"], Is.EqualTo(new List<object?> { 1, "two", null }));
            Assert.That(decoded["binary"], Is.EqualTo(new byte[] { 1, 2, 3 }));
            Assert.That(decoded["guid"], Is.EqualTo(guid));
            Assert.That(decoded["objectId"], Is.EqualTo(id));
            Assert.That(decoded["objectId"]!.ToString(), Is.EqualTo("507f1f77bcf86cd799439011"));
            Assert.That(decoded["false"], Is.EqualTo(false));
            Assert.That(decoded["date"], Is.EqualTo(when));
            Assert.That(((DateTime)decoded["date"]!).Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That(decoded["null"], Is.Null);
            Assert.That(decoded["regex"], Is.EqualTo(new BsonRegularExpression("^a", "i")));
            Assert.That(decoded["int32"], Is.EqualTo(42));
            Assert.That(decoded["int64"], Is.EqualTo(1L << 40));
        }

        [Test]
        public void EncodesOtherDictionaryAndNumberTypes()
        {
            var decoded = Bson.Decode(Bson.Encode(new Dictionary<string, object?>
            {
                ["typed"] = new Dictionary<string, int> { ["a"] = 1 },
                ["float"] = 2.5f,
                ["short"] = (short)3,
                ["uint"] = 4u,
                ["local"] = new DateTimeOffset(2024, 1, 1, 1, 0, 0, TimeSpan.FromHours(1)),
                ["enum"] = Order.Descending
            }));

            Assert.That(decoded["typed"], Is.EqualTo(new Dictionary<string, object?> { ["a"] = 1 }));
            Assert.That(decoded["float"], Is.EqualTo(2.5));
            Assert.That(decoded["short"], Is.EqualTo(3));
            Assert.That(decoded["uint"], Is.EqualTo(4L));
            Assert.That(decoded["local"], Is.EqualTo(new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
            Assert.That(decoded["enum"], Is.EqualTo("Descending"));
        }

        [Test]
        public void DecodesDecimal128()
        {
            // 1.5 is a coefficient of 15 with an exponent of -1 (biased by 6176).
            var high = (ulong)(6176 - 1) << 49;
            var bytes = new List<byte>();
            bytes.AddRange(BitConverter.GetBytes(0)); // length, patched below
            bytes.Add(0x13);
            bytes.AddRange("d"u8.ToArray());
            bytes.Add(0);
            bytes.AddRange(BitConverter.GetBytes(15UL));
            bytes.AddRange(BitConverter.GetBytes(high));
            bytes.Add(0);
            var array = bytes.ToArray();
            BitConverter.GetBytes(array.Length).CopyTo(array, 0);

            Assert.That(Bson.Decode(array)["d"], Is.EqualTo(1.5m));
        }

        [Test]
        public void RejectsInvalidInput()
        {
            Assert.Throws<ArgumentException>(() => Bson.Encode("not a document"));
            Assert.Throws<ArgumentException>(() => Bson.Encode(new Dictionary<string, object?> { ["x"] = new object() }));
            Assert.Throws<FormatException>(() => Bson.Decode(new byte[] { 5, 0, 0 }));
            Assert.Throws<FormatException>(() => Bson.Decode(new byte[] { 6, 0, 0, 0, 0, 0 }));
        }

        [Test]
        public void ObjectIdsCompareByValue()
        {
            var a = BsonObjectId.Parse("507f1f77bcf86cd799439011");
            var b = BsonObjectId.Parse("507F1F77BCF86CD799439011");

            Assert.That(a, Is.EqualTo(b));
            Assert.That(a == b, Is.True);
            Assert.That(a.GetHashCode(), Is.EqualTo(b.GetHashCode()));
            Assert.Throws<ArgumentException>(() => _ = new BsonObjectId(new byte[3]));
        }
    }

    public class DataFilterTests
    {
        [Test]
        public void CreateSetsEveryField()
        {
            var start = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var end = start.AddDays(1);

            var filter = DataFilter.Create("motor-1", "motor", "IsPowered", "rover", "robot-1", "main", "part-1",
                ["loc-1"], ["org-1"], ["image/png"], start, end, ["tag"], ["cat"], "ds-1");

            Assert.That(filter.ComponentName, Is.EqualTo("motor-1"));
            Assert.That(filter.ComponentType, Is.EqualTo("motor"));
            Assert.That(filter.Method, Is.EqualTo("IsPowered"));
            Assert.That(filter.RobotName, Is.EqualTo("rover"));
            Assert.That(filter.RobotId, Is.EqualTo("robot-1"));
            Assert.That(filter.PartName, Is.EqualTo("main"));
            Assert.That(filter.PartId, Is.EqualTo("part-1"));
            Assert.That(filter.LocationIds, Is.EqualTo(new[] { "loc-1" }));
            Assert.That(filter.OrganizationIds, Is.EqualTo(new[] { "org-1" }));
            Assert.That(filter.MimeType, Is.EqualTo(new[] { "image/png" }));
            Assert.That(filter.Interval.Start.ToDateTime(), Is.EqualTo(start));
            Assert.That(filter.Interval.End.ToDateTime(), Is.EqualTo(end));
            Assert.That(filter.TagsFilter.Tags, Is.EqualTo(new[] { "tag" }));
            Assert.That(filter.BboxLabels, Is.EqualTo(new[] { "cat" }));
            Assert.That(filter.DatasetId, Is.EqualTo("ds-1"));
        }

        [Test]
        public void CreateLeavesUnsetFieldsEmpty()
        {
            var filter = DataFilter.Create(startTime: new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc));

            Assert.That(filter.ComponentName, Is.Empty);
            Assert.That(filter.OrganizationIds, Is.Empty);
            Assert.That(filter.Interval.End, Is.Null);
            Assert.That(DataFilter.Create().Interval, Is.Null);
        }
    }
}
