using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Viam.Api;
using Viam.App.Data.V1;
using Datasets = Viam.App.Dataset.V1;
using Pipelines = Viam.App.Datapipelines.V1;
using Sync = Viam.App.Datasync.V1;

// The API marks the filter-based tabular query, tag and bounding box label RPCs as deprecated, but the Python SDK
// still offers them without deprecation, so this client does too.
#pragma warning disable CS0612

namespace Viam.Core.App
{
    /// <summary>
    /// A client for Viam's data management APIs: querying, tagging, labeling and deleting captured data, datasets,
    /// data pipelines, sequences and uploading data.
    /// </summary>
    public sealed class DataClient
    {
        /// <summary>The size of each chunk sent by the streaming upload methods.</summary>
        public const int UploadChunkSize = 64 * 1024;

        /// <summary>A tabular data point returned by <see cref="TabularDataByFilter"/>.</summary>
        /// <param name="Data">The captured data.</param>
        /// <param name="Metadata">The metadata associated with the data.</param>
        /// <param name="TimeRequested">The time the data were requested.</param>
        /// <param name="TimeReceived">The time the data were received.</param>
        public sealed record TabularData(
            IReadOnlyDictionary<string, object?> Data,
            CaptureMetadata Metadata,
            DateTime TimeRequested,
            DateTime TimeReceived);

        /// <summary>A tabular data point returned by <see cref="ExportTabularData"/>.</summary>
        /// <param name="PartId">The machine part ID.</param>
        /// <param name="ResourceName">The resource name.</param>
        /// <param name="ResourceApi">The resource API, for example <c>rdk:component:sensor</c>.</param>
        /// <param name="MethodName">The method used for data capture, for example <c>Readings</c>.</param>
        /// <param name="TimeCaptured">The time the data point was captured.</param>
        /// <param name="OrganizationId">The organization ID.</param>
        /// <param name="LocationId">The location ID.</param>
        /// <param name="RobotName">The machine name.</param>
        /// <param name="RobotId">The machine ID.</param>
        /// <param name="PartName">The machine part name.</param>
        /// <param name="MethodParameters">Additional parameters of the data capture method.</param>
        /// <param name="Tags">The tags associated with the data point.</param>
        /// <param name="Payload">The captured data.</param>
        public sealed record TabularDataPoint(
            string PartId,
            string ResourceName,
            string ResourceApi,
            string MethodName,
            DateTime TimeCaptured,
            string OrganizationId,
            string LocationId,
            string RobotName,
            string RobotId,
            string PartName,
            IReadOnlyDictionary<string, object?> MethodParameters,
            IReadOnlyList<string> Tags,
            IReadOnlyDictionary<string, object?> Payload);

        /// <summary>A data pipeline.</summary>
        /// <param name="Id">The ID of the data pipeline.</param>
        /// <param name="OrganizationId">The organization ID.</param>
        /// <param name="Name">The name of the data pipeline.</param>
        /// <param name="Mql">The MQL aggregation pipeline stages the data pipeline runs.</param>
        /// <param name="Schedule">The cron schedule of the data pipeline.</param>
        /// <param name="CreatedOn">When the data pipeline was created.</param>
        /// <param name="UpdatedAt">When the data pipeline was last updated.</param>
        /// <param name="Enabled">Whether the data pipeline is enabled.</param>
        /// <param name="DataSourceType">The type of data source the data pipeline reads.</param>
        public sealed record DataPipeline(
            string Id,
            string OrganizationId,
            string Name,
            IReadOnlyList<Dictionary<string, object?>> Mql,
            string Schedule,
            DateTime CreatedOn,
            DateTime UpdatedAt,
            bool Enabled,
            TabularDataSourceType DataSourceType)
        {
            internal static DataPipeline FromProto(Pipelines.DataPipeline pipeline) =>
                new(pipeline.Id,
                    pipeline.OrganizationId,
                    pipeline.Name,
                    pipeline.MqlBinary.Select(b => Bson.Decode(b.Span)).ToList(),
                    pipeline.Schedule,
                    pipeline.CreatedOn.ToDateTimeOrEpoch(),
                    pipeline.UpdatedAt.ToDateTimeOrEpoch(),
                    pipeline.Enabled,
                    pipeline.DataSourceType);
        }

        /// <summary>A run of a data pipeline.</summary>
        /// <param name="Id">The ID of the run.</param>
        /// <param name="Status">The status of the run.</param>
        /// <param name="StartTime">When the run started.</param>
        /// <param name="EndTime">When the run ended.</param>
        /// <param name="DataStartTime">The start of the window of data the run processed.</param>
        /// <param name="DataEndTime">The end of the window of data the run processed.</param>
        /// <param name="ErrorMessage">Why the run failed. Only set if it failed.</param>
        /// <param name="DataSourceType">The data source type the run executed against.</param>
        public sealed record DataPipelineRun(
            string Id,
            Pipelines.DataPipelineRunStatus Status,
            DateTime StartTime,
            DateTime EndTime,
            DateTime DataStartTime,
            DateTime DataEndTime,
            string ErrorMessage,
            TabularDataSourceType DataSourceType)
        {
            internal static DataPipelineRun FromProto(Pipelines.DataPipelineRun run) =>
                new(run.Id,
                    run.Status,
                    run.StartTime.ToDateTimeOrEpoch(),
                    run.EndTime.ToDateTimeOrEpoch(),
                    run.DataStartTime.ToDateTimeOrEpoch(),
                    run.DataEndTime.ToDateTimeOrEpoch(),
                    run.ErrorMessage,
                    run.DataSourceType);
        }

        /// <summary>A page of data pipeline runs. Use <see cref="NextPage"/> to fetch the following page.</summary>
        public sealed class DataPipelineRunsPage
        {
            private readonly DataClient _client;

            internal DataPipelineRunsPage(DataClient client, string pipelineId, uint pageSize,
                IReadOnlyList<DataPipelineRun> runs, string nextPageToken)
            {
                _client = client;
                PipelineId = pipelineId;
                PageSize = pageSize;
                Runs = runs;
                NextPageToken = nextPageToken;
            }

            /// <summary>The ID of the pipeline these runs belong to.</summary>
            public string PipelineId { get; }

            /// <summary>The number of runs per page.</summary>
            public uint PageSize { get; }

            /// <summary>The runs in this page.</summary>
            public IReadOnlyList<DataPipelineRun> Runs { get; }

            /// <summary>The token for the next page, or empty if this is the last page.</summary>
            public string NextPageToken { get; }

            /// <summary>Fetch the next page. Returns an empty page if this is the last page.</summary>
            public ValueTask<DataPipelineRunsPage> NextPage(TimeSpan? timeout = null,
                CancellationToken cancellationToken = default) =>
                string.IsNullOrEmpty(NextPageToken)
                    ? ValueTask.FromResult(new DataPipelineRunsPage(_client, PipelineId, PageSize, [], ""))
                    : _client.ListDataPipelineRuns(PipelineId, PageSize, NextPageToken, timeout, cancellationToken);
        }

        private readonly ILogger<DataClient> _logger;
        private readonly DataService.DataServiceClient _dataClient;
        private readonly Sync.DataSyncService.DataSyncServiceClient _dataSyncClient;
        private readonly Datasets.DatasetService.DatasetServiceClient _datasetClient;
        private readonly Pipelines.DataPipelinesService.DataPipelinesServiceClient _dataPipelinesClient;

