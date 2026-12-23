using System;
using System.Threading;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Viam.Common.V1;
using Viam.Component.Camera.V1;
using Viam.Api;
using Viam.Service.Vision.V1;

namespace Viam.Core.Resources.Services.VisionService
{
    public interface IVisionService : IServiceBase
    {
        ValueTask<Struct?> DoCommand(Struct command,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the next image from a camera together with the classifications, detections, object point clouds and
        /// 3D detections the service finds in it. Each result is returned only if it is requested.
        /// </summary>
        /// <param name="cameraName">The camera to capture from.</param>
        /// <param name="returnImage">Return the camera's image.</param>
        /// <param name="returnClassifications">Return the classifications.</param>
        /// <param name="returnDetections">Return the detections.</param>
        /// <param name="returnObjectPointClouds">Return the object point clouds.</param>
        /// <param name="returnDetections3D">Return the 3D detections.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The requested results, plus any extra information the service returns.</returns>
        Task<(Image Image, Classification[] Classifications, Detection[] Detections, PointCloudObject[] Objects,
                Detection3D[] Detections3D, Struct? Extra)>
            CaptureAllFromCamera(string cameraName,
                bool returnImage,
                bool returnClassifications,
                bool returnDetections,
                bool returnObjectPointClouds,
                bool returnDetections3D = false,
                Struct? extra = null,
                TimeSpan? timeout = null,
                CancellationToken cancellationToken = default);

        Task<Classification[]> GetClassificationsFromCamera(string cameraName,
            int count,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        Task<Detection[]> GetDetectionsFromCamera(string cameraName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        Task<Classification[]> GetClassifications(ViamImage image,
            int width,
            int height,
            MimeType mimeType,
            int count,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        Task<Detection[]> GetDetections(ViamImage image,
            int width,
            int height,
            MimeType mimeType,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get the 3D detections in the next image from a camera. Each detection is a tree of transforms plus the
        /// class hypotheses for the detected object.
        /// </summary>
        /// <param name="cameraName">The camera to detect objects with.</param>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        Task<Detection3D[]> GetDetections3D(string cameraName,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        Task<PointCloudObject[]> GetObjectPointClouds(
            string cameraName,
            MimeType mimeType,
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Get which features the service supports, and the camera it uses by default, if any.
        /// </summary>
        /// <param name="extra">Extra options to pass to the service.</param>
        /// <param name="timeout">The timeout for the call, if any.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        Task<(bool ClassificationsSupported, bool DetectionsSupported, bool ObjectPointCloudsSupported,
                string? DefaultCamera, bool Detections3DSupported)> GetProperties(
            Struct? extra = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default);
    }

    public interface IVisionServiceClient : IVisionService;
}
