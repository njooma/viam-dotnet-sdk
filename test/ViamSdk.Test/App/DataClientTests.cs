using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Microsoft.Extensions.Logging.Abstractions;
using Viam.App.Data.V1;
using Viam.Core.App;
using Datasets = Viam.App.Dataset.V1;
using Pipelines = Viam.App.Datapipelines.V1;
using Sync = Viam.App.Datasync.V1;

// Some of the RPCs under test are deprecated in the API but still offered by the client.
#pragma warning disable CS0612

namespace Viam.Core.Test.App
{
    public class DataClientTests
    {
        private FakeCallInvoker _invoker = null!;
        private DataClient _client = null!;

        private static readonly DateTime Requested = new(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        private static readonly DateTime Received = new(2024, 1, 2, 3, 4, 6, DateTimeKind.Utc);

        [SetUp]
        public void SetUp()
        {
            _invoker = new FakeCallInvoker();
            _client = new DataClient(NullLogger<DataClient>.Instance, _invoker);
        }

        private static ByteString Encode(Dictionary<string, object?> document) =>
            ByteString.CopyFrom(Bson.Encode(document));

        private static Struct StructOf(string key, double value) =>
            new() { Fields = { [key] = Value.ForNumber(value) } };

        private void AssertDeadlineSet() =>
            Assert.That(_invoker.Calls.Last().Options.Deadline, Is.Not.Null.And.GreaterThan(DateTime.UtcNow));

        #region Queries

        [Test]
        public async Task TabularDataByFilterBuildsTheDataRequestAndMapsTheResponse()
        {
            var metadata = new CaptureMetadata { ComponentName = "sensor-1" };
            _invoker.Respond(new TabularDataByFilterResponse
            {
                Metadata = { new CaptureMetadata(), metadata },
                Data =
                {
                    new TabularData
                    {
                        Data = new Struct
                        {
                            Fields =
                            {
                                ["readings"] = Value.ForStruct(StructOf("temp", 21.5)),
                                ["list"] = Value.ForList(Value.ForString("a"), Value.ForBool(true))
                            }
                        },
                        MetadataIndex = 1,
                        TimeRequested = Timestamp.FromDateTime(Requested),
                        TimeReceived = Timestamp.FromDateTime(Received)
                    }
                },
                Count = 7,
                Last = "last-id"
            });

            var filter = DataFilter.Create(componentName: "sensor-1", organizationIds: ["org-1"]);
            var (data, count, last) = await _client.TabularDataByFilter(filter, limit: 50, sortOrder: Order.Descending,
                last: "previous", countOnly: true, includeInternalData: true, timeout: TimeSpan.FromSeconds(5));

            var request = _invoker.Single<TabularDataByFilterRequest>();
            Assert.That(request.DataRequest.Filter, Is.EqualTo(filter));
            Assert.That(request.DataRequest.Limit, Is.EqualTo(50));
            Assert.That(request.DataRequest.SortOrder, Is.EqualTo(Order.Descending));
            Assert.That(request.DataRequest.Last, Is.EqualTo("previous"));
            Assert.That(request.CountOnly, Is.True);
            Assert.That(request.IncludeInternalData, Is.True);
            AssertDeadlineSet();

            Assert.That(count, Is.EqualTo(7));
            Assert.That(last, Is.EqualTo("last-id"));
            var entry = data.Single();
            Assert.That(entry.Metadata, Is.EqualTo(metadata));
            Assert.That(entry.TimeRequested, Is.EqualTo(Requested));
            Assert.That(entry.TimeReceived, Is.EqualTo(Received));
            Assert.That(((Dictionary<string, object?>)entry.Data["readings"]!)["temp"], Is.EqualTo(21.5));
            Assert.That(entry.Data["list"], Is.EqualTo(new List<object?> { "a", true }));
        }

        [Test]
        public async Task TabularDataByFilterDefaultsToAnEmptyFilterAndNoPagination()
        {
            await _client.TabularDataByFilter();

            var request = _invoker.Single<TabularDataByFilterRequest>();
            Assert.That(request.DataRequest.Filter, Is.EqualTo(new Filter()));
            Assert.That(request.DataRequest.Limit, Is.Zero);
            Assert.That(request.DataRequest.SortOrder, Is.EqualTo(Order.Unspecified));
            Assert.That(request.DataRequest.Last, Is.Empty);
            Assert.That(request.CountOnly, Is.False);
            Assert.That(_invoker.Calls.Single().Options.Deadline, Is.Null);
        }

        [Test]
        public async Task BinaryDataByFilterBuildsTheDataRequestAndMapsTheResponse()
        {
            var binary = new BinaryData { Binary = ByteString.CopyFromUtf8("img") };
            _invoker.Respond(new BinaryDataByFilterResponse { Data = { binary }, Count = 3, Last = "next" });

            var (data, count, last) = await _client.BinaryDataByFilter(DataFilter.Create(tags: ["t1"]), limit: 2,
                sortOrder: Order.Ascending, last: "prev", includeBinaryData: false, countOnly: true,
                includeInternalData: true);

            var request = _invoker.Single<BinaryDataByFilterRequest>();
            Assert.That(request.DataRequest.Filter.TagsFilter.Tags, Is.EqualTo(new[] { "t1" }));
            Assert.That(request.DataRequest.Limit, Is.EqualTo(2));
            Assert.That(request.DataRequest.SortOrder, Is.EqualTo(Order.Ascending));
            Assert.That(request.DataRequest.Last, Is.EqualTo("prev"));
            Assert.That(request.IncludeBinary, Is.False);
            Assert.That(request.CountOnly, Is.True);
            Assert.That(request.IncludeInternalData, Is.True);
            Assert.That(data, Is.EqualTo(new[] { binary }));
            Assert.That(count, Is.EqualTo(3));
            Assert.That(last, Is.EqualTo("next"));
        }

        [Test]
        public async Task BinaryDataByFilterIncludesBinaryDataByDefault()
        {
            await _client.BinaryDataByFilter();

            var request = _invoker.Single<BinaryDataByFilterRequest>();
            Assert.That(request.IncludeBinary, Is.True);
            Assert.That(request.DataRequest.Filter, Is.EqualTo(new Filter()));
        }

        [Test]
        public async Task BinaryDataByIdsSendsTheIds()
        {
            var binary = new BinaryData { Metadata = new BinaryMetadata { BinaryDataId = "b1" } };
            _invoker.Respond(new BinaryDataByIDsResponse { Data = { binary } });

            var data = await _client.BinaryDataByIds(["b1", "b2"], includeBinaryData: false);

            var request = _invoker.Single<BinaryDataByIDsRequest>();
            Assert.That(request.BinaryDataIds, Is.EqualTo(new[] { "b1", "b2" }));
            Assert.That(request.IncludeBinary, Is.False);
            Assert.That(data, Is.EqualTo(new[] { binary }));
        }

        [Test]
        public async Task TabularDataBySqlDecodesTheRows()
        {
            _invoker.Respond(new TabularDataBySQLResponse
            {
                RawData =
                {
                    Encode(new() { ["temp"] = 21.5, ["when"] = Requested }),
                    Encode(new() { ["temp"] = 22 })
                }
            });

            var rows = await _client.TabularDataBySql("org-1", "SELECT * FROM readings");

            var request = _invoker.Single<TabularDataBySQLRequest>();
            Assert.That(request.OrganizationId, Is.EqualTo("org-1"));
            Assert.That(request.SqlQuery, Is.EqualTo("SELECT * FROM readings"));
            Assert.That(rows, Has.Count.EqualTo(2));
            Assert.That(rows[0]["temp"], Is.EqualTo(21.5));
            Assert.That(rows[0]["when"], Is.EqualTo(Requested));
            Assert.That(rows[1]["temp"], Is.EqualTo(22));
        }

        [Test]
        public async Task TabularDataByMqlEncodesTheQueryAndDataSource()
        {
            _invoker.Respond(new TabularDataByMQLResponse { RawData = { Encode(new() { ["n"] = 1L }) } });

            var rows = await _client.TabularDataByMql("org-1",
                [
                    new Dictionary<string, object?> { ["$match"] = new Dictionary<string, object?> { ["location_id"] = "loc" } },
                    new Dictionary<string, object?> { ["$limit"] = 5 }
                ],
                TabularDataSourceType.PipelineSink, pipelineId: "pipe-1", queryPrefixName: "saved");

            var request = _invoker.Single<TabularDataByMQLRequest>();
            Assert.That(request.OrganizationId, Is.EqualTo("org-1"));
            var stages = request.MqlBinary.Select(b => Bson.Decode(b.Span)).ToList();
            Assert.That(((Dictionary<string, object?>)stages[0]["$match"]!)["location_id"], Is.EqualTo("loc"));
            Assert.That(stages[1]["$limit"], Is.EqualTo(5));
            Assert.That(request.DataSource.Type, Is.EqualTo(TabularDataSourceType.PipelineSink));
            Assert.That(request.DataSource.PipelineId, Is.EqualTo("pipe-1"));
            Assert.That(request.QueryPrefixName, Is.EqualTo("saved"));
            Assert.That(rows.Single()["n"], Is.EqualTo(1L));
        }

        [Test]
        public async Task TabularDataByMqlLeavesOptionalFieldsUnset()
        {
            await _client.TabularDataByMql("org-1", [new Dictionary<string, object?> { ["$limit"] = 1 }]);

            var request = _invoker.Single<TabularDataByMQLRequest>();
            Assert.That(request.DataSource.Type, Is.EqualTo(TabularDataSourceType.Standard));
            Assert.That(request.DataSource.HasPipelineId, Is.False);
            Assert.That(request.HasQueryPrefixName, Is.False);
        }

        [Test]
        public async Task GetLatestTabularDataMapsThePayload()
        {
            _invoker.Respond(new GetLatestTabularDataResponse
            {
                TimeCaptured = Timestamp.FromDateTime(Requested),
                TimeSynced = Timestamp.FromDateTime(Received),
                Payload = StructOf("temp", 20)
            });

            var result = await _client.GetLatestTabularData("part-1", "sensor-1", "rdk:component:sensor", "Readings",
                new Dictionary<string, object?> { ["unit"] = "C" });

            var request = _invoker.Single<GetLatestTabularDataRequest>();
            Assert.That(request.PartId, Is.EqualTo("part-1"));
            Assert.That(request.ResourceName, Is.EqualTo("sensor-1"));
            Assert.That(request.ResourceSubtype, Is.EqualTo("rdk:component:sensor"));
            Assert.That(request.MethodName, Is.EqualTo("Readings"));
            Assert.That(request.AdditionalParameters.Fields["unit"].StringValue, Is.EqualTo("C"));
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.Value.TimeCaptured, Is.EqualTo(Requested));
            Assert.That(result.Value.TimeSynced, Is.EqualTo(Received));
            Assert.That(result.Value.Payload["temp"], Is.EqualTo(20.0));
        }

