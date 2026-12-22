using Google.Protobuf;
using Grpc.Core;
using Viam.App.V1;
using Viam.Core.App;

namespace Viam.Core.Test.App
{
    public class AppClientTests
    {
        /// <summary>
        /// Records each unary request and answers it with an empty response of the expected type.
        /// </summary>
        private sealed class RecordingCallInvoker : CallInvoker
        {
            public List<IMessage> Requests { get; } = [];

            public override AsyncUnaryCall<TResponse> AsyncUnaryCall<TRequest, TResponse>(
                Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request)
            {
                Requests.Add((IMessage)request);
                var response = Activator.CreateInstance<TResponse>();
                return new AsyncUnaryCall<TResponse>(Task.FromResult(response), Task.FromResult(new Metadata()),
                    () => Status.DefaultSuccess, () => [], () => { });
            }

            public override TResponse BlockingUnaryCall<TRequest, TResponse>(Method<TRequest, TResponse> method,
                string? host, CallOptions options, TRequest request) => throw new NotSupportedException();

            public override AsyncServerStreamingCall<TResponse> AsyncServerStreamingCall<TRequest, TResponse>(
                Method<TRequest, TResponse> method, string? host, CallOptions options, TRequest request) =>
                throw new NotSupportedException();

            public override AsyncClientStreamingCall<TRequest, TResponse> AsyncClientStreamingCall<TRequest, TResponse>(
                Method<TRequest, TResponse> method, string? host, CallOptions options) => throw new NotSupportedException();

            public override AsyncDuplexStreamingCall<TRequest, TResponse> AsyncDuplexStreamingCall<TRequest, TResponse>(
                Method<TRequest, TResponse> method, string? host, CallOptions options) => throw new NotSupportedException();
        }

        private RecordingCallInvoker _invoker = null!;
        private AppClient _client = null!;

        [SetUp]
        public void SetUp()
        {
            _invoker = new RecordingCallInvoker();
            _client = new AppClient(new AppService.AppServiceClient(_invoker));
        }

        [Test]
        public async Task UsesTheGivenOrganizationWithoutListingOrganizations()
        {
            await _client.ListLocations("org-1");
            await _client.ListOrganizationMembers("org-2");
            await _client.UpdateOrganization("org-3", name: "renamed");

            Assert.That(_invoker.Requests, Has.Count.EqualTo(3));
            Assert.That(((ListLocationsRequest)_invoker.Requests[0]).OrganizationId, Is.EqualTo("org-1"));
            Assert.That(((ListOrganizationMembersRequest)_invoker.Requests[1]).OrganizationId, Is.EqualTo("org-2"));
            var update = (UpdateOrganizationRequest)_invoker.Requests[2];
            Assert.That(update.OrganizationId, Is.EqualTo("org-3"));
            Assert.That(update.Name, Is.EqualTo("renamed"));
            Assert.That(update.HasRegion, Is.False);
        }

        [Test]
        public async Task ApiKeysAreScopedToTheGivenOrganization()
        {
            await _client.CreateKey("org-1", [new ApiKeyAuthorization("owner", "robot", "robot-1")], "key");
            await _client.ListKeys("org-1");

            var create = (CreateKeyRequest)_invoker.Requests[0];
            Assert.That(create.Authorizations.Single().OrganizationId, Is.EqualTo("org-1"));
            Assert.That(((ListKeysRequest)_invoker.Requests[1]).OrgId, Is.EqualTo("org-1"));
        }

        [TestCase("")]
        [TestCase("  ")]
        public void RejectsMissingOrganization(string organizationId)
        {
            Assert.ThrowsAsync<ArgumentException>(async () => await _client.ListLocations(organizationId));
            Assert.That(_invoker.Requests, Is.Empty);
        }
    }
}
