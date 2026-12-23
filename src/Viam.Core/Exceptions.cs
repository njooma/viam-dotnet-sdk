using System;

using Viam.Component.Camera.V1;
using Viam.Api.Resources;
using Viam.Core.Resources;

namespace Viam.Core
{
    public class ViamClientException(string? message = null) : Exception(message);
    public class ResourceException(string? message = null) : ViamClientException(message);

    public class ResourceRegistrationNotFoundException : ResourceException;

    public class ResourceCreatorRegistrationNotFoundException : ResourceException
    {
        public ResourceCreatorRegistrationNotFoundException()
        {
        }

        public ResourceCreatorRegistrationNotFoundException(SubType subType, Model model)
            : base($"No model {model} is registered for {subType}")
        {
        }
    }

    public class ResourceAlreadyRegisteredException : ResourceException
    {
        public ResourceAlreadyRegisteredException()
        {
        }

        public ResourceAlreadyRegisteredException(SubType subType)
            : base($"A client is already registered for {subType}")
        {
        }
    }

    public class ResourceNotFoundException(string name) : ViamClientException($"No resource with name {name} found");

    public class ComponentNotFoundException(ViamResourceName resourceName, string? message = null)
        : ViamClientException(message ?? $"No component with name {resourceName} found")
    {
        public ViamResourceName ResourceName { get; } = resourceName;
    }

    public class MissingDependencyException(string? dependencyName = null)
        : ViamClientException(
            $"Unable to find dependency {dependencyName ?? "null"} in dependency list. Did you forget to add to the \"Depends on\" list?");

    /// <summary>
    /// Thrown when a secure connection was requested but the server only accepts insecure connections, and
    /// downgrading was not allowed.
    /// </summary>
    /// <param name="address">The address that was dialed.</param>
    /// <param name="authenticated">Whether the connection would have sent credentials.</param>
    public class InsecureConnectionException(string address, bool authenticated = false)
        : ViamClientException($"Requested address {address} is insecure{(authenticated ? " and will not send credentials" : "")}")
    {
        /// <summary>The address that was dialed.</summary>
        public string Address { get; } = address;

        /// <summary>Whether the connection would have sent credentials.</summary>
        public bool Authenticated { get; } = authenticated;
    }

    public class ImageFormatNotSupportedException(string imageFormat)
        : ViamClientException($"Image of format {imageFormat} is not supported")
    {
        public ImageFormatNotSupportedException(MimeType mimeType) : this(mimeType.ToString())
        {
        }
    }
}