        [Test]
        public async Task GetLatestTabularDataReturnsNullWithoutData()
        {
            var result = await _client.GetLatestTabularData("part-1", "sensor-1", "rdk:component:sensor", "Readings");

            Assert.That(result, Is.Null);
            Assert.That(_invoker.Single<GetLatestTabularDataRequest>().AdditionalParameters, Is.Null);
        }

        [Test]
        public async Task ExportTabularDataCollectsTheStream()
        {
            _invoker.RespondStream(
                new ExportTabularDataResponse
                {
                    PartId = "part-1",
                    ResourceName = "sensor-1",
                    ResourceSubtype = "rdk:component:sensor",
                    MethodName = "Readings",
                    TimeCaptured = Timestamp.FromDateTime(Requested),
                    OrganizationId = "org-1",
                    LocationId = "loc-1",
                    RobotName = "robot",
                    RobotId = "robot-1",
                    PartName = "main",
                    MethodParameters = StructOf("p", 1),
                    Tags = { "t" },
                    Payload = StructOf("temp", 2)
                },
                new ExportTabularDataResponse { PartId = "part-1" });

            var points = await _client.ExportTabularData("part-1", "sensor-1", "rdk:component:sensor", "Readings",
                startTime: Requested, endTime: Received, additionalParameters: new Dictionary<string, object?> { ["x"] = 1 });

            var request = _invoker.Single<ExportTabularDataRequest>();
            Assert.That(request.PartId, Is.EqualTo("part-1"));
            Assert.That(request.ResourceSubtype, Is.EqualTo("rdk:component:sensor"));
            Assert.That(request.Interval.Start.ToDateTime(), Is.EqualTo(Requested));
            Assert.That(request.Interval.End.ToDateTime(), Is.EqualTo(Received));
            Assert.That(request.AdditionalParameters.Fields["x"].NumberValue, Is.EqualTo(1));

            Assert.That(points, Has.Count.EqualTo(2));
            var point = points[0];
            Assert.That(point.ResourceApi, Is.EqualTo("rdk:component:sensor"));
            Assert.That(point.TimeCaptured, Is.EqualTo(Requested));
            Assert.That(point.OrganizationId, Is.EqualTo("org-1"));
            Assert.That(point.LocationId, Is.EqualTo("loc-1"));
            Assert.That(point.RobotName, Is.EqualTo("robot"));
            Assert.That(point.RobotId, Is.EqualTo("robot-1"));
            Assert.That(point.PartName, Is.EqualTo("main"));
            Assert.That(point.MethodParameters["p"], Is.EqualTo(1.0));
            Assert.That(point.Tags, Is.EqualTo(new[] { "t" }));
            Assert.That(point.Payload["temp"], Is.EqualTo(2.0));
            Assert.That(points[1].Payload, Is.Empty);
        }

