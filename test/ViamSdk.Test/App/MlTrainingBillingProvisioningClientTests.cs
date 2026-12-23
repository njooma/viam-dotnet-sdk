using Google.Protobuf;
using Microsoft.Extensions.Logging.Abstractions;
using Viam.App.Mltraining.V1;
using Viam.App.V1;
using Viam.Core.App;
using Viam.Provisioning.V1;
using CloudConfig = Viam.Provisioning.V1.CloudConfig;

namespace Viam.Core.Test.App
{
    public class MlTrainingClientTests
    {
        private FakeCallInvoker _invoker = null!;
        private MlTrainingClient _client = null!;

        [SetUp]
        public void SetUp()
        {
            _invoker = new FakeCallInvoker();
            _client = new MlTrainingClient(NullLogger<MlTrainingClient>.Instance, _invoker);
        }

        [Test]
        public async Task SubmitsTrainingJobs()
        {
            _invoker.Respond(new SubmitTrainingJobResponse { Id = "job-1" })
                .Respond(new SubmitCustomTrainingJobResponse { Id = "job-2" });

            var id = await _client.SubmitTrainingJob("org-1", "ds-1", "model", "1",
                ModelType.SingleLabelClassification, ["cat", "dog"], timeout: TimeSpan.FromSeconds(5));
            var customId = await _client.SubmitCustomTrainingJob("org-1", "ds-1", "viam:script", "2024", "model", "2",
                containerId: "container-1");

            Assert.That(id, Is.EqualTo("job-1"));
            Assert.That(customId, Is.EqualTo("job-2"));
            Assert.That(_invoker.Calls[0].Options.Deadline, Is.Not.Null);
            var request = _invoker.Single<SubmitTrainingJobRequest>();
            Assert.That(request.OrganizationId, Is.EqualTo("org-1"));
            Assert.That(request.DatasetId, Is.EqualTo("ds-1"));
            Assert.That(request.ModelName, Is.EqualTo("model"));
            Assert.That(request.ModelVersion, Is.EqualTo("1"));
            Assert.That(request.ModelType, Is.EqualTo(ModelType.SingleLabelClassification));
            Assert.That(request.Tags, Is.EqualTo(new[] { "cat", "dog" }));
            var custom = _invoker.Single<SubmitCustomTrainingJobRequest>();
            Assert.That(custom.OrganizationId, Is.EqualTo("org-1"));
            Assert.That(custom.DatasetId, Is.EqualTo("ds-1"));
            Assert.That(custom.RegistryItemId, Is.EqualTo("viam:script"));
            Assert.That(custom.RegistryItemVersion, Is.EqualTo("2024"));
            Assert.That(custom.ModelName, Is.EqualTo("model"));
            Assert.That(custom.ModelVersion, Is.EqualTo("2"));
            Assert.That(custom.ContainerId, Is.EqualTo("container-1"));
        }

        [Test]
        public async Task ManagesTrainingJobs()
        {
            var job = new TrainingJobMetadata { Id = "job-1", Status = TrainingStatus.InProgress };
            _invoker.Respond(new GetTrainingJobResponse { Metadata = job })
                .Respond(new ListTrainingJobsResponse { Jobs = { job } });

            Assert.That(await _client.GetTrainingJob("job-1"), Is.EqualTo(job));
            Assert.That(await _client.ListTrainingJobs("org-1", TrainingStatus.InProgress), Is.EqualTo(new[] { job }));
            await _client.ListTrainingJobs("org-2");
            await _client.CancelTrainingJob("job-1");
            await _client.DeleteCompletedTrainingJob("job-2");

            Assert.That(_invoker.Single<GetTrainingJobRequest>().Id, Is.EqualTo("job-1"));
            var lists = _invoker.Requests.OfType<ListTrainingJobsRequest>().ToList();
            Assert.That((lists[0].OrganizationId, lists[0].Status), Is.EqualTo(("org-1", TrainingStatus.InProgress)));
            Assert.That((lists[1].OrganizationId, lists[1].Status), Is.EqualTo(("org-2", TrainingStatus.Unspecified)));
            Assert.That(_invoker.Single<CancelTrainingJobRequest>().Id, Is.EqualTo("job-1"));
            Assert.That(_invoker.Single<DeleteCompletedTrainingJobRequest>().Id, Is.EqualTo("job-2"));
        }

