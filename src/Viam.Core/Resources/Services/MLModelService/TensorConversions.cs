using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Google.Protobuf;
using Viam.Service.Mlmodel.V1;

namespace Viam.Core.Resources.Services.MLModelService
{
    /// <summary>
    /// Converts <see cref="Tensor"/>s to and from the ML model API's <see cref="FlatTensor"/> messages.
    /// </summary>
    /// <remarks>
    /// The encoding follows the API (and the Python SDK): 8-bit integers travel as raw bytes, 16-bit integers are
    /// widened to unsigned 32-bit integers (a negative <see cref="short"/> is sign-extended, so -1 travels as
    /// 0xFFFFFFFF), and every other type travels as itself.
    /// </remarks>
    public static class TensorConversions
    {
        /// <summary>
        /// Convert a tensor to a <see cref="FlatTensor"/>.
        /// </summary>
        public static FlatTensor ToFlatTensor(this Tensor tensor)
        {
            ArgumentNullException.ThrowIfNull(tensor);
            var flat = new FlatTensor { Shape = { tensor.Shape.Select(d => (ulong)d) } };
            switch (tensor)
            {
                case Tensor<sbyte> t:
                    flat.Int8Tensor = new FlatTensorDataInt8
                    {
                        Data = ByteString.CopyFrom(MemoryMarshal.AsBytes(t.Data.AsSpan()))
                    };
                    break;
                case Tensor<byte> t:
                    flat.Uint8Tensor = new FlatTensorDataUInt8 { Data = ByteString.CopyFrom(t.Data) };
                    break;
                case Tensor<short> t:
                    flat.Int16Tensor = new FlatTensorDataInt16 { Data = { t.Data.Select(v => unchecked((uint)v)) } };
                    break;
                case Tensor<ushort> t:
                    flat.Uint16Tensor = new FlatTensorDataUInt16 { Data = { t.Data.Select(v => (uint)v) } };
                    break;
                case Tensor<int> t:
                    flat.Int32Tensor = new FlatTensorDataInt32 { Data = { t.Data } };
                    break;
                case Tensor<uint> t:
                    flat.Uint32Tensor = new FlatTensorDataUInt32 { Data = { t.Data } };
                    break;
                case Tensor<long> t:
                    flat.Int64Tensor = new FlatTensorDataInt64 { Data = { t.Data } };
                    break;
                case Tensor<ulong> t:
                    flat.Uint64Tensor = new FlatTensorDataUInt64 { Data = { t.Data } };
                    break;
                case Tensor<float> t:
                    flat.FloatTensor = new FlatTensorDataFloat { Data = { t.Data } };
                    break;
                case Tensor<double> t:
                    flat.DoubleTensor = new FlatTensorDataDouble { Data = { t.Data } };
                    break;
                default:
                    throw new NotSupportedException($"Tensors of {tensor.DataType} cannot be converted");
            }

            return flat;
        }

        /// <summary>
        /// Convert a <see cref="FlatTensor"/> to a tensor.
        /// </summary>
        /// <exception cref="ArgumentException">
        /// The flat tensor holds no data, or its shape does not match the amount of data.
        /// </exception>
        public static Tensor ToTensor(this FlatTensor flatTensor)
        {
            ArgumentNullException.ThrowIfNull(flatTensor);
            var shape = flatTensor.Shape.Select(d => checked((int)d)).ToArray();
            return flatTensor.TensorCase switch
            {
                FlatTensor.TensorOneofCase.Int8Tensor =>
                    new Tensor<sbyte>(MemoryMarshal.Cast<byte, sbyte>(flatTensor.Int8Tensor.Data.Span).ToArray(), shape),
                FlatTensor.TensorOneofCase.Uint8Tensor =>
                    new Tensor<byte>(flatTensor.Uint8Tensor.Data.ToByteArray(), shape),
                FlatTensor.TensorOneofCase.Int16Tensor =>
                    new Tensor<short>(flatTensor.Int16Tensor.Data.Select(v => unchecked((short)v)).ToArray(), shape),
                FlatTensor.TensorOneofCase.Uint16Tensor =>
                    new Tensor<ushort>(flatTensor.Uint16Tensor.Data.Select(v => unchecked((ushort)v)).ToArray(), shape),
                FlatTensor.TensorOneofCase.Int32Tensor => new Tensor<int>(flatTensor.Int32Tensor.Data.ToArray(), shape),
                FlatTensor.TensorOneofCase.Uint32Tensor => new Tensor<uint>(flatTensor.Uint32Tensor.Data.ToArray(), shape),
                FlatTensor.TensorOneofCase.Int64Tensor => new Tensor<long>(flatTensor.Int64Tensor.Data.ToArray(), shape),
                FlatTensor.TensorOneofCase.Uint64Tensor =>
                    new Tensor<ulong>(flatTensor.Uint64Tensor.Data.ToArray(), shape),
                FlatTensor.TensorOneofCase.FloatTensor => new Tensor<float>(flatTensor.FloatTensor.Data.ToArray(), shape),
                FlatTensor.TensorOneofCase.DoubleTensor =>
                    new Tensor<double>(flatTensor.DoubleTensor.Data.ToArray(), shape),
                _ => throw new ArgumentException("The flat tensor holds no data", nameof(flatTensor)),
            };
        }

        /// <summary>
        /// Convert named tensors to a <see cref="FlatTensors"/> message.
        /// </summary>
        public static FlatTensors ToFlatTensors(this IReadOnlyDictionary<string, Tensor> tensors)
        {
            ArgumentNullException.ThrowIfNull(tensors);
            var flat = new FlatTensors();
            foreach (var (name, tensor) in tensors)
                flat.Tensors[name] = tensor.ToFlatTensor();
            return flat;
        }

        /// <summary>
        /// Convert a <see cref="FlatTensors"/> message to named tensors.
        /// </summary>
        /// <remarks>As in the Python SDK, flat tensors that hold no data are left out.</remarks>
        public static Dictionary<string, Tensor> ToTensors(this FlatTensors? flatTensors)
        {
            var tensors = new Dictionary<string, Tensor>();
            if (flatTensors == null)
                return tensors;
            foreach (var (name, flatTensor) in flatTensors.Tensors)
            {
                if (flatTensor.TensorCase != FlatTensor.TensorOneofCase.None)
                    tensors[name] = flatTensor.ToTensor();
            }

            return tensors;
        }
    }
}