        [Test]
        public async Task ExportTabularDataLeavesAnOpenIntervalUnbounded()
        {
            await _client.ExportTabularData("part-1", "sensor-1", "rdk:component:sensor", "Readings");

            var request = _invoker.Single<ExportTabularDataRequest>();
            Assert.That(request.Interval.Start, Is.Null);
            Assert.That(request.Interval.End, Is.Null);
        }

        #endregion

        #region Deletion, tags and bounding boxes

        [Test]
        public async Task DeleteMethodsBuildRequestsAndReturnCounts()
        {
            _invoker.Respond(new DeleteTabularDataResponse { DeletedCount = 1 })
                .Respond(new DeleteBinaryDataByFilterResponse { DeletedCount = 2 })
                .Respond(new DeleteBinaryDataByIDsResponse { DeletedCount = 3 });
            var tabularFilter = new DeleteTabularFilter { RobotId = "robot-1" };

            Assert.That(await _client.DeleteTabularData("org-1", 30, tabularFilter), Is.EqualTo(1));
            Assert.That(await _client.DeleteBinaryDataByFilter(null), Is.EqualTo(2));
            Assert.That(await _client.DeleteBinaryDataByIds(["b1"]), Is.EqualTo(3));

            var tabular = _invoker.Single<DeleteTabularDataRequest>();
            Assert.That(tabular.OrganizationId, Is.EqualTo("org-1"));
            Assert.That(tabular.DeleteOlderThanDays, Is.EqualTo(30));
            Assert.That(tabular.Filter, Is.EqualTo(tabularFilter));
            Assert.That(_invoker.Single<DeleteBinaryDataByFilterRequest>().Filter, Is.EqualTo(new Filter()));
            Assert.That(_invoker.Single<DeleteBinaryDataByIDsRequest>().BinaryDataIds, Is.EqualTo(new[] { "b1" }));
        }

        [Test]
        public async Task TagMethodsBuildRequests()
        {
            _invoker.Respond(new RemoveTagsFromBinaryDataByIDsResponse { DeletedCount = 4 })
                .Respond(new RemoveTagsFromBinaryDataByFilterResponse { DeletedCount = 5 })
                .Respond(new TagsByFilterResponse { Tags = { "a", "b" } });
            var filter = DataFilter.Create(partId: "part-1");

            await _client.AddTagsToBinaryDataByIds(["t1"], ["b1", "b2"]);
            await _client.AddTagsToBinaryDataByFilter(["t2"], filter);
            Assert.That(await _client.RemoveTagsFromBinaryDataByIds(["t3"], ["b3"]), Is.EqualTo(4));
            Assert.That(await _client.RemoveTagsFromBinaryDataByFilter(["t4"]), Is.EqualTo(5));
            Assert.That(await _client.TagsByFilter(filter), Is.EqualTo(new[] { "a", "b" }));

            var addByIds = _invoker.Single<AddTagsToBinaryDataByIDsRequest>();
            Assert.That(addByIds.Tags, Is.EqualTo(new[] { "t1" }));
            Assert.That(addByIds.BinaryDataIds, Is.EqualTo(new[] { "b1", "b2" }));
            var addByFilter = _invoker.Single<AddTagsToBinaryDataByFilterRequest>();
            Assert.That(addByFilter.Tags, Is.EqualTo(new[] { "t2" }));
            Assert.That(addByFilter.Filter, Is.EqualTo(filter));
            var removeByIds = _invoker.Single<RemoveTagsFromBinaryDataByIDsRequest>();
            Assert.That(removeByIds.Tags, Is.EqualTo(new[] { "t3" }));
            Assert.That(removeByIds.BinaryDataIds, Is.EqualTo(new[] { "b3" }));
            var removeByFilter = _invoker.Single<RemoveTagsFromBinaryDataByFilterRequest>();
            Assert.That(removeByFilter.Tags, Is.EqualTo(new[] { "t4" }));
            Assert.That(removeByFilter.Filter, Is.EqualTo(new Filter()));
            Assert.That(_invoker.Single<TagsByFilterRequest>().Filter, Is.EqualTo(filter));
        }

        [Test]
        public async Task BoundingBoxMethodsBuildRequests()
        {
            _invoker.Respond(new AddBoundingBoxToImageByIDResponse { BboxId = "box-1" })
                .Respond(new BoundingBoxLabelsByFilterResponse { Labels = { "cat" } });

            Assert.That(await _client.AddBoundingBoxToImageById("b1", "cat", 0.1, 0.2, 0.3, 0.4, confidence: 0.9),
                Is.EqualTo("box-1"));
            await _client.UpdateBoundingBox("b1", "box-1", "dog", 0.5, 0.6, 0.7, 0.8);
            await _client.RemoveBoundingBoxFromImageById("box-1", "b1");
            Assert.That(await _client.BoundingBoxLabelsByFilter(), Is.EqualTo(new[] { "cat" }));

            var add = _invoker.Single<AddBoundingBoxToImageByIDRequest>();
            Assert.That(add.BinaryDataId, Is.EqualTo("b1"));
            Assert.That(add.Label, Is.EqualTo("cat"));
            Assert.That((add.XMinNormalized, add.YMinNormalized, add.XMaxNormalized, add.YMaxNormalized),
                Is.EqualTo((0.1, 0.2, 0.3, 0.4)));
            Assert.That(add.Confidence, Is.EqualTo(0.9));
            var update = _invoker.Single<UpdateBoundingBoxRequest>();
            Assert.That(update.BinaryDataId, Is.EqualTo("b1"));
            Assert.That(update.BboxId, Is.EqualTo("box-1"));
            Assert.That(update.Label, Is.EqualTo("dog"));
            Assert.That((update.XMinNormalized, update.YMinNormalized, update.XMaxNormalized, update.YMaxNormalized),
                Is.EqualTo((0.5, 0.6, 0.7, 0.8)));
            Assert.That(update.HasConfidence, Is.False);
            var remove = _invoker.Single<RemoveBoundingBoxFromImageByIDRequest>();
            Assert.That(remove.BboxId, Is.EqualTo("box-1"));
            Assert.That(remove.BinaryDataId, Is.EqualTo("b1"));
            Assert.That(_invoker.Single<BoundingBoxLabelsByFilterRequest>().Filter, Is.EqualTo(new Filter()));
        }

