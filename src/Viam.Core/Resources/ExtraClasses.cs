using System;
using System.ComponentModel;
using System.Linq;
using System.Xml.Linq;

using Viam.Component.Camera.V1;

namespace Viam.Core.Resources
{
    public record CloudMetadata(
        string PrimaryOrgId,
        string LocationId,
        string MachineId,
        string MachinePartId)
    {
        public override string ToString() =>
            $"{nameof(PrimaryOrgId)}:{PrimaryOrgId}, {nameof(LocationId)}:{LocationId}, {nameof(MachineId)}:{MachineId}, {nameof(MachinePartId)}:{MachinePartId}";
    }

    public record DistortionParameters(string model, double[] parameters)
    {
        public static DistortionParameters
            FromGrpc(Viam.Component.Camera.V1.DistortionParameters distortionParameters) =>
            new(distortionParameters.Model, distortionParameters.Parameters.ToArray());

        public Viam.Component.Camera.V1.DistortionParameters ToGrpc() =>
            new() { Model = model, Parameters = { parameters } };
    }

    public record IntrinsicParameters(
        double centerXPx,
        double centerYPx,
        double focalXPx,
        double focalYPx,
        uint heightPx,
        uint widthPx)
    {
        public static IntrinsicParameters FromGrpc(Viam.Component.Camera.V1.IntrinsicParameters parameters) =>
            new(parameters.CenterXPx,
                parameters.CenterYPx,
                parameters.FocalXPx,
                parameters.FocalYPx,
                parameters.HeightPx,
                parameters.WidthPx);

        public Viam.Component.Camera.V1.IntrinsicParameters ToGrpc() => new()
        {
            CenterXPx = centerXPx,
            CenterYPx = centerYPx,
            FocalXPx = focalXPx,
            FocalYPx = focalYPx,
            HeightPx = heightPx,
            WidthPx = widthPx
        };
    }

    public record CameraProperties(
        DistortionParameters? DistortionParameters,
        IntrinsicParameters? IntrinsicParameters,
        MimeType[] MimeTypes,
        bool SupportsPcd);

    public enum MimeType
    {
        [Description("unsupported")]
        Unsupported,

        [Description("unspecified")]
        Unspecified,

        [Description("image/vnd.viam.rgba")]
        ViamRgba,

        [Description("image/vnd.viam.dep")]
        ViamRawDepth,

        [Description("image/jpeg")]
        Jpeg,

        [Description("image/png")]
        Png,

        [Description("pointcloud/pcd")]
        Pcd
    }

    public static class MimeTypeExtensions
    {
        public static string AsString(this MimeType mimeType)
        {
            return mimeType switch
            {
                MimeType.Unsupported => "Unsupported",
                MimeType.Unspecified => "Unspecified",
                MimeType.ViamRgba => "image/vnd.viam.rgba",
                MimeType.ViamRawDepth => "image/vnd.viam.dep",
                MimeType.Jpeg => "image/jpeg",
                MimeType.Png => "image/png",
                MimeType.Pcd => "pointcloud/pcd",
                _ => throw new ArgumentOutOfRangeException(nameof(mimeType), mimeType, "Unknown MimeType")
            };
        }

        public static MimeType MimeTypeFromString(string mimeType)
        {
            return mimeType switch
            {
                "Unsupported" => MimeType.Unsupported,
                "Unspecified" => MimeType.Unspecified,
                "image/vnd.viam.rgba" => MimeType.ViamRgba,
                "image/vnd.viam.dep" => MimeType.ViamRawDepth,
                "image/jpeg" => MimeType.Jpeg,
                "image/png" => MimeType.Png,
                "pointcloud/pcd" => MimeType.Pcd,
                null => throw new ArgumentNullException(nameof(mimeType)),
                _ => throw new ArgumentOutOfRangeException(nameof(mimeType), mimeType, "Unknown MimeType")
            };
        }

        public static MimeType FromGrpc(string name) =>
            name switch
            {
                "unsupported" => MimeType.Unsupported,
                "image/vnd.viam.rgba" => MimeType.ViamRgba,
                "image/vnd.viam.dep" => MimeType.ViamRawDepth,
                "image/jpeg" => MimeType.Jpeg,
                "image/png" => MimeType.Png,
                "pointcloud/pcd" => MimeType.Pcd,
                null => throw new ArgumentNullException(nameof(name)),
                _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown MimeType")
            };


        public static string ToGrpc(this MimeType mimeType) => mimeType switch
        {
            MimeType.Unsupported => "unsupported",
            MimeType.Unspecified => "unspecified",
            MimeType.ViamRgba => "image/vnd.viam.rgba",
            MimeType.ViamRawDepth => "image/vnd.viam.dep",
            MimeType.Jpeg => "image/jpeg",
            MimeType.Png => "image/png",
            MimeType.Pcd => "pointcloud/pcd",
            _ => throw new ArgumentOutOfRangeException(nameof(mimeType), mimeType, "Unknown MimeType")
        };

    }

    public record ViamImage(
        ReadOnlyMemory<byte> bytes,
        MimeType mimeType,
        int width,
        int height,
        string? sourceName = null);

    /// <summary>
    /// Various dimensions of the base
    /// </summary>
    /// <param name="TurningRadius">The turning radius of the base, in meters</param>
    /// <param name="WheelCircumference">The circumference of the wheels on the base, in meters. It is assumed all wheels have the same circumference</param>
    /// <param name="Width">The width of the base, in meters</param>
    public record BaseProperties(double TurningRadius, double WheelCircumference, double Width)
    {
        public override string ToString() =>
            $"{nameof(TurningRadius)}: {TurningRadius}, {nameof(WheelCircumference)}: {WheelCircumference}, {nameof(Width)}: {Width}";
    }

    public record EncoderProperties(bool AngleDegreesSupported, bool TicksCountSupported);
}