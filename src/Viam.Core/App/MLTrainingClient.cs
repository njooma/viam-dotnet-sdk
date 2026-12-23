using Grpc.Core;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Viam.Api;
using Viam.App.Mltraining.V1;

namespace Viam.Core.App
{
    /// <summary>
    /// A client for Viam's ML training API: submitting, monitoring and cancelling training jobs, and managing custom
    /// training containers.
    /// </summary>
    public sealed class MlTrainingClient(ILogger<MlTrainingClient> logger, MLTrainingService.MLTrainingServiceClient client)
    {
        /// <summary>Create an ML training client that makes its calls with <paramref name="callInvoker"/>.</summary>
        public MlTrainingClient(ILogger<MlTrainingClient> logger, CallInvoker callInvoker)
            : this(logger, new MLTrainingService.MLTrainingServiceClient(callInvoker))
        {
        }

        private static string RequireOrganizationId(string organizationId)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(organizationId);
            return organizationId;
        }

        /// <summary>Submit a training job.</summary>
        /// <param name="organizationId">The organization to submit the job to.</param>
        /// <param name="datasetId">The dataset to train the model on.</param>
        /// <param name="modelName">The name of the model.</param>
        /// <param name="modelVersion">The version of the model.</param>
        /// <param name="modelType">The type of the model.</param>
        /// <param name="tags">The labels to train the model on.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The ID of the training job.</returns>
        public async ValueTask<string> SubmitTrainingJob(string organizationId,
            string datasetId,
            string modelName,
            string modelVersion,
            ModelType modelType,
            IEnumerable<string> tags,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new SubmitTrainingJobRequest
            {
                OrganizationId = RequireOrganizationId(organizationId),
                DatasetId = datasetId,
                ModelName = modelName,
                ModelVersion = modelVersion,
                ModelType = modelType,
                Tags = { tags }
            };
            var response = await client.SubmitTrainingJobAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            logger.LogDebug("Submitted training job {JobId}", response.Id);
            return response.Id;
        }

        /// <summary>Submit a training job that runs a training script from the registry.</summary>
        /// <param name="organizationId">The organization to submit the job to.</param>
        /// <param name="datasetId">The dataset to train the model on.</param>
        /// <param name="registryItemId">The registry ID of the training script, for example
        /// "viam:classification-tflite".</param>
        /// <param name="registryItemVersion">The version of the training script.</param>
        /// <param name="modelName">The name of the model.</param>
        /// <param name="modelVersion">The version of the model.</param>
        /// <param name="containerId">The custom training container to run the job in; the training script's default
        /// container if empty.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The ID of the training job.</returns>
        public async ValueTask<string> SubmitCustomTrainingJob(string organizationId,
            string datasetId,
            string registryItemId,
            string registryItemVersion,
            string modelName,
            string modelVersion,
            string containerId = "",
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new SubmitCustomTrainingJobRequest
            {
                OrganizationId = RequireOrganizationId(organizationId),
                DatasetId = datasetId,
                RegistryItemId = registryItemId,
                RegistryItemVersion = registryItemVersion,
                ModelName = modelName,
                ModelVersion = modelVersion,
                ContainerId = containerId
            };
            var response = await client.SubmitCustomTrainingJobAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            logger.LogDebug("Submitted custom training job {JobId}", response.Id);
            return response.Id;
        }

        /// <summary>Get a training job.</summary>
        /// <param name="id">The training job ID.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<TrainingJobMetadata> GetTrainingJob(string id,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var response = await client.GetTrainingJobAsync(new GetTrainingJobRequest { Id = id },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Metadata;
        }

        /// <summary>List the training jobs of an organization.</summary>
        /// <param name="organizationId">The organization.</param>
        /// <param name="status">Only list jobs with this status; all jobs if null.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<IReadOnlyList<TrainingJobMetadata>> ListTrainingJobs(string organizationId,
            TrainingStatus? status = null,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new ListTrainingJobsRequest
            {
                OrganizationId = RequireOrganizationId(organizationId),
                Status = status ?? TrainingStatus.Unspecified
            };
            var response = await client.ListTrainingJobsAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Jobs.ToList();
        }

        /// <summary>Cancel a training job.</summary>
        /// <param name="id">The training job ID.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask CancelTrainingJob(string id,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            await client.CancelTrainingJobAsync(new CancelTrainingJobRequest { Id = id },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Delete a completed training job, whether it succeeded or failed.</summary>
        /// <param name="id">The training job ID.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask DeleteCompletedTrainingJob(string id,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            await client.DeleteCompletedTrainingJobAsync(new DeleteCompletedTrainingJobRequest { Id = id },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>List the training containers available to an organization.</summary>
        /// <param name="organizationId">The organization.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<IReadOnlyList<Container>> ListContainers(string organizationId,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var response = await client.ListContainersAsync(
                    new ListContainersRequest { OrganizationId = RequireOrganizationId(organizationId) },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Containers.ToList();
        }

        /// <summary>Get a training container.</summary>
        /// <param name="id">The container ID.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<Container> GetContainer(string id,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var response = await client.GetContainerAsync(new GetContainerRequest { Id = id },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Container;
        }

        /// <summary>Register a custom training container for an organization.</summary>
        /// <param name="organizationId">The organization.</param>
        /// <param name="imageUri">The Docker Hub reference of the container image.</param>
        /// <param name="description">A description of the container, used as its display name. Must not be empty.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The ID of the registered container.</returns>
        public async ValueTask<string> RegisterCustomTrainingContainer(string organizationId,
            string imageUri,
            string description,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new RegisterCustomTrainingContainerRequest
            {
                OrganizationId = RequireOrganizationId(organizationId),
                ImageUri = imageUri,
                Description = description
            };
            var response = await client.RegisterCustomTrainingContainerAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return response.Id;
        }

        /// <summary>Delete a custom training container.</summary>
        /// <param name="id">The container ID.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask DeleteCustomTrainingContainer(string id,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            await client.DeleteCustomTrainingContainerAsync(new DeleteCustomTrainingContainerRequest { Id = id },
                    deadline: timeout.ToDeadline(), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