        [Test]
        public async Task AddBoundingBoxLeavesConfidenceUnsetByDefault()
        {
            await _client.AddBoundingBoxToImageById("b1", "cat", 0, 0, 1, 1);

            Assert.That(_invoker.Single<AddBoundingBoxToImageByIDRequest>().HasConfidence, Is.False);
        }

        [Test]
        public async Task DatabaseMethodsBuildRequests()
        {
            _invoker.Respond(new GetDatabaseConnectionResponse { Hostname = "db.example" });

            Assert.That(await _client.GetDatabaseConnection("org-1"), Is.EqualTo("db.example"));
            await _client.ConfigureDatabaseUser("org-2", "secret");

            Assert.That(_invoker.Single<GetDatabaseConnectionRequest>().OrganizationId, Is.EqualTo("org-1"));
            var configure = _invoker.Single<ConfigureDatabaseUserRequest>();
            Assert.That(configure.OrganizationId, Is.EqualTo("org-2"));
            Assert.That(configure.Password, Is.EqualTo("secret"));
        }

        #endregion

        #region Datasets

        [Test]
        public async Task DatasetMethodsBuildRequestsAndMapResponses()
        {
            var dataset = new Datasets.Dataset { Id = "ds-1", Name = "set" };
            var export = new Datasets.GetSequenceDatasetExportResponse { JobId = "job-1", DownloadUrl = "https://x" };
            _invoker.Respond(new Datasets.CreateDatasetResponse { Id = "ds-1" })
                .Respond(new Datasets.MergeDatasetsResponse { DatasetId = "ds-3" })
                .Respond(new Datasets.ListDatasetsByIDsResponse { Datasets = { dataset } })
                .Respond(new Datasets.ListDatasetsByOrganizationIDResponse { Datasets = { dataset } })
                .Respond(new Datasets.StartSequenceDatasetExportResponse { JobId = "job-1" })
                .Respond(export);

            Assert.That(await _client.CreateDataset("set", "org-1", Datasets.DatasetType.SequenceData),
                Is.EqualTo("ds-1"));
            Assert.That(await _client.MergeDatasets("merged", "org-1", ["ds-1", "ds-2"]), Is.EqualTo("ds-3"));
            Assert.That(await _client.ListDatasetsByIds(["ds-1"]), Is.EqualTo(new[] { dataset }));
            Assert.That(await _client.ListDatasetsByOrganizationId("org-2", Datasets.DatasetType.BinaryData),
                Is.EqualTo(new[] { dataset }));
            await _client.RenameDataset("ds-1", "renamed");
            await _client.DeleteDataset("ds-2");
            Assert.That(await _client.StartSequenceDatasetExport("ds-1"), Is.EqualTo("job-1"));
            Assert.That(await _client.GetSequenceDatasetExport("job-1"), Is.EqualTo(export));
            await _client.AddBinaryDataToDatasetByIds(["b1"], "ds-1");
            await _client.RemoveBinaryDataFromDatasetByIds(["b2"], "ds-1");

            var create = _invoker.Single<Datasets.CreateDatasetRequest>();
            Assert.That((create.Name, create.OrganizationId, create.Type),
                Is.EqualTo(("set", "org-1", Datasets.DatasetType.SequenceData)));
            Assert.That(create.HasType, Is.True);
            var merge = _invoker.Single<Datasets.MergeDatasetsRequest>();
            Assert.That((merge.Name, merge.OrganizationId), Is.EqualTo(("merged", "org-1")));
            Assert.That(merge.DatasetIds, Is.EqualTo(new[] { "ds-1", "ds-2" }));
            Assert.That(_invoker.Single<Datasets.ListDatasetsByIDsRequest>().Ids, Is.EqualTo(new[] { "ds-1" }));
            var byOrg = _invoker.Single<Datasets.ListDatasetsByOrganizationIDRequest>();
            Assert.That(byOrg.OrganizationId, Is.EqualTo("org-2"));
            Assert.That(byOrg.HasType, Is.True);
            var rename = _invoker.Single<Datasets.RenameDatasetRequest>();
            Assert.That((rename.Id, rename.Name), Is.EqualTo(("ds-1", "renamed")));
            Assert.That(_invoker.Single<Datasets.DeleteDatasetRequest>().Id, Is.EqualTo("ds-2"));
            Assert.That(_invoker.Single<Datasets.StartSequenceDatasetExportRequest>().DatasetId, Is.EqualTo("ds-1"));
            Assert.That(_invoker.Single<Datasets.GetSequenceDatasetExportRequest>().JobId, Is.EqualTo("job-1"));
            var add = _invoker.Single<AddBinaryDataToDatasetByIDsRequest>();
            Assert.That(add.BinaryDataIds, Is.EqualTo(new[] { "b1" }));
            Assert.That(add.DatasetId, Is.EqualTo("ds-1"));
            var remove = _invoker.Single<RemoveBinaryDataFromDatasetByIDsRequest>();
            Assert.That(remove.BinaryDataIds, Is.EqualTo(new[] { "b2" }));
            Assert.That(remove.DatasetId, Is.EqualTo("ds-1"));
        }

        [Test]
        public async Task DatasetTypesAreOptional()
        {
            await _client.CreateDataset("set", "org-1");
            await _client.ListDatasetsByOrganizationId("org-1");

            Assert.That(_invoker.Single<Datasets.CreateDatasetRequest>().HasType, Is.False);
            Assert.That(_invoker.Single<Datasets.ListDatasetsByOrganizationIDRequest>().HasType, Is.False);
        }

        #endregion

        #region Uploads

        [Test]
        public async Task BinaryDataCaptureUploadSendsMetadataAndData()
        {
            _invoker.Respond(new Sync.DataCaptureUploadResponse { BinaryDataId = "bin-1" });
            var parameter = Any.Pack(new StringValue { Value = "x" });

            var id = await _client.BinaryDataCaptureUpload(new byte[] { 1, 2, 3 }, "part-1", "camera", "cam",
                "GetImages", "jpg", new Dictionary<string, Any> { ["p"] = parameter }, ["t1"], ["ds-1"],
                (Requested, Received), "image/jpeg");

            Assert.That(id, Is.EqualTo("bin-1"));
            var request = _invoker.Single<Sync.DataCaptureUploadRequest>();
            var metadata = request.Metadata;
            Assert.That(metadata.PartId, Is.EqualTo("part-1"));
            Assert.That(metadata.ComponentType, Is.EqualTo("camera"));
            Assert.That(metadata.ComponentName, Is.EqualTo("cam"));
            Assert.That(metadata.MethodName, Is.EqualTo("GetImages"));
            Assert.That(metadata.Type, Is.EqualTo(Sync.DataType.BinarySensor));
            Assert.That(metadata.FileExtension, Is.EqualTo(".jpg"));
            Assert.That(metadata.MethodParameters["p"], Is.EqualTo(parameter));
            Assert.That(metadata.Tags, Is.EqualTo(new[] { "t1" }));
            Assert.That(metadata.DatasetIds, Is.EqualTo(new[] { "ds-1" }));
            Assert.That(metadata.MimeType, Is.EqualTo("image/jpeg"));
            var sensor = request.SensorContents.Single();
            Assert.That(sensor.Binary.ToByteArray(), Is.EqualTo(new byte[] { 1, 2, 3 }));
            Assert.That(sensor.Metadata.TimeRequested.ToDateTime(), Is.EqualTo(Requested));
            Assert.That(sensor.Metadata.TimeReceived.ToDateTime(), Is.EqualTo(Received));
        }