        [Test]
        public async Task ManagesContainers()
        {
            var container = new Container { Id = "c-1", Uri = "docker.io/x" };
            _invoker.Respond(new ListContainersResponse { Containers = { container } })
                .Respond(new GetContainerResponse { Container = container })
                .Respond(new RegisterCustomTrainingContainerResponse { Id = "c-2" });

            Assert.That(await _client.ListContainers("org-1"), Is.EqualTo(new[] { container }));
            Assert.That(await _client.GetContainer("c-1"), Is.EqualTo(container));
            Assert.That(await _client.RegisterCustomTrainingContainer("org-1", "docker.io/y", "mine"), Is.EqualTo("c-2"));
            await _client.DeleteCustomTrainingContainer("c-2");

            Assert.That(_invoker.Single<ListContainersRequest>().OrganizationId, Is.EqualTo("org-1"));
            Assert.That(_invoker.Single<GetContainerRequest>().Id, Is.EqualTo("c-1"));
            var register = _invoker.Single<RegisterCustomTrainingContainerRequest>();
            Assert.That((register.OrganizationId, register.ImageUri, register.Description),
                Is.EqualTo(("org-1", "docker.io/y", "mine")));
            Assert.That(_invoker.Single<DeleteCustomTrainingContainerRequest>().Id, Is.EqualTo("c-2"));
        }

        [Test]
        public void OrganizationScopedMethodsRequireAnOrganization()
        {
            Assert.ThrowsAsync<ArgumentException>(async () =>
                await _client.SubmitTrainingJob("", "ds", "m", "1", ModelType.Unspecified, []));
            Assert.ThrowsAsync<ArgumentException>(async () =>
                await _client.SubmitCustomTrainingJob(" ", "ds", "r", "v", "m", "1"));
            Assert.ThrowsAsync<ArgumentException>(async () => await _client.ListTrainingJobs(""));
            Assert.ThrowsAsync<ArgumentException>(async () => await _client.ListContainers(""));
            Assert.ThrowsAsync<ArgumentException>(async () =>
                await _client.RegisterCustomTrainingContainer("", "uri", "d"));
            Assert.That(_invoker.Requests, Is.Empty);
        }
    }

    public class BillingClientTests
    {
        private FakeCallInvoker _invoker = null!;
        private BillingClient _client = null!;

        [SetUp]
        public void SetUp()
        {
            _invoker = new FakeCallInvoker();
            _client = new BillingClient(NullLogger<BillingClient>.Instance, _invoker);
        }

        [Test]
        public async Task GetsUsageInvoicesAndBillingInformation()
        {
            var usage = new GetCurrentMonthUsageResponse { Subtotal = 12.5 };
            var summary = new GetInvoicesSummaryResponse { OutstandingBalance = 3 };
            var information = new GetOrgBillingInformationResponse { BillingEmail = "billing@example.com" };
            _invoker.Respond(usage).Respond(summary).Respond(information);

            Assert.That(await _client.GetCurrentMonthUsage("org-1", TimeSpan.FromSeconds(1)), Is.EqualTo(usage));
            Assert.That(await _client.GetInvoicesSummary("org-2"), Is.EqualTo(summary));
            Assert.That(await _client.GetOrgBillingInformation("org-3"), Is.EqualTo(information));

            Assert.That(_invoker.Single<GetCurrentMonthUsageRequest>().OrgId, Is.EqualTo("org-1"));
            Assert.That(_invoker.Calls[0].Options.Deadline, Is.Not.Null);
            Assert.That(_invoker.Single<GetInvoicesSummaryRequest>().OrgId, Is.EqualTo("org-2"));
            Assert.That(_invoker.Single<GetOrgBillingInformationRequest>().OrgId, Is.EqualTo("org-3"));
        }

        [Test]
        public async Task StreamsInvoicePdfs()
        {
            _invoker.RespondStream(new GetInvoicePdfResponse { Chunk = ByteString.CopyFromUtf8("%PDF") },
                    new GetInvoicePdfResponse { Chunk = ByteString.CopyFromUtf8("-1.7") })
                .RespondStream(new GetInvoicePdfResponse { Chunk = ByteString.CopyFromUtf8("stream") })
                .RespondStream(new GetInvoicePdfResponse { Chunk = ByteString.CopyFromUtf8("file") });

            var chunks = new List<byte>();
            await foreach (var chunk in _client.GetInvoicePdf("inv-1", "org-1"))
                chunks.AddRange(chunk.ToArray());
            using var stream = new MemoryStream();
            await _client.GetInvoicePdf("inv-2", "org-1", stream);
            var directory = Directory.CreateTempSubdirectory();
            try
            {
                var path = Path.Combine(directory.FullName, "invoice.pdf");
                await _client.GetInvoicePdf("inv-3", "org-1", path);
                Assert.That(await File.ReadAllTextAsync(path), Is.EqualTo("file"));
            }
            finally
            {
                directory.Delete(recursive: true);
            }

            Assert.That(System.Text.Encoding.UTF8.GetString(chunks.ToArray()), Is.EqualTo("%PDF-1.7"));
            Assert.That(System.Text.Encoding.UTF8.GetString(stream.ToArray()), Is.EqualTo("stream"));
            var requests = _invoker.Requests.Cast<GetInvoicePdfRequest>().ToList();
            Assert.That(requests.Select(r => (r.Id, r.OrgId)),
                Is.EqualTo(new[] { ("inv-1", "org-1"), ("inv-2", "org-1"), ("inv-3", "org-1") }));
        }

