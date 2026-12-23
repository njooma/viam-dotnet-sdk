using System;
using System.Collections.Generic;
using System.Linq;

using Google.Protobuf.WellKnownTypes;

using Viam.Api.Resources;
using Viam.App.Packages.V1;
using Viam.Core.Resources;
using Viam.Robot.V1;

namespace Viam.Core.Clients
{
    /// <summary>
    /// The status of a machine: whether it is running, the config it is running, and the state of its resources,
    /// modules, packages and jobs.
    /// </summary>
    /// <param name="State">Whether the machine is still initializing or is running.</param>
    /// <param name="Config">The revision of the config the machine is running.</param>
    /// <param name="Resources">The status of each resource on the machine.</param>
    /// <param name="Modules">The status of each module on the machine.</param>
    /// <param name="Packages">The status of each package on the machine.</param>
    /// <param name="Jobs">The status of each job on the machine.</param>
    public sealed record MachineStatus(
        GetMachineStatusResponse.Types.State State,
        MachineConfigStatus Config,
        IReadOnlyList<MachineResourceStatus> Resources,
        IReadOnlyList<MachineModuleStatus> Modules,
        IReadOnlyList<MachinePackageStatus> Packages,
        IReadOnlyList<MachineJobStatus> Jobs)
    {
        /// <summary>
        /// Convert a <see cref="GetMachineStatusResponse"/> to a <see cref="MachineStatus"/>.
        /// </summary>
        public static MachineStatus FromProto(GetMachineStatusResponse response) =>
            new(response.State,
                MachineConfigStatus.FromProto(response.Config ?? new ConfigStatus()),
                response.Resources.Select(MachineResourceStatus.FromProto).ToArray(),
                response.Modules.Select(MachineModuleStatus.FromProto).ToArray(),
                response.Packages.Select(MachinePackageStatus.FromProto).ToArray(),
                response.JobStatuses.Select(MachineJobStatus.FromProto).ToArray());

        internal static DateTimeOffset? ToDateTimeOffset(Timestamp? timestamp) => timestamp?.ToDateTimeOffset();

        internal static string? NullIfEmpty(string value) => string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>
    /// The config a machine is running.
    /// </summary>
    /// <param name="Revision">The revision of the config.</param>
    /// <param name="LastUpdated">When the machine last applied a config.</param>
    public sealed record MachineConfigStatus(string Revision, DateTimeOffset? LastUpdated)
    {
        /// <summary>
        /// Convert a <see cref="ConfigStatus"/> to a <see cref="MachineConfigStatus"/>.
        /// </summary>
        public static MachineConfigStatus FromProto(ConfigStatus status) =>
            new(status.Revision, MachineStatus.ToDateTimeOffset(status.LastUpdated));
    }

    /// <summary>
    /// The status of a resource on a machine.
    /// </summary>
    /// <param name="Name">The resource's name.</param>
    /// <param name="State">The resource's lifecycle state.</param>
    /// <param name="LastUpdated">When the resource last changed state.</param>
    /// <param name="Revision">The revision of the config the resource was built from.</param>
    /// <param name="Error">The error the resource is in, or null when there is none.</param>
    /// <param name="CloudMetadata">The cloud metadata of the machine part the resource belongs to, if any.</param>
    /// <param name="Reachability">Whether the resource can currently be reached.</param>
    /// <param name="Remote">The remote the resource comes from, or null for a local resource.</param>
    public sealed record MachineResourceStatus(
        ViamResourceName Name,
        ResourceStatus.Types.State State,
        DateTimeOffset? LastUpdated,
        string Revision,
        string? Error,
        CloudMetadata? CloudMetadata,
        ResourceStatus.Types.Reachability Reachability,
        string? Remote)
    {
        /// <summary>
        /// Convert a <see cref="ResourceStatus"/> to a <see cref="MachineResourceStatus"/>.
        /// </summary>
        public static MachineResourceStatus FromProto(ResourceStatus status) =>
            new(new ViamResourceName(status.Name ?? new Common.V1.ResourceName()),
                status.State,
                MachineStatus.ToDateTimeOffset(status.LastUpdated),
                status.Revision,
                MachineStatus.NullIfEmpty(status.Error),
                status.CloudMetadata is { } metadata
                    ? new CloudMetadata(metadata.PrimaryOrgId, metadata.LocationId, metadata.MachineId,
                        metadata.MachinePartId)
                    : null,
                status.Reachability,
                status.HasRemote ? status.Remote : null);
    }

    /// <summary>
    /// The status of a module on a machine.
    /// </summary>
    /// <param name="ModuleName">The module's name.</param>
    /// <param name="State">The module's lifecycle state.</param>
    /// <param name="LastUpdated">When the module last changed state.</param>
    /// <param name="Error">The error the module is in, or null when there is none.</param>
    /// <param name="ConsecutiveFailures">How many times in a row the module has failed to start.</param>
    public sealed record MachineModuleStatus(
        string ModuleName,
        ModuleStatus.Types.State State,
        DateTimeOffset? LastUpdated,
        string? Error,
        uint ConsecutiveFailures)
    {
        /// <summary>
        /// Convert a <see cref="ModuleStatus"/> to a <see cref="MachineModuleStatus"/>.
        /// </summary>
        public static MachineModuleStatus FromProto(ModuleStatus status) =>
            new(status.ModuleName,
                status.State,
                MachineStatus.ToDateTimeOffset(status.LastUpdated),
                MachineStatus.NullIfEmpty(status.Error),
                status.ConsecutiveFailures);
    }

    /// <summary>
    /// The status of a package on a machine.
    /// </summary>
    /// <param name="Name">The package's name.</param>
    /// <param name="Type">The kind of package.</param>
    /// <param name="State">The package's download state.</param>
    /// <param name="Error">The error the package is in, or null when there is none.</param>
    /// <param name="LastUpdated">When the package last changed state.</param>
    /// <param name="Version">The package's version.</param>
    /// <param name="BytesDownloaded">How many bytes of the package have been downloaded.</param>
    /// <param name="TotalBytes">The package's size in bytes.</param>
    public sealed record MachinePackageStatus(
        string Name,
        PackageType Type,
        PackageStatus.Types.State State,
        string? Error,
        DateTimeOffset? LastUpdated,
        string Version,
        ulong BytesDownloaded,
        ulong TotalBytes)
    {
        /// <summary>
        /// Convert a <see cref="PackageStatus"/> to a <see cref="MachinePackageStatus"/>.
        /// </summary>
        public static MachinePackageStatus FromProto(PackageStatus status) =>
            new(status.Name,
                status.Type,
                status.State,
                MachineStatus.NullIfEmpty(status.Error),
                MachineStatus.ToDateTimeOffset(status.LastUpdated),
                status.Version,
                status.BytesDownloaded,
                status.TotalBytes);
    }

    /// <summary>
    /// The recent runs of a job on a machine.
    /// </summary>
    /// <param name="JobName">The job's name.</param>
    /// <param name="RecentSuccessfulRuns">When the job recently ran successfully.</param>
    /// <param name="RecentFailedRuns">When the job recently failed.</param>
    public sealed record MachineJobStatus(
        string JobName,
        IReadOnlyList<DateTimeOffset> RecentSuccessfulRuns,
        IReadOnlyList<DateTimeOffset> RecentFailedRuns)
    {
        /// <summary>
        /// Convert a <see cref="JobStatus"/> to a <see cref="MachineJobStatus"/>.
        /// </summary>
        public static MachineJobStatus FromProto(JobStatus status) =>
            new(status.JobName,
                status.RecentSuccessfulRuns.Select(x => x.ToDateTimeOffset()).ToArray(),
                status.RecentFailedRuns.Select(x => x.ToDateTimeOffset()).ToArray());
    }

    /// <summary>
    /// Version information about a machine.
    /// </summary>
    /// <param name="Platform">The platform the machine runs on, such as rdk.</param>
    /// <param name="Version">The version of the platform.</param>
    /// <param name="ApiVersion">The version of the Viam API the platform was built with.</param>
    public sealed record MachineVersion(string Platform, string Version, string ApiVersion)
    {
        /// <summary>
        /// Convert a <see cref="GetVersionResponse"/> to a <see cref="MachineVersion"/>.
        /// </summary>
        public static MachineVersion FromProto(GetVersionResponse response) =>
            new(response.Platform, response.Version, response.ApiVersion);
    }
}