        [Test]
        public async Task BinaryDataCaptureUploadWithoutRequestTimesHasNoSensorMetadata()
        {
            await _client.BinaryDataCaptureUpload(new byte[] { 1 }, "part-1", "camera", "cam", "GetImages", ".png");

            var request = _invoker.Single<Sync.DataCaptureUploadRequest>();
            Assert.That(request.Metadata.FileExtension, Is.EqualTo(".png"));
            Assert.That(request.Metadata.MimeType, Is.Empty);
            Assert.That(request.SensorContents.Single().Metadata, Is.Null);
        }

        [Test]
        public async Task TabularDataCaptureUploadSendsOneStructPerReading()
        {
            _invoker.Respond(new Sync.DataCaptureUploadResponse { FileId = "file-1" });

            var id = await _client.TabularDataCaptureUpload(
                [
                    new Dictionary<string, object?> { ["temp"] = 21.5, ["nested"] = new Dictionary<string, object?> { ["ok"] = true } },
                    new Dictionary<string, object?> { ["temp"] = 22, ["list"] = new[] { 1, 2 } }
                ],
                "part-1", "sensor", "s1", "Readings", [(Requested, Received), (Received, Received)], tags: ["t"]);

            Assert.That(id, Is.EqualTo("file-1"));
            var request = _invoker.Single<Sync.DataCaptureUploadRequest>();
            Assert.That(request.Metadata.Type, Is.EqualTo(Sync.DataType.TabularSensor));
            Assert.That(request.Metadata.PartId, Is.EqualTo("part-1"));
            Assert.That(request.Metadata.ComponentType, Is.EqualTo("sensor"));
            Assert.That(request.Metadata.ComponentName, Is.EqualTo("s1"));
            Assert.That(request.Metadata.MethodName, Is.EqualTo("Readings"));
            Assert.That(request.Metadata.Tags, Is.EqualTo(new[] { "t" }));
            Assert.That(request.SensorContents, Has.Count.EqualTo(2));
            var first = request.SensorContents[0];
            Assert.That(first.Struct.Fields["temp"].NumberValue, Is.EqualTo(21.5));
            Assert.That(first.Struct.Fields["nested"].StructValue.Fields["ok"].BoolValue, Is.True);
            Assert.That(first.Metadata.TimeRequested.ToDateTime(), Is.EqualTo(Requested));
            var second = request.SensorContents[1];
            Assert.That(second.Struct.Fields["list"].ListValue.Values.Select(v => v.NumberValue), Is.EqualTo(new[] { 1.0, 2.0 }));
            Assert.That(second.Metadata.TimeRequested.ToDateTime(), Is.EqualTo(Received));
        }

        [Test]
        public void TabularDataCaptureUploadRequiresOneRequestTimePerReading()
        {
            Assert.ThrowsAsync<ArgumentException>(async () => await _client.TabularDataCaptureUpload(
                [new Dictionary<string, object?> { ["temp"] = 1 }], "part-1", "sensor", "s1", "Readings", []));
            Assert.That(_invoker.Requests, Is.Empty);
        }

        [Test]
        public async Task StreamingDataCaptureUploadSendsMetadataThenChunks()
        {
            _invoker.Respond(new Sync.StreamingDataCaptureUploadResponse { BinaryDataId = "bin-2" });
            var data = Enumerable.Range(0, DataClient.UploadChunkSize * 2 + 10).Select(i => (byte)i).ToArray();

            var id = await _client.StreamingDataCaptureUpload(data, "part-1", "mp4", componentType: "camera",
                componentName: "cam", methodName: "Video", dataRequestTimes: (Requested, Received), tags: ["t"],
                datasetIds: ["ds-1"], mimeType: "video/mp4", timeout: TimeSpan.FromMinutes(1));

            Assert.That(id, Is.EqualTo("bin-2"));
            AssertDeadlineSet();
            var messages = _invoker.Requests.Cast<Sync.StreamingDataCaptureUploadRequest>().ToList();
            Assert.That(messages, Has.Count.EqualTo(4));
            var metadata = messages[0].Metadata;
            Assert.That(metadata.UploadMetadata.PartId, Is.EqualTo("part-1"));
            Assert.That(metadata.UploadMetadata.FileExtension, Is.EqualTo(".mp4"));
            Assert.That(metadata.UploadMetadata.Type, Is.EqualTo(Sync.DataType.BinarySensor));
            Assert.That(metadata.UploadMetadata.ComponentType, Is.EqualTo("camera"));
            Assert.That(metadata.UploadMetadata.ComponentName, Is.EqualTo("cam"));
            Assert.That(metadata.UploadMetadata.MethodName, Is.EqualTo("Video"));
            Assert.That(metadata.UploadMetadata.Tags, Is.EqualTo(new[] { "t" }));
            Assert.That(metadata.UploadMetadata.DatasetIds, Is.EqualTo(new[] { "ds-1" }));
            Assert.That(metadata.UploadMetadata.MimeType, Is.EqualTo("video/mp4"));
            Assert.That(metadata.SensorMetadata.TimeRequested.ToDateTime(), Is.EqualTo(Requested));
            Assert.That(messages.Skip(1).Select(m => m.Data.Length),
                Is.EqualTo(new[] { DataClient.UploadChunkSize, DataClient.UploadChunkSize, 10 }));
            Assert.That(messages.Skip(1).SelectMany(m => m.Data.ToByteArray()), Is.EqualTo(data));
        }

