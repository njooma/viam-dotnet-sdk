using System;
using System.Collections.Generic;
using Viam.App.Data.V1;

namespace Viam.Core.App
{
    /// <summary>
    /// Builds <see cref="Filter"/>s for <see cref="DataClient"/> queries, like the Python SDK's
    /// <c>viam.utils.create_filter</c>.
    /// </summary>
    public static class DataFilter
    {
        /// <summary>
        /// Create a filter. Every argument is optional; unset arguments do not restrict the results.
        /// </summary>
        /// <param name="componentName">The name of the component that captured the data, for example "left_motor".</param>
        /// <param name="componentType">The type of the component that captured the data, for example "motor".</param>
        /// <param name="method">The method used to capture the data, for example "IsPowered".</param>
        /// <param name="robotName">The name of the machine that captured the data.</param>
        /// <param name="robotId">The ID of the machine that captured the data.</param>
        /// <param name="partName">The name of the machine part that captured the data.</param>
        /// <param name="partId">The ID of the machine part that captured the data.</param>
        /// <param name="locationIds">The locations the data belongs to.</param>
        /// <param name="organizationIds">The organizations the data belongs to.</param>
        /// <param name="mimeTypes">The MIME types of the data, for example "image/png".</param>
        /// <param name="startTime">The start of the capture interval.</param>
        /// <param name="endTime">The end of the capture interval.</param>
        /// <param name="tags">Tags attached to the data.</param>
        /// <param name="boundingBoxLabels">Bounding box labels attached to the data.</param>
        /// <param name="datasetId">The dataset the data belongs to.</param>
        public static Filter Create(string? componentName = null,
            string? componentType = null,
            string? method = null,
            string? robotName = null,
            string? robotId = null,
            string? partName = null,
            string? partId = null,
            IEnumerable<string>? locationIds = null,
            IEnumerable<string>? organizationIds = null,
            IEnumerable<string>? mimeTypes = null,
            DateTime? startTime = null,
            DateTime? endTime = null,
            IEnumerable<string>? tags = null,
            IEnumerable<string>? boundingBoxLabels = null,
            string? datasetId = null)
        {
            var filter = new Filter
            {
                ComponentName = componentName ?? "",
                ComponentType = componentType ?? "",
                Method = method ?? "",
                RobotName = robotName ?? "",
                RobotId = robotId ?? "",
                PartName = partName ?? "",
                PartId = partId ?? "",
                DatasetId = datasetId ?? "",
                TagsFilter = new TagsFilter()
            };
            if (locationIds != null) filter.LocationIds.AddRange(locationIds);
            if (organizationIds != null) filter.OrganizationIds.AddRange(organizationIds);
            if (mimeTypes != null) filter.MimeType.AddRange(mimeTypes);
            if (tags != null) filter.TagsFilter.Tags.AddRange(tags);
            if (boundingBoxLabels != null) filter.BboxLabels.AddRange(boundingBoxLabels);
            if (startTime.HasValue || endTime.HasValue)
            {
                filter.Interval = new CaptureInterval
                {
                    Start = startTime?.ToTimestamp(),
                    End = endTime?.ToTimestamp()
                };
            }

            return filter;
        }
    }
}