        /// <summary>Create a data client from the gRPC clients of each data service.</summary>
        public DataClient(ILogger<DataClient> logger,
            DataService.DataServiceClient dataClient,
            Sync.DataSyncService.DataSyncServiceClient dataSyncClient,
            Datasets.DatasetService.DatasetServiceClient datasetClient,
            Pipelines.DataPipelinesService.DataPipelinesServiceClient dataPipelinesClient)
        {
            _logger = logger;
            _dataClient = dataClient;
            _dataSyncClient = dataSyncClient;
            _datasetClient = datasetClient;
            _dataPipelinesClient = dataPipelinesClient;
        }

        /// <summary>Create a data client that makes its calls with <paramref name="callInvoker"/>.</summary>
        public DataClient(ILogger<DataClient> logger, CallInvoker callInvoker)
            : this(logger,
                new DataService.DataServiceClient(callInvoker),
                new Sync.DataSyncService.DataSyncServiceClient(callInvoker),
                new Datasets.DatasetService.DatasetServiceClient(callInvoker),
                new Pipelines.DataPipelinesService.DataPipelinesServiceClient(callInvoker))
        {
        }

        private static string RequireOrganizationId(string organizationId)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(organizationId);
            return organizationId;
        }

        private static DataRequest CreateDataRequest(Filter? filter, ulong? limit, Order? sortOrder, string? last)
        {
            var request = new DataRequest { Filter = filter ?? new Filter() };
            if (limit is > 0) request.Limit = limit.Value;
            if (sortOrder is { } order and not Order.Unspecified) request.SortOrder = order;
            if (!string.IsNullOrEmpty(last)) request.Last = last;
            return request;
        }

        private static IEnumerable<ByteString> EncodeMql(IEnumerable<IDictionary<string, object?>> stages) =>
            stages.Select(stage => ByteString.CopyFrom(Bson.Encode(stage)));

        private static List<Dictionary<string, object?>> DecodeRows(IEnumerable<ByteString> rows) =>
            rows.Select(row => Bson.Decode(row.Span)).ToList();

        private static string NormalizeExtension(string extension) =>
            string.IsNullOrEmpty(extension) || extension[0] == '.' ? extension : "." + extension;

        private static Sync.SensorMetadata? SensorMetadata((DateTime Requested, DateTime Received)? times) =>
            times is { } t
                ? new Sync.SensorMetadata
                {
                    TimeRequested = t.Requested.ToTimestamp(),
                    TimeReceived = t.Received.ToTimestamp()
                }
                : null;

        private static Sync.UploadMetadata CreateUploadMetadata(string partId,
            Sync.DataType type,
            string? componentType,
            string? componentName,
            string? methodName,
            IDictionary<string, Any>? methodParameters,
            IEnumerable<string>? tags,
            IEnumerable<string>? datasetIds,
            string? mimeType)
        {
            var metadata = new Sync.UploadMetadata
            {
                PartId = partId,
                Type = type,
                ComponentType = componentType ?? "",
                ComponentName = componentName ?? "",
                MethodName = methodName ?? "",
                MimeType = mimeType ?? ""
            };
            if (methodParameters != null) metadata.MethodParameters.Add(methodParameters);
            if (tags != null) metadata.Tags.AddRange(tags);
            if (datasetIds != null) metadata.DatasetIds.AddRange(datasetIds);
            return metadata;
        }

        #region Tabular and binary queries

        /// <summary>
        /// Get tabular data matching <paramref name="filter"/>, a page at a time. Pass the returned
        /// <c>Last</c> value as <paramref name="last"/> to get the next page.
        /// </summary>
        /// <param name="filter">The filter to apply; all data if null.</param>
        /// <param name="limit">The maximum number of entries to return; the server's default if null.</param>
        /// <param name="sortOrder">The order to sort the data by capture time.</param>
        /// <param name="last">The <c>Last</c> value of the previous page.</param>
        /// <param name="countOnly">Only count the matching data instead of returning it.</param>
        /// <param name="includeInternalData">Include internal data, such as data captured by Viam services.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The data, the number of entries matched, and the ID of the last entry returned.</returns>
        public async ValueTask<(IReadOnlyList<TabularData> Data, ulong Count, string Last)> TabularDataByFilter(
            Filter? filter = null,
            ulong? limit = null,
            Order? sortOrder = null,
            string? last = null,
            bool countOnly = false,
            bool includeInternalData = false,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new TabularDataByFilterRequest
            {
                DataRequest = CreateDataRequest(filter, limit, sortOrder, last),
                CountOnly = countOnly,
                IncludeInternalData = includeInternalData
            };
            var response = await _dataClient.TabularDataByFilterAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            _logger.LogDebug("Received {Count} tabular data entries", response.Data.Count);
            var data = response.Data.Select(d => new TabularData(d.Data.ToDictionary(),
                    response.Metadata[(int)d.MetadataIndex],
                    d.TimeRequested.ToDateTimeOrEpoch(),
                    d.TimeReceived.ToDateTimeOrEpoch()))
                .ToList();
            return (data, response.Count, response.Last);
        }

        /// <summary>Query tabular data with SQL.</summary>
        /// <param name="organizationId">The organization that owns the data.</param>
        /// <param name="sqlQuery">The SQL query to run.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The decoded rows.</returns>
        public async ValueTask<IReadOnlyList<Dictionary<string, object?>>> TabularDataBySql(string organizationId,
            string sqlQuery,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new TabularDataBySQLRequest
            {
                OrganizationId = RequireOrganizationId(organizationId),
                SqlQuery = sqlQuery
            };
            var response = await _dataClient.TabularDataBySQLAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return DecodeRows(response.RawData);
        }

        /// <summary>Query tabular data with MQL, a MongoDB aggregation pipeline.</summary>
        /// <param name="organizationId">The organization that owns the data.</param>
        /// <param name="query">The aggregation pipeline stages, for example
        /// <c>[new Dictionary&lt;string, object?&gt; { ["$limit"] = 5 }]</c>.</param>
        /// <param name="dataSourceType">The data source to query.</param>
        /// <param name="pipelineId">The data pipeline to query. Required for
        /// <see cref="TabularDataSourceType.PipelineSink"/>.</param>
        /// <param name="queryPrefixName">The name of a saved query to run before <paramref name="query"/>.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The decoded rows.</returns>
        public async ValueTask<IReadOnlyList<Dictionary<string, object?>>> TabularDataByMql(string organizationId,
            IEnumerable<IDictionary<string, object?>> query,
            TabularDataSourceType dataSourceType = TabularDataSourceType.Standard,
            string? pipelineId = null,
            string? queryPrefixName = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var dataSource = new TabularDataSource { Type = dataSourceType };
            if (pipelineId != null) dataSource.PipelineId = pipelineId;
            var request = new TabularDataByMQLRequest
            {
                OrganizationId = RequireOrganizationId(organizationId),
                MqlBinary = { EncodeMql(query) },
                DataSource = dataSource
            };
            if (queryPrefixName != null) request.QueryPrefixName = queryPrefixName;
            var response = await _dataClient.TabularDataByMQLAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return DecodeRows(response.RawData);
        }