        [Test]
        public async Task FileUploadSendsMetadataThenTheFile()
        {
            _invoker.Respond(new Sync.FileUploadResponse { BinaryDataId = "bin-3" });

            var id = await _client.FileUpload("part-1", "hello"u8.ToArray(), componentType: "camera",
                componentName: "cam", methodName: "m", fileName: "notes", fileExtension: ".txt", tags: ["t"],
                datasetIds: ["ds-1"], mimeType: "text/plain");

            Assert.That(id, Is.EqualTo("bin-3"));
            var messages = _invoker.Requests.Cast<Sync.FileUploadRequest>().ToList();
            Assert.That(messages, Has.Count.EqualTo(2));
            var metadata = messages[0].Metadata;
            Assert.That(metadata.PartId, Is.EqualTo("part-1"));
            Assert.That(metadata.Type, Is.EqualTo(Sync.DataType.File));
            Assert.That(metadata.ComponentType, Is.EqualTo("camera"));
            Assert.That(metadata.ComponentName, Is.EqualTo("cam"));
            Assert.That(metadata.MethodName, Is.EqualTo("m"));
            Assert.That(metadata.FileName, Is.EqualTo("notes"));
            Assert.That(metadata.FileExtension, Is.EqualTo(".txt"));
            Assert.That(metadata.Tags, Is.EqualTo(new[] { "t" }));
            Assert.That(metadata.DatasetIds, Is.EqualTo(new[] { "ds-1" }));
            Assert.That(metadata.MimeType, Is.EqualTo("text/plain"));
            Assert.That(messages[1].FileContents.Data.ToStringUtf8(), Is.EqualTo("hello"));
        }

        [Test]
        public async Task FileUploadOfAnEmptyFileSendsOneEmptyChunk()
        {
            await _client.FileUpload("part-1", ReadOnlyMemory<byte>.Empty);

            var messages = _invoker.Requests.Cast<Sync.FileUploadRequest>().ToList();
            Assert.That(messages, Has.Count.EqualTo(2));
            Assert.That(messages[0].Metadata.FileName, Is.Empty);
            Assert.That(messages[1].FileContents.Data.IsEmpty, Is.True);
        }

