using Google.Protobuf;
using Viam.Core.Resources.Services.MLModelService;
using Viam.Service.Mlmodel.V1;

namespace Viam.Core.Test.Services
{
    public class TensorConversionsTests
    {
        private static IEnumerable<TestCaseData> EveryDataType()
        {
            yield return Case(new sbyte[] { sbyte.MinValue, -1, 0, 1, 42, sbyte.MaxValue }, TensorDataType.Int8,
                FlatTensor.TensorOneofCase.Int8Tensor);
            yield return Case(new byte[] { 0, 1, 42, 128, 200, byte.MaxValue }, TensorDataType.UInt8,
                FlatTensor.TensorOneofCase.Uint8Tensor);
            yield return Case(new short[] { short.MinValue, -1, 0, 1, 42, short.MaxValue }, TensorDataType.Int16,
                FlatTensor.TensorOneofCase.Int16Tensor);
            yield return Case(new ushort[] { 0, 1, 42, 32768, 60000, ushort.MaxValue }, TensorDataType.UInt16,
                FlatTensor.TensorOneofCase.Uint16Tensor);
            yield return Case(new[] { int.MinValue, -1, 0, 1, 42, int.MaxValue }, TensorDataType.Int32,
                FlatTensor.TensorOneofCase.Int32Tensor);
            yield return Case(new uint[] { 0, 1, 42, 1u << 31, 4000000000, uint.MaxValue }, TensorDataType.UInt32,
                FlatTensor.TensorOneofCase.Uint32Tensor);
            yield return Case(new[] { long.MinValue, -1, 0, 1, 42, long.MaxValue }, TensorDataType.Int64,
                FlatTensor.TensorOneofCase.Int64Tensor);
            yield return Case(new ulong[] { 0, 1, 42, 1ul << 63, 10000000000000000000, ulong.MaxValue },
                TensorDataType.UInt64, FlatTensor.TensorOneofCase.Uint64Tensor);
            yield return Case(new[] { float.MinValue, -1.5f, 0f, 0.25f, float.Epsilon, float.MaxValue },
                TensorDataType.Float32, FlatTensor.TensorOneofCase.FloatTensor);
            yield return Case(new[] { double.MinValue, -1.5, 0, 0.25, double.Epsilon, double.MaxValue },
                TensorDataType.Float64, FlatTensor.TensorOneofCase.DoubleTensor);
        }

        private static TestCaseData Case<T>(T[] data, TensorDataType dataType, FlatTensor.TensorOneofCase flatCase)
            where T : unmanaged =>
            new TestCaseData(new Tensor<T>(data, 2, 3), dataType, flatCase).SetArgDisplayNames(typeof(T).Name);

        private static Array DataOf(Tensor tensor) =>
            (Array)tensor.GetType().GetProperty(nameof(Tensor<int>.Data))!.GetValue(tensor)!;

        [TestCaseSource(nameof(EveryDataType))]
        public void RoundTripsEveryDataType(Tensor tensor, TensorDataType dataType,
            FlatTensor.TensorOneofCase flatCase)
        {
            Assert.That(tensor.DataType, Is.EqualTo(dataType));

            var flat = tensor.ToFlatTensor();
            Assert.That(flat.TensorCase, Is.EqualTo(flatCase));
            Assert.That(flat.Shape, Is.EqualTo(new ulong[] { 2, 3 }));

            // Go over the wire format too, so the test covers what a peer would actually receive.
            var parsed = FlatTensor.Parser.ParseFrom(flat.ToByteString());
            var roundTripped = parsed.ToTensor();
            Assert.That(roundTripped.GetType(), Is.EqualTo(tensor.GetType()));
            Assert.That(roundTripped.DataType, Is.EqualTo(dataType));
            Assert.That(roundTripped.Shape, Is.EqualTo(new[] { 2, 3 }));
            Assert.That(DataOf(roundTripped), Is.EqualTo(DataOf(tensor)));
        }