        /// <summary>Get the most recent tabular data captured by a resource method.</summary>
        /// <param name="partId">The machine part that captured the data.</param>
        /// <param name="resourceName">The name of the resource that captured the data.</param>
        /// <param name="resourceApi">The resource API, for example <c>rdk:component:sensor</c>.</param>
        /// <param name="methodName">The capture method, for example <c>Readings</c>.</param>
        /// <param name="additionalParameters">Additional parameters of the capture method.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>When the data was captured and synced, and the data; or null if there is none.</returns>
        public async ValueTask<(DateTime TimeCaptured, DateTime TimeSynced, IReadOnlyDictionary<string, object?> Payload)?>
            GetLatestTabularData(string partId,
                string resourceName,
                string resourceApi,
                string methodName,
                IDictionary<string, object?>? additionalParameters = null,
                TimeSpan? timeout = null,
                CancellationToken cancellationToken = default)
        {
            var request = new GetLatestTabularDataRequest
            {
                PartId = partId,
                ResourceName = resourceName,
                ResourceSubtype = resourceApi,
                MethodName = methodName,
                AdditionalParameters = additionalParameters?.ToStruct()
            };
            var response = await _dataClient.GetLatestTabularDataAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            if (response.Payload == null || response.Payload.Fields.Count == 0)
                return null;
            return (response.TimeCaptured.ToDateTimeOrEpoch(), response.TimeSynced.ToDateTimeOrEpoch(),
                response.Payload.ToDictionary());
        }

        /// <summary>Export the tabular data captured by a resource method within a time range.</summary>
        /// <param name="partId">The machine part that captured the data.</param>
        /// <param name="resourceName">The name of the resource that captured the data.</param>
        /// <param name="resourceApi">The resource API, for example <c>rdk:component:sensor</c>.</param>
        /// <param name="methodName">The capture method, for example <c>Readings</c>.</param>
        /// <param name="startTime">The start of the time range; unbounded if null.</param>
        /// <param name="endTime">The end of the time range; unbounded if null.</param>
        /// <param name="additionalParameters">Additional parameters of the capture method.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<IReadOnlyList<TabularDataPoint>> ExportTabularData(string partId,
            string resourceName,
            string resourceApi,
            string methodName,
            DateTime? startTime = null,
            DateTime? endTime = null,
            IDictionary<string, object?>? additionalParameters = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new ExportTabularDataRequest
            {
                PartId = partId,
                ResourceName = resourceName,
                ResourceSubtype = resourceApi,
                MethodName = methodName,
                Interval = new CaptureInterval { Start = startTime?.ToTimestamp(), End = endTime?.ToTimestamp() },
                AdditionalParameters = additionalParameters?.ToStruct()
            };
            using var call = _dataClient.ExportTabularData(request, deadline: timeout.ToDeadline(),
                cancellationToken: cancellationToken);
            var points = new List<TabularDataPoint>();
            while (await call.ResponseStream.MoveNext(cancellationToken).ConfigureAwait(false))
            {
                var point = call.ResponseStream.Current;
                points.Add(new TabularDataPoint(point.PartId,
                    point.ResourceName,
                    point.ResourceSubtype,
                    point.MethodName,
                    point.TimeCaptured.ToDateTimeOrEpoch(),
                    point.OrganizationId,
                    point.LocationId,
                    point.RobotName,
                    point.RobotId,
                    point.PartName,
                    point.MethodParameters.ToDictionary(),
                    point.Tags.ToList(),
                    point.Payload.ToDictionary()));
            }