        [Test]
        public async Task FileUploadFromPathTakesTheNameAndExtensionFromThePath()
        {
            var directory = Directory.CreateTempSubdirectory();
            try
            {
                var path = Path.Combine(directory.FullName, "report.csv");
                await File.WriteAllTextAsync(path, "a,b");

                await _client.FileUploadFromPath(path, "part-1", tags: ["t"]);
                await _client.FileUploadFromPath(path, "part-1", fileName: "renamed");

                var messages = _invoker.Requests.Cast<Sync.FileUploadRequest>().ToList();
                Assert.That(messages[0].Metadata.FileName, Is.EqualTo("report"));
                Assert.That(messages[0].Metadata.FileExtension, Is.EqualTo(".csv"));
                Assert.That(messages[0].Metadata.Tags, Is.EqualTo(new[] { "t" }));
                Assert.That(messages[1].FileContents.Data.ToStringUtf8(), Is.EqualTo("a,b"));
                Assert.That(messages[2].Metadata.FileName, Is.EqualTo("renamed"));
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        #endregion

        #region Data pipelines

        [Test]
        public async Task DataPipelineMethodsBuildRequestsAndDecodeQueries()
        {
            var proto = new Pipelines.DataPipeline
            {
                Id = "pipe-1",
                OrganizationId = "org-1",
                Name = "hourly",
                MqlBinary = { Encode(new() { ["$limit"] = 1 }) },
                Schedule = "0 * * * *",
                Enabled = true,
                CreatedOn = Timestamp.FromDateTime(Requested),
                UpdatedAt = Timestamp.FromDateTime(Received),
                DataSourceType = TabularDataSourceType.HotStorage
            };
            _invoker.Respond(new Pipelines.GetDataPipelineResponse { DataPipeline = proto })
                .Respond(new Pipelines.ListDataPipelinesResponse { DataPipelines = { proto, proto } })
                .Respond(new Pipelines.CreateDataPipelineResponse { Id = "pipe-2" });

            var pipeline = await _client.GetDataPipeline("pipe-1");
            var pipelines = await _client.ListDataPipelines("org-1");
            var id = await _client.CreateDataPipeline("org-1", "daily",
                [new Dictionary<string, object?> { ["$match"] = new Dictionary<string, object?> { ["x"] = 1 } }],
                "0 0 * * *", enableBackfill: true, TabularDataSourceType.HotStorage);
            await _client.RenameDataPipeline("pipe-1", "renamed");
            await _client.DeleteDataPipeline("pipe-1");

            Assert.That(_invoker.Single<Pipelines.GetDataPipelineRequest>().Id, Is.EqualTo("pipe-1"));
            Assert.That(pipeline.Id, Is.EqualTo("pipe-1"));
            Assert.That(pipeline.OrganizationId, Is.EqualTo("org-1"));
            Assert.That(pipeline.Name, Is.EqualTo("hourly"));
            Assert.That(pipeline.Mql.Single()["$limit"], Is.EqualTo(1));
            Assert.That(pipeline.Schedule, Is.EqualTo("0 * * * *"));
            Assert.That(pipeline.Enabled, Is.True);
            Assert.That(pipeline.CreatedOn, Is.EqualTo(Requested));
            Assert.That(pipeline.UpdatedAt, Is.EqualTo(Received));
            Assert.That(pipeline.DataSourceType, Is.EqualTo(TabularDataSourceType.HotStorage));

            Assert.That(_invoker.Single<Pipelines.ListDataPipelinesRequest>().OrganizationId, Is.EqualTo("org-1"));
            Assert.That(pipelines, Has.Count.EqualTo(2));

            Assert.That(id, Is.EqualTo("pipe-2"));
            var create = _invoker.Single<Pipelines.CreateDataPipelineRequest>();
            Assert.That(create.OrganizationId, Is.EqualTo("org-1"));
            Assert.That(create.Name, Is.EqualTo("daily"));
            Assert.That(create.Schedule, Is.EqualTo("0 0 * * *"));
            Assert.That(create.EnableBackfill, Is.True);
            Assert.That(create.DataSourceType, Is.EqualTo(TabularDataSourceType.HotStorage));
            var stage = Bson.Decode(create.MqlBinary.Single().Span);
            Assert.That(((Dictionary<string, object?>)stage["$match"]!)["x"], Is.EqualTo(1));

            var rename = _invoker.Single<Pipelines.RenameDataPipelineRequest>();
            Assert.That((rename.Id, rename.Name), Is.EqualTo(("pipe-1", "renamed")));
            Assert.That(_invoker.Single<Pipelines.DeleteDataPipelineRequest>().Id, Is.EqualTo("pipe-1"));
        }

        [Test]
        public void RenameDataPipelineRequiresAnIdAndName()
        {
            Assert.ThrowsAsync<ArgumentException>(async () => await _client.RenameDataPipeline("", "name"));
            Assert.ThrowsAsync<ArgumentException>(async () => await _client.RenameDataPipeline("id", ""));
            Assert.That(_invoker.Requests, Is.Empty);
        }

        [Test]
        public async Task ListDataPipelineRunsPagesThroughTheRuns()
        {
            _invoker.Respond(new Pipelines.ListDataPipelineRunsResponse
            {
                PipelineId = "pipe-1",
                Runs =
                {
                    new Pipelines.DataPipelineRun
                    {
                        Id = "run-1",
                        Status = Pipelines.DataPipelineRunStatus.Completed,
                        StartTime = Timestamp.FromDateTime(Requested),
                        EndTime = Timestamp.FromDateTime(Received),
                        DataStartTime = Timestamp.FromDateTime(Requested),
                        DataEndTime = Timestamp.FromDateTime(Received),
                        ErrorMessage = "",
                        DataSourceType = TabularDataSourceType.Standard
                    }
                },
                NextPageToken = "page-2"
            }).Respond(new Pipelines.ListDataPipelineRunsResponse
            {
                PipelineId = "pipe-1",
                Runs = { new Pipelines.DataPipelineRun { Id = "run-2", ErrorMessage = "failed" } }
            });

            var first = await _client.ListDataPipelineRuns("pipe-1", pageSize: 1);
            var second = await first.NextPage();
            var third = await second.NextPage();

            var requests = _invoker.Requests.Cast<Pipelines.ListDataPipelineRunsRequest>().ToList();
            Assert.That(requests, Has.Count.EqualTo(2));
            Assert.That((requests[0].Id, requests[0].PageSize, requests[0].PageToken), Is.EqualTo(("pipe-1", 1u, "")));
            Assert.That((requests[1].Id, requests[1].PageSize, requests[1].PageToken),
                Is.EqualTo(("pipe-1", 1u, "page-2")));

            var run = first.Runs.Single();
            Assert.That(run.Id, Is.EqualTo("run-1"));
            Assert.That(run.Status, Is.EqualTo(Pipelines.DataPipelineRunStatus.Completed));
            Assert.That(run.StartTime, Is.EqualTo(Requested));
            Assert.That(run.EndTime, Is.EqualTo(Received));
            Assert.That(run.DataStartTime, Is.EqualTo(Requested));
            Assert.That(run.DataEndTime, Is.EqualTo(Received));
            Assert.That(first.PipelineId, Is.EqualTo("pipe-1"));
            Assert.That(first.NextPageToken, Is.EqualTo("page-2"));
            Assert.That(second.Runs.Single().ErrorMessage, Is.EqualTo("failed"));
            Assert.That(second.NextPageToken, Is.Empty);
            Assert.That(third.Runs, Is.Empty);
            Assert.That(third.PipelineId, Is.EqualTo("pipe-1"));
        }

        [Test]
        public async Task ListDataPipelineRunsDefaultsToTenPerPage()
        {
            await _client.ListDataPipelineRuns("pipe-1");

            Assert.That(_invoker.Single<Pipelines.ListDataPipelineRunsRequest>().PageSize, Is.EqualTo(10));
        }

        #endregion

        #region Indexes, signed URLs and sequences

        [Test]
        public async Task IndexMethodsBuildRequests()
        {
            var index = new Viam.App.Data.V1.Index { IndexName = "temp_1" };
            _invoker.Respond(new ListIndexesResponse { Indexes = { index } });

            await _client.CreateIndex("org-1", IndexableCollection.PipelineSink,
                new Dictionary<string, object?> { ["key"] = new Dictionary<string, object?> { ["data.temp"] = 1 } },
                pipelineName: "pipe");
            var indexes = await _client.ListIndexes("org-1", IndexableCollection.HotStore);
            await _client.DeleteIndex("org-1", IndexableCollection.PipelineSink, "temp_1", "pipe");

            var create = _invoker.Single<CreateIndexRequest>();
            Assert.That(create.OrganizationId, Is.EqualTo("org-1"));
            Assert.That(create.CollectionType, Is.EqualTo(IndexableCollection.PipelineSink));
            Assert.That(create.PipelineName, Is.EqualTo("pipe"));
            var spec = Bson.Decode(create.IndexSpec.Single().Span);
            Assert.That(((Dictionary<string, object?>)spec["key"]!)["data.temp"], Is.EqualTo(1));
            var list = _invoker.Single<ListIndexesRequest>();
            Assert.That(list.OrganizationId, Is.EqualTo("org-1"));
            Assert.That(list.CollectionType, Is.EqualTo(IndexableCollection.HotStore));
            Assert.That(list.HasPipelineName, Is.False);
            Assert.That(indexes, Is.EqualTo(new[] { index }));
            var delete = _invoker.Single<DeleteIndexRequest>();
            Assert.That((delete.OrganizationId, delete.CollectionType, delete.IndexName, delete.PipelineName),
                Is.EqualTo(("org-1", IndexableCollection.PipelineSink, "temp_1", "pipe")));
        }

        [Test]
        public async Task CreateBinaryDataSignedUrlMapsTheResponse()
        {
            _invoker.Respond(new CreateBinaryDataSignedURLResponse
            {
                SignedUrl = "https://signed",
                ExpiresAt = Timestamp.FromDateTime(Received)
            });

            var (url, expiresAt) = await _client.CreateBinaryDataSignedUrl("b1", expirationMinutes: 15);
            await _client.CreateBinaryDataSignedUrl("b2");

            var requests = _invoker.Requests.Cast<CreateBinaryDataSignedURLRequest>().ToList();
            Assert.That(requests[0].BinaryDataId, Is.EqualTo("b1"));
            Assert.That(requests[0].ExpirationMinutes, Is.EqualTo(15));
            Assert.That(requests[1].HasExpirationMinutes, Is.False);
            Assert.That(url, Is.EqualTo("https://signed"));
            Assert.That(expiresAt, Is.EqualTo(Received));
        }

        [Test]
        public async Task SequenceMethodsBuildRequestsAndMapResponses()
        {
            var sequence = new Sequence { Id = "seq-1" };
            var binary = new BinaryData { Binary = ByteString.CopyFromUtf8("x") };
            _invoker.Respond(new SequencesByDatasetIDResponse { Sequences = { sequence }, NextPageToken = "n1", Count = 9 })
                .Respond(new GetSequenceBinaryDataResponse { Data = { binary }, NextPageToken = "n2" })
                .Respond(new CreateSequenceResponse { Id = "seq-2" })
                .Respond(new GetSequenceResponse { Sequence = sequence })
                .Respond(new ListSequencesResponse { Sequences = { sequence }, NextPageToken = "n3" });
            var resource = new SequenceResourceFilter { ResourceName = "cam", MethodName = "GetImages" };

            await _client.AddSequencesToDataset("ds-1", ["seq-1"]);
            await _client.RemoveSequencesFromDataset("ds-1", ["seq-2"]);
            var (sequences, token, count) = await _client.SequencesByDatasetId("ds-1", "p1", 5, countOnly: true);
            var (data, dataToken) = await _client.GetSequenceBinaryData("seq-1", "p2", 6);
            var id = await _client.CreateSequence("part-1", [resource], Requested, Received, ["tag"]);
            var fetched = await _client.GetSequence("seq-1");
            await _client.DeleteSequence("seq-1");
            var (listed, listToken) = await _client.ListSequences("org-1", "p3", 7);

            var add = _invoker.Single<AddSequencesToDatasetRequest>();
            Assert.That(add.DatasetId, Is.EqualTo("ds-1"));
            Assert.That(add.SequenceIds, Is.EqualTo(new[] { "seq-1" }));
            var remove = _invoker.Single<RemoveSequencesFromDatasetRequest>();
            Assert.That(remove.SequenceIds, Is.EqualTo(new[] { "seq-2" }));

            var byDataset = _invoker.Single<SequencesByDatasetIDRequest>();
            Assert.That((byDataset.DatasetId, byDataset.PageToken, byDataset.PageSize, byDataset.CountOnly),
                Is.EqualTo(("ds-1", "p1", 5u, true)));
            Assert.That(sequences, Is.EqualTo(new[] { sequence }));
            Assert.That((token, count), Is.EqualTo(("n1", 9ul)));

            var binaryRequest = _invoker.Single<GetSequenceBinaryDataRequest>();
            Assert.That((binaryRequest.SequenceId, binaryRequest.PageToken, binaryRequest.PageSize),
                Is.EqualTo(("seq-1", "p2", 6u)));
            Assert.That(data, Is.EqualTo(new[] { binary }));
            Assert.That(dataToken, Is.EqualTo("n2"));

            var create = _invoker.Single<CreateSequenceRequest>();
            Assert.That(create.PartId, Is.EqualTo("part-1"));
            Assert.That(create.Resources, Is.EqualTo(new[] { resource }));
            Assert.That(create.StartTime.ToDateTime(), Is.EqualTo(Requested));
            Assert.That(create.EndTime.ToDateTime(), Is.EqualTo(Received));
            Assert.That(create.SequenceTags, Is.EqualTo(new[] { "tag" }));
            Assert.That(id, Is.EqualTo("seq-2"));

            Assert.That(_invoker.Single<GetSequenceRequest>().Id, Is.EqualTo("seq-1"));
            Assert.That(fetched, Is.EqualTo(sequence));
            Assert.That(_invoker.Single<DeleteSequenceRequest>().Id, Is.EqualTo("seq-1"));

            var list = _invoker.Single<ListSequencesRequest>();
            Assert.That((list.OrganizationId, list.PageToken, list.PageSize), Is.EqualTo(("org-1", "p3", 7u)));
            Assert.That(listed, Is.EqualTo(new[] { sequence }));
            Assert.That(listToken, Is.EqualTo("n3"));
        }

        [Test]
        public async Task SequencePaginationIsOptional()
        {
            await _client.SequencesByDatasetId("ds-1");
            await _client.GetSequenceBinaryData("seq-1");
            await _client.ListSequences("org-1");

            var byDataset = _invoker.Single<SequencesByDatasetIDRequest>();
            Assert.That((byDataset.PageToken, byDataset.PageSize, byDataset.CountOnly), Is.EqualTo(("", 0u, false)));
            var binary = _invoker.Single<GetSequenceBinaryDataRequest>();
            Assert.That((binary.PageToken, binary.PageSize), Is.EqualTo(("", 0u)));
            var list = _invoker.Single<ListSequencesRequest>();
            Assert.That((list.PageToken, list.PageSize), Is.EqualTo(("", 0u)));
        }

        [Test]
        public async Task UpdateSequenceSetsTheFieldMaskOfTheChangedFields()
        {
            var resource = new SequenceResourceFilter { ResourceName = "cam" };

            await _client.UpdateSequence("seq-1", sequenceTags: ["a"], endTime: Received);
            await _client.UpdateSequence("seq-2", resources: [resource], startTime: Requested);

            var requests = _invoker.Requests.Cast<UpdateSequenceRequest>().ToList();
            Assert.That(requests[0].Id, Is.EqualTo("seq-1"));
            Assert.That(requests[0].FieldMask.Paths, Is.EqualTo(new[] { "sequence_tags", "end_time" }));
            Assert.That(requests[0].SequenceTags, Is.EqualTo(new[] { "a" }));
            Assert.That(requests[0].EndTime.ToDateTime(), Is.EqualTo(Received));
            Assert.That(requests[0].StartTime, Is.Null);
            Assert.That(requests[1].FieldMask.Paths, Is.EqualTo(new[] { "resources", "start_time" }));
            Assert.That(requests[1].Resources, Is.EqualTo(new[] { resource }));
            Assert.That(requests[1].StartTime.ToDateTime(), Is.EqualTo(Requested));
        }

        [Test]
        public void UpdateSequenceRequiresAChange()
        {
            Assert.ThrowsAsync<ArgumentException>(async () => await _client.UpdateSequence("seq-1"));
            Assert.That(_invoker.Requests, Is.Empty);
        }

        #endregion

        [TestCase("")]
        [TestCase("  ")]
        public void OrganizationScopedMethodsRequireAnOrganization(string organizationId)
        {
            var calls = new Func<Task>[]
            {
                async () => await _client.TabularDataBySql(organizationId, "SELECT 1"),
                async () => await _client.TabularDataByMql(organizationId, []),
                async () => await _client.DeleteTabularData(organizationId, 1),
                async () => await _client.GetDatabaseConnection(organizationId),
                async () => await _client.ConfigureDatabaseUser(organizationId, "pw"),
                async () => await _client.CreateDataset("set", organizationId),
                async () => await _client.MergeDatasets("set", organizationId, []),
                async () => await _client.ListDatasetsByOrganizationId(organizationId),
                async () => await _client.ListDataPipelines(organizationId),
                async () => await _client.CreateDataPipeline(organizationId, "p", [], "* * * * *", false),
                async () => await _client.CreateIndex(organizationId, IndexableCollection.HotStore, new Dictionary<string, object?>()),
                async () => await _client.ListIndexes(organizationId, IndexableCollection.HotStore),
                async () => await _client.DeleteIndex(organizationId, IndexableCollection.HotStore, "i"),
                async () => await _client.ListSequences(organizationId)
            };

            foreach (var call in calls)
                Assert.ThrowsAsync<ArgumentException>(() => call());
            Assert.That(_invoker.Requests, Is.Empty);
        }
    }
}