        [Test]
        public void EightBitIntegersTravelAsRawBytes()
        {
            var flat = new Tensor<sbyte>([-1, 2, -128], 3).ToFlatTensor();
            Assert.That(flat.Int8Tensor.Data.ToByteArray(), Is.EqualTo(new byte[] { 0xFF, 2, 0x80 }));
        }

        [Test]
        public void SixteenBitIntegersTravelAsUInt32LikePython()
        {
            // numpy's astype(np.uint32) sign-extends negative int16 values, and the Python SDK truncates them back.
            var flat = new Tensor<short>([-1, 2, short.MinValue], 3).ToFlatTensor();
            Assert.That(flat.Int16Tensor.Data, Is.EqualTo(new uint[] { uint.MaxValue, 2, 0xFFFF8000 }));

            var fromPython = new FlatTensor
            {
                Shape = { 2 },
                Int16Tensor = new FlatTensorDataInt16 { Data = { 4294967295, 7 } }
            };
            Assert.That(fromPython.ToTensor().As<short>().Data, Is.EqualTo(new short[] { -1, 7 }));
        }

        [Test]
        public void ScalarsHaveAnEmptyShape()
        {
            var flat = new Tensor<double>([3.5]).ToFlatTensor();
            Assert.That(flat.Shape, Is.Empty);
            var tensor = flat.ToTensor().As<double>();
            Assert.That(tensor.Shape, Is.Empty);
            Assert.That(tensor.Data, Is.EqualTo(new[] { 3.5 }));
        }

        [Test]
        public void ConvertsNamedTensors()
        {
            var tensors = new Dictionary<string, Tensor>
            {
                ["image"] = Tensor.Create(new byte[] { 1, 2, 3, 4, 5, 6 }, 1, 2, 3),
                ["scores"] = Tensor.Create(new[] { 0.5f, 0.25f }, 2),
            };

            var flat = FlatTensors.Parser.ParseFrom(tensors.ToFlatTensors().ToByteString());
            var roundTripped = flat.ToTensors();

            Assert.That(roundTripped.Keys, Is.EquivalentTo(new[] { "image", "scores" }));
            Assert.That(roundTripped["image"].Shape, Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(roundTripped["image"].As<byte>().Data, Is.EqualTo(new byte[] { 1, 2, 3, 4, 5, 6 }));
            Assert.That(roundTripped["scores"].As<float>().Data, Is.EqualTo(new[] { 0.5f, 0.25f }));
        }

        [Test]
        public void SkipsFlatTensorsWithoutData()
        {
            var flat = new FlatTensors { Tensors = { ["empty"] = new FlatTensor { Shape = { 0 } } } };
            Assert.That(flat.ToTensors(), Is.Empty);
            Assert.Throws<ArgumentException>(() => flat.Tensors["empty"].ToTensor());
        }

        [Test]
        public void RejectsMismatchedShapes()
        {
            Assert.Throws<ArgumentException>(() => _ = new Tensor<int>([1, 2, 3], 2, 2));
            Assert.Throws<ArgumentException>(() => _ = new Tensor<int>([1, 2], -1, -2));

            var flat = new FlatTensor { Shape = { 4 }, FloatTensor = new FlatTensorDataFloat { Data = { 1f } } };
            Assert.Throws<ArgumentException>(() => flat.ToTensor());
        }

        [Test]
        public void RejectsUnsupportedElementTypes()
        {
            Assert.Throws<NotSupportedException>(() => _ = new Tensor<char>(['a'], 1));
        }

        [Test]
        public void AsChecksTheElementType()
        {
            Tensor tensor = new Tensor<int>([1], 1);
            Assert.That(tensor.As<int>().Data, Is.EqualTo(new[] { 1 }));
            Assert.Throws<InvalidCastException>(() => tensor.As<long>());
        }
    }
}