        [Test]
        public async Task ChargesOrganizations()
        {
            _invoker.Respond(new ChargeOrganizationResponse { InvoiceId = "inv-1" });

            var invoiceId = await _client.ChargeOrganization("org-1", 9.99, 0.7, "A charge", "org-2",
                disableConfirmationEmail: true);
            await _client.ChargeOrganization("org-1", 1, 0);

            Assert.That(invoiceId, Is.EqualTo("inv-1"));
            var requests = _invoker.Requests.Cast<ChargeOrganizationRequest>().ToList();
            Assert.That(requests[0].OrgIdToCharge, Is.EqualTo("org-1"));
            Assert.That(requests[0].Subtotal, Is.EqualTo(9.99));
            Assert.That(requests[0].Tax, Is.EqualTo(0.7));
            Assert.That(requests[0].Description, Is.EqualTo("A charge"));
            Assert.That(requests[0].OrgIdForBranding, Is.EqualTo("org-2"));
            Assert.That(requests[0].DisableConfirmationEmail, Is.True);
            Assert.That(requests[1].HasDescription, Is.False);
            Assert.That(requests[1].HasOrgIdForBranding, Is.False);
            Assert.That(requests[1].DisableConfirmationEmail, Is.False);
        }

        [Test]
        public void MethodsRequireAnOrganization()
        {
            Assert.ThrowsAsync<ArgumentException>(async () => await _client.GetCurrentMonthUsage(""));
            Assert.ThrowsAsync<ArgumentException>(async () => await _client.GetInvoicesSummary(" "));
            Assert.ThrowsAsync<ArgumentException>(async () => await _client.GetOrgBillingInformation(""));
            Assert.ThrowsAsync<ArgumentException>(async () => await _client.ChargeOrganization("", 1, 0));
            Assert.ThrowsAsync<ArgumentException>(async () =>
                await _client.GetInvoicePdf("inv-1", "", new MemoryStream()));
            Assert.That(_invoker.Requests, Is.Empty);
        }
    }

    public class ProvisioningClientTests
    {
        [Test]
        public async Task BuildsRequestsAndMapsResponses()
        {
            var invoker = new FakeCallInvoker();
            var client = new ProvisioningClient(NullLogger<ProvisioningClient>.Instance, invoker);
            var network = new NetworkInfo { Ssid = "home", Signal = 80 };
            var status = new GetSmartMachineStatusResponse { IsOnline = true, AgentVersion = "1.0" };
            invoker.Respond(new GetNetworkListResponse { Networks = { network } }).Respond(status);
            var cloud = new CloudConfig { Id = "part-1", Secret = "s", AppAddress = "https://app.viam.com" };

            Assert.That(await client.GetNetworkList(), Is.EqualTo(new[] { network }));
            Assert.That(await client.GetSmartMachineStatus(TimeSpan.FromSeconds(1)), Is.EqualTo(status));
            await client.SetNetworkCredentials("wifi", "home", "password");
            await client.SetSmartMachineCredentials(cloud);
            await client.SetSmartMachineCredentials();

            Assert.That(invoker.Single<GetNetworkListRequest>(), Is.Not.Null);
            Assert.That(invoker.Calls[1].Options.Deadline, Is.Not.Null);
            var credentials = invoker.Single<SetNetworkCredentialsRequest>();
            Assert.That((credentials.Type, credentials.Ssid, credentials.Psk), Is.EqualTo(("wifi", "home", "password")));
            var machineCredentials = invoker.Requests.OfType<SetSmartMachineCredentialsRequest>().ToList();
            Assert.That(machineCredentials[0].Cloud, Is.EqualTo(cloud));
            Assert.That(machineCredentials[1].Cloud, Is.Null);
        }
    }
}
