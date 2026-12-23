using System;
using System.Collections.Generic;

namespace Viam.Core.Resources.Services.MLModelService
{
    /// <summary>
    /// The element types an ML model tensor can hold. Each one corresponds to one of the <c>FlatTensor</c> data
    /// types in the ML model API.
    /// </summary>
    public enum TensorDataType
    {
        /// <summary>Signed 8-bit integers (<see cref="sbyte"/>).</summary>
        Int8,

        /// <summary>Unsigned 8-bit integers (<see cref="byte"/>).</summary>
        UInt8,

        /// <summary>Signed 16-bit integers (<see cref="short"/>).</summary>
        Int16,

        /// <summary>Unsigned 16-bit integers (<see cref="ushort"/>).</summary>
        UInt16,

        /// <summary>Signed 32-bit integers (<see cref="int"/>).</summary>
        Int32,

        /// <summary>Unsigned 32-bit integers (<see cref="uint"/>).</summary>
        UInt32,

        /// <summary>Signed 64-bit integers (<see cref="long"/>).</summary>
        Int64,

        /// <summary>Unsigned 64-bit integers (<see cref="ulong"/>).</summary>
        UInt64,

        /// <summary>32-bit floating point numbers (<see cref="float"/>).</summary>
        Float32,

        /// <summary>64-bit floating point numbers (<see cref="double"/>).</summary>
        Float64,
    }

    /// <summary>
    /// An n-dimensional array passed to or returned by an ML model: a shape plus the elements, flattened in
    /// row-major (C) order. This is the C# counterpart of the numpy arrays the Python SDK uses.
    /// </summary>
    /// <remarks>
    /// Create one with <see cref="Tensor{T}"/> or <see cref="Create{T}"/>, and read one by pattern matching
    /// (<c>tensor is Tensor&lt;float&gt; floats</c>) or with <see cref="As{T}"/>. The supported element types are
    /// listed in <see cref="TensorDataType"/>. <see cref="TensorConversions"/> converts tensors to and from the
    /// API's <c>FlatTensor</c> messages.
    /// </remarks>
    public abstract class Tensor
    {
        private readonly int[] _shape;

        private protected Tensor(int[] shape, int length)
        {
            ArgumentNullException.ThrowIfNull(shape);
            long elements = 1;
            foreach (var dimension in shape)
            {
                if (dimension < 0)
                    throw new ArgumentException($"Tensor dimensions cannot be negative: [{string.Join(", ", shape)}]",
                        nameof(shape));
                elements *= dimension;
                if (elements > int.MaxValue)
                    throw new ArgumentException($"Tensor shape [{string.Join(", ", shape)}] is too large",
                        nameof(shape));
            }

            if (elements != length)
                throw new ArgumentException(
                    $"Tensor shape [{string.Join(", ", shape)}] holds {elements} elements, but the data has {length}",
                    nameof(shape));
            _shape = (int[])shape.Clone();
        }

        /// <summary>
        /// The size of each dimension. An empty shape is a scalar holding one element.
        /// </summary>
        public IReadOnlyList<int> Shape => _shape;

        /// <summary>
        /// The type of the tensor's elements.
        /// </summary>
        public abstract TensorDataType DataType { get; }

        /// <summary>
        /// The number of elements in the tensor: the product of its <see cref="Shape"/>.
        /// </summary>
        public abstract int Length { get; }

        /// <summary>
        /// Create a tensor from row-major data and a shape.
        /// </summary>
        /// <param name="data">The elements, in row-major order. The tensor uses the array without copying it.</param>
        /// <param name="shape">The size of each dimension. Its product must equal the length of the data.</param>
        public static Tensor<T> Create<T>(T[] data, params int[] shape) where T : unmanaged => new(data, shape);

        /// <summary>
        /// Get this tensor as a tensor of <typeparamref name="T"/>.
        /// </summary>
        /// <exception cref="InvalidCastException">The tensor holds a different element type.</exception>
        public Tensor<T> As<T>() where T : unmanaged =>
            this as Tensor<T> ?? throw new InvalidCastException(
                $"The tensor holds {DataType} elements, not {typeof(T).Name}");
    }

    /// <summary>
    /// A tensor whose elements are of type <typeparamref name="T"/>.
    /// </summary>
    /// <typeparam name="T">
    /// The element type: <see cref="sbyte"/>, <see cref="byte"/>, <see cref="short"/>, <see cref="ushort"/>,
    /// <see cref="int"/>, <see cref="uint"/>, <see cref="long"/>, <see cref="ulong"/>, <see cref="float"/> or
    /// <see cref="double"/>.
    /// </typeparam>
    public sealed class Tensor<T> : Tensor where T : unmanaged
    {
        /// <summary>
        /// Create a tensor from row-major data and a shape.
        /// </summary>
        /// <param name="data">The elements, in row-major order. The tensor uses the array without copying it.</param>
        /// <param name="shape">The size of each dimension. Its product must equal the length of the data.</param>
        /// <exception cref="NotSupportedException"><typeparamref name="T"/> is not a supported element type.</exception>
        /// <exception cref="ArgumentException">The shape does not match the length of the data.</exception>
        public Tensor(T[] data, params int[] shape) : base(shape, (data ?? throw new ArgumentNullException(nameof(data))).Length)
        {
            DataType = DataTypeOf();
            Data = data;
        }

        /// <summary>
        /// The elements, in row-major order.
        /// </summary>
        public T[] Data { get; }

        /// <inheritdoc />
        public override TensorDataType DataType { get; }

        /// <inheritdoc />
        public override int Length => Data.Length;

        private static TensorDataType DataTypeOf() => typeof(T) switch
        {
            var t when t == typeof(sbyte) => TensorDataType.Int8,
            var t when t == typeof(byte) => TensorDataType.UInt8,
            var t when t == typeof(short) => TensorDataType.Int16,
            var t when t == typeof(ushort) => TensorDataType.UInt16,
            var t when t == typeof(int) => TensorDataType.Int32,
            var t when t == typeof(uint) => TensorDataType.UInt32,
            var t when t == typeof(long) => TensorDataType.Int64,
            var t when t == typeof(ulong) => TensorDataType.UInt64,
            var t when t == typeof(float) => TensorDataType.Float32,
            var t when t == typeof(double) => TensorDataType.Float64,
            var t => throw new NotSupportedException($"Tensors cannot hold {t.Name} elements"),
        };
    }
}