            _logger.LogDebug("Exported {Count} tabular data points", points.Count);
            return points;
        }

        /// <summary>
        /// Get binary data matching <paramref name="filter"/>, a page at a time. Pass the returned
        /// <c>Last</c> value as <paramref name="last"/> to get the next page.
        /// </summary>
        /// <param name="filter">The filter to apply; all data if null.</param>
        /// <param name="limit">The maximum number of entries to return; the server's default if null.</param>
        /// <param name="sortOrder">The order to sort the data by capture time.</param>
        /// <param name="last">The <c>Last</c> value of the previous page.</param>
        /// <param name="includeBinaryData">Include the binary data itself, not only its metadata.</param>
        /// <param name="countOnly">Only count the matching data instead of returning it.</param>
        /// <param name="includeInternalData">Include internal data, such as data captured by Viam services.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The data, the number of entries matched, and the ID of the last entry returned.</returns>
        public async ValueTask<(IReadOnlyList<BinaryData> Data, ulong Count, string Last)> BinaryDataByFilter(
            Filter? filter = null,
            ulong? limit = null,
            Order? sortOrder = null,
            string? last = null,
            bool includeBinaryData = true,
            bool countOnly = false,
            bool includeInternalData = false,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new BinaryDataByFilterRequest
            {
                DataRequest = CreateDataRequest(filter, limit, sortOrder, last),
                IncludeBinary = includeBinaryData,
                CountOnly = countOnly,
                IncludeInternalData = includeInternalData
            };
            var response = await _dataClient.BinaryDataByFilterAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            _logger.LogDebug("Received {Count} binary data entries", response.Data.Count);
            return (response.Data.ToList(), response.Count, response.Last);
        }

        /// <summary>Get binary data by ID.</summary>
        /// <param name="binaryIds">The binary data IDs.</param>
        /// <param name="includeBinaryData">Include the binary data itself, not only its metadata.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<IReadOnlyList<BinaryData>> BinaryDataByIds(IEnumerable<string> binaryIds,
            bool includeBinaryData = true,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new BinaryDataByIDsRequest { BinaryDataIds = { binaryIds }, IncludeBinary = includeBinaryData };
            var response = await _dataClient.BinaryDataByIDsAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Data.ToList();
        }

        #endregion

        #region Deletion

        /// <summary>Delete tabular data older than a number of days.</summary>
        /// <param name="organizationId">The organization that owns the data.</param>
        /// <param name="deleteOlderThanDays">Delete data captured more than this many days ago; 0 deletes all data.</param>
        /// <param name="filter">Restrict the deletion to data matching this filter.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The number of entries deleted.</returns>
        public async ValueTask<ulong> DeleteTabularData(string organizationId,
            uint deleteOlderThanDays,
            DeleteTabularFilter? filter = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new DeleteTabularDataRequest
            {
                OrganizationId = RequireOrganizationId(organizationId),
                DeleteOlderThanDays = deleteOlderThanDays,
                Filter = filter
            };
            var response = await _dataClient.DeleteTabularDataAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.DeletedCount;
        }

        /// <summary>Delete binary data matching <paramref name="filter"/>.</summary>
        /// <param name="filter">The filter to apply; all data if null.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The number of entries deleted.</returns>
        public async ValueTask<ulong> DeleteBinaryDataByFilter(Filter? filter,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new DeleteBinaryDataByFilterRequest { Filter = filter ?? new Filter() };
            var response = await _dataClient.DeleteBinaryDataByFilterAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.DeletedCount;
        }

        /// <summary>Delete binary data by ID.</summary>
        /// <param name="binaryIds">The binary data IDs.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The number of entries deleted.</returns>
        public async ValueTask<ulong> DeleteBinaryDataByIds(IEnumerable<string> binaryIds,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new DeleteBinaryDataByIDsRequest { BinaryDataIds = { binaryIds } };
            var response = await _dataClient.DeleteBinaryDataByIDsAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.DeletedCount;
        }

        #endregion

        #region Tags and bounding boxes

        /// <summary>Add tags to binary data by ID.</summary>
        /// <param name="tags">The tags to add.</param>
        /// <param name="binaryIds">The binary data IDs.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask AddTagsToBinaryDataByIds(IEnumerable<string> tags,
            IEnumerable<string> binaryIds,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new AddTagsToBinaryDataByIDsRequest { Tags = { tags }, BinaryDataIds = { binaryIds } };
            await _dataClient.AddTagsToBinaryDataByIDsAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Add tags to binary data matching <paramref name="filter"/>.</summary>
        /// <param name="tags">The tags to add.</param>
        /// <param name="filter">The filter to apply; all data if null.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask AddTagsToBinaryDataByFilter(IEnumerable<string> tags,
            Filter? filter = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new AddTagsToBinaryDataByFilterRequest { Tags = { tags }, Filter = filter ?? new Filter() };
            await _dataClient.AddTagsToBinaryDataByFilterAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Remove tags from binary data by ID.</summary>
        /// <param name="tags">The tags to remove.</param>
        /// <param name="binaryIds">The binary data IDs.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The number of tags removed.</returns>
        public async ValueTask<ulong> RemoveTagsFromBinaryDataByIds(IEnumerable<string> tags,
            IEnumerable<string> binaryIds,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new RemoveTagsFromBinaryDataByIDsRequest { Tags = { tags }, BinaryDataIds = { binaryIds } };
            var response = await _dataClient.RemoveTagsFromBinaryDataByIDsAsync(request,
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.DeletedCount;
        }

        /// <summary>Remove tags from binary data matching <paramref name="filter"/>.</summary>
        /// <param name="tags">The tags to remove.</param>
        /// <param name="filter">The filter to apply; all data if null.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The number of tags removed.</returns>
        public async ValueTask<ulong> RemoveTagsFromBinaryDataByFilter(IEnumerable<string> tags,
            Filter? filter = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new RemoveTagsFromBinaryDataByFilterRequest { Tags = { tags }, Filter = filter ?? new Filter() };
            var response = await _dataClient.RemoveTagsFromBinaryDataByFilterAsync(request,
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.DeletedCount;
        }

        /// <summary>Get the tags of the data matching <paramref name="filter"/>.</summary>
        /// <param name="filter">The filter to apply; all data if null.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<IReadOnlyList<string>> TagsByFilter(Filter? filter = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var response = await _dataClient.TagsByFilterAsync(new TagsByFilterRequest { Filter = filter ?? new Filter() },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Tags.ToList();
        }

        /// <summary>Add a bounding box to an image.</summary>
        /// <param name="binaryId">The binary data ID of the image.</param>
        /// <param name="label">The label of the bounding box.</param>
        /// <param name="xMinNormalized">The left edge, between 0 and 1.</param>
        /// <param name="yMinNormalized">The top edge, between 0 and 1.</param>
        /// <param name="xMaxNormalized">The right edge, between 0 and 1.</param>
        /// <param name="yMaxNormalized">The bottom edge, between 0 and 1.</param>
        /// <param name="confidence">The confidence of the annotation, between 0 and 1.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The ID of the new bounding box.</returns>
        public async ValueTask<string> AddBoundingBoxToImageById(string binaryId,
            string label,
            double xMinNormalized,
            double yMinNormalized,
            double xMaxNormalized,
            double yMaxNormalized,
            double? confidence = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new AddBoundingBoxToImageByIDRequest
            {
                BinaryDataId = binaryId,
                Label = label,
                XMinNormalized = xMinNormalized,
                YMinNormalized = yMinNormalized,
                XMaxNormalized = xMaxNormalized,
                YMaxNormalized = yMaxNormalized
            };
            if (confidence.HasValue) request.Confidence = confidence.Value;
            var response = await _dataClient.AddBoundingBoxToImageByIDAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.BboxId;
        }

        /// <summary>Update a bounding box on an image.</summary>
        /// <param name="binaryId">The binary data ID of the image.</param>
        /// <param name="boundingBoxId">The ID of the bounding box.</param>
        /// <param name="label">The label of the bounding box.</param>
        /// <param name="xMinNormalized">The left edge, between 0 and 1.</param>
        /// <param name="yMinNormalized">The top edge, between 0 and 1.</param>
        /// <param name="xMaxNormalized">The right edge, between 0 and 1.</param>
        /// <param name="yMaxNormalized">The bottom edge, between 0 and 1.</param>
        /// <param name="confidence">The confidence of the annotation, between 0 and 1.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask UpdateBoundingBox(string binaryId,
            string boundingBoxId,
            string label,
            double xMinNormalized,
            double yMinNormalized,
            double xMaxNormalized,
            double yMaxNormalized,
            double? confidence = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new UpdateBoundingBoxRequest
            {
                BinaryDataId = binaryId,
                BboxId = boundingBoxId,
                Label = label,
                XMinNormalized = xMinNormalized,
                YMinNormalized = yMinNormalized,
                XMaxNormalized = xMaxNormalized,
                YMaxNormalized = yMaxNormalized
            };
            if (confidence.HasValue) request.Confidence = confidence.Value;
            await _dataClient.UpdateBoundingBoxAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Remove a bounding box from an image.</summary>
        /// <param name="boundingBoxId">The ID of the bounding box.</param>
        /// <param name="binaryId">The binary data ID of the image.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask RemoveBoundingBoxFromImageById(string boundingBoxId,
            string binaryId,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new RemoveBoundingBoxFromImageByIDRequest { BboxId = boundingBoxId, BinaryDataId = binaryId };
            await _dataClient.RemoveBoundingBoxFromImageByIDAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Get the bounding box labels of the data matching <paramref name="filter"/>.</summary>
        /// <param name="filter">The filter to apply; all data if null.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<IReadOnlyList<string>> BoundingBoxLabelsByFilter(Filter? filter = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var response = await _dataClient.BoundingBoxLabelsByFilterAsync(
                    new BoundingBoxLabelsByFilterRequest { Filter = filter ?? new Filter() },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Labels.ToList();
        }

        #endregion

        #region Database access

        /// <summary>Get the hostname of the organization's MongoDB Atlas Data Federation instance.</summary>
        /// <param name="organizationId">The organization.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<string> GetDatabaseConnection(string organizationId,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var response = await _dataClient.GetDatabaseConnectionAsync(
                    new GetDatabaseConnectionRequest { OrganizationId = RequireOrganizationId(organizationId) },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Hostname;
        }

        /// <summary>Configure the database user for the organization's MongoDB Atlas Data Federation instance.</summary>
        /// <param name="organizationId">The organization.</param>
        /// <param name="password">The password of the database user.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask ConfigureDatabaseUser(string organizationId,
            string password,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            await _dataClient.ConfigureDatabaseUserAsync(
                    new ConfigureDatabaseUserRequest
                    {
                        OrganizationId = RequireOrganizationId(organizationId),
                        Password = password
                    },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        #endregion

        #region Datasets

        /// <summary>Create a dataset.</summary>
        /// <param name="name">The name of the dataset.</param>
        /// <param name="organizationId">The organization that owns the dataset.</param>
        /// <param name="type">The type of the dataset; the server's default if null.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The ID of the new dataset.</returns>
        public async ValueTask<string> CreateDataset(string name,
            string organizationId,
            Datasets.DatasetType? type = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new Datasets.CreateDatasetRequest
            {
                Name = name,
                OrganizationId = RequireOrganizationId(organizationId)
            };
            if (type.HasValue) request.Type = type.Value;
            var response = await _datasetClient.CreateDatasetAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Id;
        }

        /// <summary>Merge datasets into a new dataset.</summary>
        /// <param name="name">The name of the new dataset.</param>
        /// <param name="organizationId">The organization that owns the datasets.</param>
        /// <param name="datasetIds">The datasets to merge.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The ID of the new dataset.</returns>
        public async ValueTask<string> MergeDatasets(string name,
            string organizationId,
            IEnumerable<string> datasetIds,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new Datasets.MergeDatasetsRequest
            {
                Name = name,
                OrganizationId = RequireOrganizationId(organizationId),
                DatasetIds = { datasetIds }
            };
            var response = await _datasetClient.MergeDatasetsAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.DatasetId;
        }

        /// <summary>Get datasets by ID.</summary>
        /// <param name="ids">The dataset IDs.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<IReadOnlyList<Datasets.Dataset>> ListDatasetsByIds(IEnumerable<string> ids,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var response = await _datasetClient.ListDatasetsByIDsAsync(new Datasets.ListDatasetsByIDsRequest { Ids = { ids } },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Datasets.ToList();
        }

        /// <summary>Get the datasets of an organization.</summary>
        /// <param name="organizationId">The organization.</param>
        /// <param name="type">Only list datasets of this type; all datasets if null.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<IReadOnlyList<Datasets.Dataset>> ListDatasetsByOrganizationId(string organizationId,
            Datasets.DatasetType? type = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new Datasets.ListDatasetsByOrganizationIDRequest
            {
                OrganizationId = RequireOrganizationId(organizationId)
            };
            if (type.HasValue) request.Type = type.Value;
            var response = await _datasetClient.ListDatasetsByOrganizationIDAsync(request,
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Datasets.ToList();
        }

        /// <summary>Rename a dataset.</summary>
        /// <param name="id">The dataset ID.</param>
        /// <param name="name">The new name.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask RenameDataset(string id,
            string name,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            await _datasetClient.RenameDatasetAsync(new Datasets.RenameDatasetRequest { Id = id, Name = name },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Delete a dataset.</summary>
        /// <param name="id">The dataset ID.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask DeleteDataset(string id,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            await _datasetClient.DeleteDatasetAsync(new Datasets.DeleteDatasetRequest { Id = id },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Start exporting a sequence dataset.</summary>
        /// <param name="datasetId">The dataset ID.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The ID of the export job; poll it with <see cref="GetSequenceDatasetExport"/>.</returns>
        public async ValueTask<string> StartSequenceDatasetExport(string datasetId,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var response = await _datasetClient.StartSequenceDatasetExportAsync(
                    new Datasets.StartSequenceDatasetExportRequest { DatasetId = datasetId },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.JobId;
        }

        /// <summary>Get the status of a sequence dataset export job.</summary>
        /// <param name="jobId">The ID of the export job.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<Datasets.GetSequenceDatasetExportResponse> GetSequenceDatasetExport(string jobId,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            return await _datasetClient.GetSequenceDatasetExportAsync(
                    new Datasets.GetSequenceDatasetExportRequest { JobId = jobId },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Add binary data to a dataset.</summary>
        /// <param name="binaryIds">The binary data IDs.</param>
        /// <param name="datasetId">The dataset ID.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask AddBinaryDataToDatasetByIds(IEnumerable<string> binaryIds,
            string datasetId,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            await _dataClient.AddBinaryDataToDatasetByIDsAsync(
                    new AddBinaryDataToDatasetByIDsRequest { BinaryDataIds = { binaryIds }, DatasetId = datasetId },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Remove binary data from a dataset.</summary>
        /// <param name="binaryIds">The binary data IDs.</param>
        /// <param name="datasetId">The dataset ID.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask RemoveBinaryDataFromDatasetByIds(IEnumerable<string> binaryIds,
            string datasetId,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            await _dataClient.RemoveBinaryDataFromDatasetByIDsAsync(
                    new RemoveBinaryDataFromDatasetByIDsRequest { BinaryDataIds = { binaryIds }, DatasetId = datasetId },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        #endregion

        #region Uploads

        /// <summary>Upload binary sensor data, such as an image captured by a camera.</summary>
        /// <param name="binaryData">The data.</param>
        /// <param name="partId">The machine part the data belongs to.</param>
        /// <param name="componentType">The type of the component that captured the data, for example "camera".</param>
        /// <param name="componentName">The name of the component that captured the data.</param>
        /// <param name="methodName">The method used to capture the data, for example "GetImages".</param>
        /// <param name="fileExtension">The file extension of the data, for example ".jpg".</param>
        /// <param name="methodParameters">The parameters of the capture method.</param>
        /// <param name="tags">Tags to attach to the data.</param>
        /// <param name="datasetIds">Datasets to add the data to.</param>
        /// <param name="dataRequestTimes">When the data was requested and received.</param>
        /// <param name="mimeType">The MIME type of the data, for example "image/jpeg".</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The binary data ID of the uploaded data.</returns>
        public async ValueTask<string> BinaryDataCaptureUpload(ReadOnlyMemory<byte> binaryData,
            string partId,
            string componentType,
            string componentName,
            string methodName,
            string fileExtension,
            IDictionary<string, Any>? methodParameters = null,
            IEnumerable<string>? tags = null,
            IEnumerable<string>? datasetIds = null,
            (DateTime Requested, DateTime Received)? dataRequestTimes = null,
            string? mimeType = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var metadata = CreateUploadMetadata(partId, Sync.DataType.BinarySensor, componentType, componentName,
                methodName, methodParameters, tags, datasetIds, mimeType);
            metadata.FileExtension = NormalizeExtension(fileExtension);
            var sensorData = new Sync.SensorData
            {
                Metadata = SensorMetadata(dataRequestTimes),
                Binary = ByteString.CopyFrom(binaryData.Span)
            };
            var response = await DataCaptureUpload(metadata, [sensorData], timeout, cancellationToken)
                .ConfigureAwait(false);
            return response.BinaryDataId;
        }

        /// <summary>Upload tabular sensor data, such as sensor readings.</summary>
        /// <param name="tabularData">The data points.</param>
        /// <param name="partId">The machine part the data belongs to.</param>
        /// <param name="componentType">The type of the component that captured the data, for example "sensor".</param>
        /// <param name="componentName">The name of the component that captured the data.</param>
        /// <param name="methodName">The method used to capture the data, for example "Readings".</param>
        /// <param name="dataRequestTimes">When each data point was requested and received. Must have one entry per
        /// data point.</param>
        /// <param name="methodParameters">The parameters of the capture method.</param>
        /// <param name="tags">Tags to attach to the data.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The file ID of the uploaded data.</returns>
        /// <exception cref="ArgumentException">The numbers of data points and request times differ.</exception>
        public async ValueTask<string> TabularDataCaptureUpload(
            IReadOnlyList<IDictionary<string, object?>> tabularData,
            string partId,
            string componentType,
            string componentName,
            string methodName,
            IReadOnlyList<(DateTime Requested, DateTime Received)> dataRequestTimes,
            IDictionary<string, Any>? methodParameters = null,
            IEnumerable<string>? tags = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            if (dataRequestTimes.Count != tabularData.Count)
                throw new ArgumentException("dataRequestTimes and tabularData must have the same length",
                    nameof(dataRequestTimes));

            var sensorContents = tabularData.Select((data, i) => new Sync.SensorData
            {
                Metadata = SensorMetadata(dataRequestTimes[i]),
                Struct = data.ToStruct()
            }).ToList();
            var metadata = CreateUploadMetadata(partId, Sync.DataType.TabularSensor, componentType, componentName,
                methodName, methodParameters, tags, null, null);
            var response = await DataCaptureUpload(metadata, sensorContents, timeout, cancellationToken)
                .ConfigureAwait(false);
            return response.FileId;
        }

        private async ValueTask<Sync.DataCaptureUploadResponse> DataCaptureUpload(Sync.UploadMetadata metadata,
            IEnumerable<Sync.SensorData> sensorContents, TimeSpan? timeout, CancellationToken cancellationToken)
        {
            var request = new Sync.DataCaptureUploadRequest { Metadata = metadata, SensorContents = { sensorContents } };
            _logger.LogDebug("Uploading {Count} {Type} data points for part {PartId}", request.SensorContents.Count,
                metadata.Type, metadata.PartId);
            return await _dataSyncClient.DataCaptureUploadAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>
        /// Upload binary sensor data over a stream, in chunks of <see cref="UploadChunkSize"/> bytes. Use this
        /// rather than <see cref="BinaryDataCaptureUpload"/> for large data.
        /// </summary>
        /// <param name="data">The data.</param>
        /// <param name="partId">The machine part the data belongs to.</param>
        /// <param name="fileExtension">The file extension of the data, for example ".mp4".</param>
        /// <param name="componentType">The type of the component that captured the data.</param>
        /// <param name="componentName">The name of the component that captured the data.</param>
        /// <param name="methodName">The method used to capture the data.</param>
        /// <param name="methodParameters">The parameters of the capture method.</param>
        /// <param name="dataRequestTimes">When the data was requested and received.</param>
        /// <param name="tags">Tags to attach to the data.</param>
        /// <param name="datasetIds">Datasets to add the data to.</param>
        /// <param name="mimeType">The MIME type of the data.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The binary data ID of the uploaded data.</returns>
        public async ValueTask<string> StreamingDataCaptureUpload(ReadOnlyMemory<byte> data,
            string partId,
            string fileExtension,
            string? componentType = null,
            string? componentName = null,
            string? methodName = null,
            IDictionary<string, Any>? methodParameters = null,
            (DateTime Requested, DateTime Received)? dataRequestTimes = null,
            IEnumerable<string>? tags = null,
            IEnumerable<string>? datasetIds = null,
            string? mimeType = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var uploadMetadata = CreateUploadMetadata(partId, Sync.DataType.BinarySensor, componentType, componentName,
                methodName, methodParameters, tags, datasetIds, mimeType);
            uploadMetadata.FileExtension = NormalizeExtension(fileExtension);
            var metadata = new Sync.StreamingDataCaptureUploadRequest
            {
                Metadata = new Sync.DataCaptureUploadMetadata
                {
                    UploadMetadata = uploadMetadata,
                    SensorMetadata = SensorMetadata(dataRequestTimes) ?? new Sync.SensorMetadata()
                }
            };
            var call = _dataSyncClient.StreamingDataCaptureUpload(deadline: timeout.ToDeadline(),
                cancellationToken: cancellationToken);
            var response = await UploadInChunks(call, metadata, data,
                    chunk => new Sync.StreamingDataCaptureUploadRequest { Data = chunk }, cancellationToken)
                .ConfigureAwait(false);
            return response.BinaryDataId;
        }

        /// <summary>Upload a file, in chunks of <see cref="UploadChunkSize"/> bytes.</summary>
        /// <param name="partId">The machine part the file belongs to.</param>
        /// <param name="data">The contents of the file.</param>
        /// <param name="componentType">The type of the component associated with the file.</param>
        /// <param name="componentName">The name of the component associated with the file.</param>
        /// <param name="methodName">The method associated with the file.</param>
        /// <param name="fileName">The name of the file.</param>
        /// <param name="methodParameters">The parameters of the method.</param>
        /// <param name="fileExtension">The file extension, for example ".txt".</param>
        /// <param name="tags">Tags to attach to the file.</param>
        /// <param name="datasetIds">Datasets to add the file to.</param>
        /// <param name="mimeType">The MIME type of the file.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The binary data ID of the uploaded file.</returns>
        public async ValueTask<string> FileUpload(string partId,
            ReadOnlyMemory<byte> data,
            string? componentType = null,
            string? componentName = null,
            string? methodName = null,
            string? fileName = null,
            IDictionary<string, Any>? methodParameters = null,
            string? fileExtension = null,
            IEnumerable<string>? tags = null,
            IEnumerable<string>? datasetIds = null,
            string? mimeType = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var metadata = CreateUploadMetadata(partId, Sync.DataType.File, componentType, componentName, methodName,
                methodParameters, tags, datasetIds, mimeType);
            metadata.FileName = fileName ?? "";
            metadata.FileExtension = fileExtension ?? "";
            var call = _dataSyncClient.FileUpload(deadline: timeout.ToDeadline(), cancellationToken: cancellationToken);
            var response = await UploadInChunks(call, new Sync.FileUploadRequest { Metadata = metadata }, data,
                    chunk => new Sync.FileUploadRequest { FileContents = new Sync.FileData { Data = chunk } },
                    cancellationToken)
                .ConfigureAwait(false);
            return response.BinaryDataId;
        }

        /// <summary>
        /// Upload a file from disk. The file name and extension default to those of <paramref name="filePath"/>.
        /// </summary>
        /// <param name="filePath">The path of the file to upload.</param>
        /// <param name="partId">The machine part the file belongs to.</param>
        /// <param name="componentType">The type of the component associated with the file.</param>
        /// <param name="componentName">The name of the component associated with the file.</param>
        /// <param name="methodName">The method associated with the file.</param>
        /// <param name="methodParameters">The parameters of the method.</param>
        /// <param name="tags">Tags to attach to the file.</param>
        /// <param name="datasetIds">Datasets to add the file to.</param>
        /// <param name="mimeType">The MIME type of the file.</param>
        /// <param name="fileName">The name to upload the file with, without its extension.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The binary data ID of the uploaded file.</returns>
        public async ValueTask<string> FileUploadFromPath(string filePath,
            string partId,
            string? componentType = null,
            string? componentName = null,
            string? methodName = null,
            IDictionary<string, Any>? methodParameters = null,
            IEnumerable<string>? tags = null,
            IEnumerable<string>? datasetIds = null,
            string? mimeType = null,
            string? fileName = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var data = await File.ReadAllBytesAsync(filePath, cancellationToken).ConfigureAwait(false);
            return await FileUpload(partId, data, componentType, componentName, methodName,
                    fileName ?? Path.GetFileNameWithoutExtension(filePath), methodParameters,
                    Path.GetExtension(filePath), tags, datasetIds, mimeType, timeout, cancellationToken)
                .ConfigureAwait(false);
        }

        private async ValueTask<TResponse> UploadInChunks<TRequest, TResponse>(
            AsyncClientStreamingCall<TRequest, TResponse> call,
            TRequest metadata,
            ReadOnlyMemory<byte> data,
            Func<ByteString, TRequest> createChunk,
            CancellationToken cancellationToken)
        {
            using (call)
            {
                await call.RequestStream.WriteAsync(metadata, cancellationToken).ConfigureAwait(false);
                var offset = 0;
                do
                {
                    var length = Math.Min(UploadChunkSize, data.Length - offset);
                    _logger.LogTrace("Uploading chunk {Start}..{End} of {Length}", offset, offset + length, data.Length);
                    await call.RequestStream
                        .WriteAsync(createChunk(ByteString.CopyFrom(data.Span.Slice(offset, length))), cancellationToken)
                        .ConfigureAwait(false);
                    offset += length;
                } while (offset < data.Length);

                await call.RequestStream.CompleteAsync().ConfigureAwait(false);
                var response = await call.ResponseAsync.ConfigureAwait(false);
                _logger.LogDebug("Uploaded {Length} bytes", data.Length);
                return response;
            }
        }

        #endregion

        #region Data pipelines

        /// <summary>Get a data pipeline.</summary>
        /// <param name="id">The data pipeline ID.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<DataPipeline> GetDataPipeline(string id,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var response = await _dataPipelinesClient.GetDataPipelineAsync(new Pipelines.GetDataPipelineRequest { Id = id },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return DataPipeline.FromProto(response.DataPipeline);
        }

        /// <summary>List the data pipelines of an organization.</summary>
        /// <param name="organizationId">The organization.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<IReadOnlyList<DataPipeline>> ListDataPipelines(string organizationId,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var response = await _dataPipelinesClient.ListDataPipelinesAsync(
                    new Pipelines.ListDataPipelinesRequest { OrganizationId = RequireOrganizationId(organizationId) },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.DataPipelines.Select(DataPipeline.FromProto).ToList();
        }

        /// <summary>Create a data pipeline, which runs an MQL query on a schedule.</summary>
        /// <param name="organizationId">The organization that owns the pipeline.</param>
        /// <param name="name">The name of the pipeline.</param>
        /// <param name="mql">The MQL aggregation pipeline stages to run.</param>
        /// <param name="schedule">The cron schedule to run the pipeline on.</param>
        /// <param name="enableBackfill">Whether to run the pipeline over data captured before it was created.</param>
        /// <param name="dataSourceType">The type of data source the pipeline reads.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The ID of the new pipeline.</returns>
        public async ValueTask<string> CreateDataPipeline(string organizationId,
            string name,
            IEnumerable<IDictionary<string, object?>> mql,
            string schedule,
            bool enableBackfill,
            TabularDataSourceType dataSourceType = TabularDataSourceType.Standard,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new Pipelines.CreateDataPipelineRequest
            {
                OrganizationId = RequireOrganizationId(organizationId),
                Name = name,
                MqlBinary = { EncodeMql(mql) },
                Schedule = schedule,
                EnableBackfill = enableBackfill,
                DataSourceType = dataSourceType
            };
            var response = await _dataPipelinesClient.CreateDataPipelineAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Id;
        }

        /// <summary>Rename a data pipeline.</summary>
        /// <param name="id">The data pipeline ID.</param>
        /// <param name="name">The new name.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask RenameDataPipeline(string id,
            string name,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrEmpty(id);
            ArgumentException.ThrowIfNullOrEmpty(name);
            await _dataPipelinesClient.RenameDataPipelineAsync(new Pipelines.RenameDataPipelineRequest { Id = id, Name = name },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Delete a data pipeline.</summary>
        /// <param name="id">The data pipeline ID.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask DeleteDataPipeline(string id,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            await _dataPipelinesClient.DeleteDataPipelineAsync(new Pipelines.DeleteDataPipelineRequest { Id = id },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>List the runs of a data pipeline, a page at a time.</summary>
        /// <param name="id">The data pipeline ID.</param>
        /// <param name="pageSize">The number of runs per page.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The first page of runs; call <see cref="DataPipelineRunsPage.NextPage"/> for more.</returns>
        public ValueTask<DataPipelineRunsPage> ListDataPipelineRuns(string id,
            uint pageSize = 10,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default) =>
            ListDataPipelineRuns(id, pageSize, "", timeout, cancellationToken);

        private async ValueTask<DataPipelineRunsPage> ListDataPipelineRuns(string id, uint pageSize, string pageToken,
            TimeSpan? timeout, CancellationToken cancellationToken)
        {
            var request = new Pipelines.ListDataPipelineRunsRequest { Id = id, PageSize = pageSize, PageToken = pageToken };
            var response = await _dataPipelinesClient.ListDataPipelineRunsAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return new DataPipelineRunsPage(this, response.PipelineId, pageSize,
                response.Runs.Select(DataPipelineRun.FromProto).ToList(), response.NextPageToken);
        }

        #endregion

        #region Indexes

        /// <summary>Create an index on a data collection.</summary>
        /// <param name="organizationId">The organization that owns the collection.</param>
        /// <param name="collectionType">The type of collection to index.</param>
        /// <param name="indexSpec">The MongoDB index specification, for example
        /// <c>new Dictionary&lt;string, object?&gt; { ["key"] = new Dictionary&lt;string, object?&gt; { ["data.temp"] = 1 } }</c>.</param>
        /// <param name="pipelineName">The data pipeline whose sink to index. Required for
        /// <see cref="IndexableCollection.PipelineSink"/>.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask CreateIndex(string organizationId,
            IndexableCollection collectionType,
            IDictionary<string, object?> indexSpec,
            string? pipelineName = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new CreateIndexRequest
            {
                OrganizationId = RequireOrganizationId(organizationId),
                CollectionType = collectionType,
                IndexSpec = { ByteString.CopyFrom(Bson.Encode(indexSpec)) }
            };
            if (pipelineName != null) request.PipelineName = pipelineName;
            await _dataClient.CreateIndexAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>List the indexes on a data collection.</summary>
        /// <param name="organizationId">The organization that owns the collection.</param>
        /// <param name="collectionType">The type of collection.</param>
        /// <param name="pipelineName">The data pipeline whose sink to list indexes of.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<IReadOnlyList<Viam.App.Data.V1.Index>> ListIndexes(string organizationId,
            IndexableCollection collectionType,
            string? pipelineName = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new ListIndexesRequest
            {
                OrganizationId = RequireOrganizationId(organizationId),
                CollectionType = collectionType
            };
            if (pipelineName != null) request.PipelineName = pipelineName;
            var response = await _dataClient.ListIndexesAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Indexes.ToList();
        }

        /// <summary>Delete an index from a data collection.</summary>
        /// <param name="organizationId">The organization that owns the collection.</param>
        /// <param name="collectionType">The type of collection.</param>
        /// <param name="indexName">The name of the index.</param>
        /// <param name="pipelineName">The data pipeline whose sink the index is on.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask DeleteIndex(string organizationId,
            IndexableCollection collectionType,
            string indexName,
            string? pipelineName = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new DeleteIndexRequest
            {
                OrganizationId = RequireOrganizationId(organizationId),
                CollectionType = collectionType,
                IndexName = indexName
            };
            if (pipelineName != null) request.PipelineName = pipelineName;
            await _dataClient.DeleteIndexAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        #endregion

        /// <summary>Create a signed URL to download binary data.</summary>
        /// <param name="binaryDataId">The binary data ID.</param>
        /// <param name="expirationMinutes">How long the URL is valid for; the server's default if null.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The URL and when it expires.</returns>
        public async ValueTask<(string SignedUrl, DateTime ExpiresAt)> CreateBinaryDataSignedUrl(string binaryDataId,
            uint? expirationMinutes = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new CreateBinaryDataSignedURLRequest { BinaryDataId = binaryDataId };
            if (expirationMinutes.HasValue) request.ExpirationMinutes = expirationMinutes.Value;
            var response = await _dataClient.CreateBinaryDataSignedURLAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return (response.SignedUrl, response.ExpiresAt.ToDateTimeOrEpoch());
        }

        #region Sequences

        /// <summary>Add sequences to a dataset.</summary>
        /// <param name="datasetId">The dataset ID.</param>
        /// <param name="sequenceIds">The sequence IDs.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask AddSequencesToDataset(string datasetId,
            IEnumerable<string> sequenceIds,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            await _dataClient.AddSequencesToDatasetAsync(
                    new AddSequencesToDatasetRequest { DatasetId = datasetId, SequenceIds = { sequenceIds } },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Remove sequences from a dataset.</summary>
        /// <param name="datasetId">The dataset ID.</param>
        /// <param name="sequenceIds">The sequence IDs.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask RemoveSequencesFromDataset(string datasetId,
            IEnumerable<string> sequenceIds,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            await _dataClient.RemoveSequencesFromDatasetAsync(
                    new RemoveSequencesFromDatasetRequest { DatasetId = datasetId, SequenceIds = { sequenceIds } },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>List the sequences in a dataset, a page at a time.</summary>
        /// <param name="datasetId">The dataset ID.</param>
        /// <param name="pageToken">The <c>NextPageToken</c> of the previous page.</param>
        /// <param name="pageSize">The number of sequences per page; the server's default if null.</param>
        /// <param name="countOnly">Only count the sequences instead of returning them.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The sequences, the token of the next page (empty if this is the last page), and the count.</returns>
        public async ValueTask<(IReadOnlyList<Sequence> Sequences, string NextPageToken, ulong Count)>
            SequencesByDatasetId(string datasetId,
                string? pageToken = null,
                uint? pageSize = null,
                bool? countOnly = null,
                TimeSpan? timeout = null,
                CancellationToken cancellationToken = default)
        {
            var request = new SequencesByDatasetIDRequest { DatasetId = datasetId };
            if (pageToken != null) request.PageToken = pageToken;
            if (pageSize.HasValue) request.PageSize = pageSize.Value;
            if (countOnly.HasValue) request.CountOnly = countOnly.Value;
            var response = await _dataClient.SequencesByDatasetIDAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return (response.Sequences.ToList(), response.NextPageToken, response.Count);
        }

        /// <summary>Get the binary data in a sequence, a page at a time.</summary>
        /// <param name="sequenceId">The sequence ID.</param>
        /// <param name="pageToken">The <c>NextPageToken</c> of the previous page.</param>
        /// <param name="pageSize">The number of entries per page; the server's default if null.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The data and the token of the next page (empty if this is the last page).</returns>
        public async ValueTask<(IReadOnlyList<BinaryData> Data, string NextPageToken)> GetSequenceBinaryData(
            string sequenceId,
            string? pageToken = null,
            uint? pageSize = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new GetSequenceBinaryDataRequest { SequenceId = sequenceId };
            if (pageToken != null) request.PageToken = pageToken;
            if (pageSize.HasValue) request.PageSize = pageSize.Value;
            var response = await _dataClient.GetSequenceBinaryDataAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return (response.Data.ToList(), response.NextPageToken);
        }

        /// <summary>Create a sequence: the data captured by some resources of a machine part in a time range.</summary>
        /// <param name="partId">The machine part.</param>
        /// <param name="resources">The resources and methods whose data to include.</param>
        /// <param name="startTime">The start of the time range.</param>
        /// <param name="endTime">The end of the time range.</param>
        /// <param name="sequenceTags">Tags to attach to the sequence.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The ID of the new sequence.</returns>
        public async ValueTask<string> CreateSequence(string partId,
            IEnumerable<SequenceResourceFilter> resources,
            DateTime startTime,
            DateTime endTime,
            IEnumerable<string>? sequenceTags = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new CreateSequenceRequest
            {
                PartId = partId,
                Resources = { resources },
                StartTime = startTime.ToTimestamp(),
                EndTime = endTime.ToTimestamp()
            };
            if (sequenceTags != null) request.SequenceTags.AddRange(sequenceTags);
            var response = await _dataClient.CreateSequenceAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Id;
        }

        /// <summary>Get a sequence.</summary>
        /// <param name="id">The sequence ID.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<Sequence> GetSequence(string id,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var response = await _dataClient.GetSequenceAsync(new GetSequenceRequest { Id = id },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Sequence;
        }

        /// <summary>Update a sequence. Only the arguments that are not null are changed.</summary>
        /// <param name="id">The sequence ID.</param>
        /// <param name="resources">The new resources.</param>
        /// <param name="sequenceTags">The new tags.</param>
        /// <param name="startTime">The new start time.</param>
        /// <param name="endTime">The new end time.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <exception cref="ArgumentException">Nothing would be changed.</exception>
        public async ValueTask UpdateSequence(string id,
            IEnumerable<SequenceResourceFilter>? resources = null,
            IEnumerable<string>? sequenceTags = null,
            DateTime? startTime = null,
            DateTime? endTime = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new UpdateSequenceRequest { Id = id, FieldMask = new FieldMask() };
            if (resources != null)
            {
                request.Resources.AddRange(resources);
                request.FieldMask.Paths.Add("resources");
            }

            if (sequenceTags != null)
            {
                request.SequenceTags.AddRange(sequenceTags);
                request.FieldMask.Paths.Add("sequence_tags");
            }

            if (startTime.HasValue)
            {
                request.StartTime = startTime.Value.ToTimestamp();
                request.FieldMask.Paths.Add("start_time");
            }

            if (endTime.HasValue)
            {
                request.EndTime = endTime.Value.ToTimestamp();
                request.FieldMask.Paths.Add("end_time");
            }

            if (request.FieldMask.Paths.Count == 0)
                throw new ArgumentException(
                    "UpdateSequence requires at least one of resources, sequenceTags, startTime or endTime");

            await _dataClient.UpdateSequenceAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Delete a sequence.</summary>
        /// <param name="id">The sequence ID.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask DeleteSequence(string id,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            await _dataClient.DeleteSequenceAsync(new DeleteSequenceRequest { Id = id },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>List the sequences of an organization, a page at a time.</summary>
        /// <param name="organizationId">The organization.</param>
        /// <param name="pageToken">The <c>NextPageToken</c> of the previous page.</param>
        /// <param name="pageSize">The number of sequences per page; the server's default if null.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The sequences and the token of the next page (empty if this is the last page).</returns>
        public async ValueTask<(IReadOnlyList<Sequence> Sequences, string NextPageToken)> ListSequences(
            string organizationId,
            string? pageToken = null,
            uint? pageSize = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new ListSequencesRequest { OrganizationId = RequireOrganizationId(organizationId) };
            if (pageToken != null) request.PageToken = pageToken;
            if (pageSize.HasValue) request.PageSize = pageSize.Value;
            var response = await _dataClient.ListSequencesAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return (response.Sequences.ToList(), response.NextPageToken);
        }

        #endregion
    }
}
