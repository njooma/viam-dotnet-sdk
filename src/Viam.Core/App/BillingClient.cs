using Grpc.Core;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Viam.Api;
using Viam.App.V1;

namespace Viam.Core.App
{
    /// <summary>
    /// A client for Viam's billing API: usage, invoices, billing information and charges.
    /// </summary>
    public sealed class BillingClient(ILogger<BillingClient> logger, BillingService.BillingServiceClient client)
    {
        /// <summary>Create a billing client that makes its calls with <paramref name="callInvoker"/>.</summary>
        public BillingClient(ILogger<BillingClient> logger, CallInvoker callInvoker)
            : this(logger, new BillingService.BillingServiceClient(callInvoker))
        {
        }

        private static string RequireOrganizationId(string organizationId, string paramName)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(organizationId, paramName);
            return organizationId;
        }

        /// <summary>Get the usage costs of an organization for the current month.</summary>
        /// <param name="organizationId">The organization.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<GetCurrentMonthUsageResponse> GetCurrentMonthUsage(string organizationId,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            return await client.GetCurrentMonthUsageAsync(
                    new GetCurrentMonthUsageRequest { OrgId = RequireOrganizationId(organizationId, nameof(organizationId)) },
                    deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Stream the PDF of an invoice, a chunk at a time.</summary>
        /// <param name="invoiceId">The invoice ID.</param>
        /// <param name="organizationId">The organization the invoice belongs to.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async IAsyncEnumerable<ReadOnlyMemory<byte>> GetInvoicePdf(string invoiceId,
            string organizationId,
            TimeSpan? timeout = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            using var call = client.GetInvoicePdf(
                new GetInvoicePdfRequest
                {
                    Id = invoiceId,
                    OrgId = RequireOrganizationId(organizationId, nameof(organizationId))
                },
                deadline: timeout.ToDeadline(),
                cancellationToken: cancellationToken);

            while (await call.ResponseStream.MoveNext(cancellationToken).ConfigureAwait(false))
            {
                yield return call.ResponseStream.Current.Chunk.Memory;
            }
        }

        /// <summary>Write the PDF of an invoice to <paramref name="destination"/>.</summary>
        /// <param name="invoiceId">The invoice ID.</param>
        /// <param name="organizationId">The organization the invoice belongs to.</param>
        /// <param name="destination">The stream to write the PDF to.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask GetInvoicePdf(string invoiceId,
            string organizationId,
            Stream destination,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            long length = 0;
            await foreach (var chunk in GetInvoicePdf(invoiceId, organizationId, timeout, cancellationToken)
                               .ConfigureAwait(false))
            {
                await destination.WriteAsync(chunk, cancellationToken).ConfigureAwait(false);
                length += chunk.Length;
            }

            logger.LogDebug("Downloaded invoice {InvoiceId} ({Length} bytes)", invoiceId, length);
        }

        /// <summary>Save the PDF of an invoice to the file at <paramref name="destinationPath"/>.</summary>
        /// <param name="invoiceId">The invoice ID.</param>
        /// <param name="organizationId">The organization the invoice belongs to.</param>
        /// <param name="destinationPath">The path of the file to write; it is created or overwritten.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask GetInvoicePdf(string invoiceId,
            string organizationId,
            string destinationPath,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            await using var file = File.Create(destinationPath);
            await GetInvoicePdf(invoiceId, organizationId, file, timeout, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>Get the outstanding balance and invoice summaries of an organization.</summary>
        /// <param name="organizationId">The organization.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<GetInvoicesSummaryResponse> GetInvoicesSummary(string organizationId,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            return await client.GetInvoicesSummaryAsync(
                    new GetInvoicesSummaryRequest { OrgId = RequireOrganizationId(organizationId, nameof(organizationId)) },
                    deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>Get the billing information (payment method, billing tier, ...) of an organization.</summary>
        /// <param name="organizationId">The organization.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        public async ValueTask<GetOrgBillingInformationResponse> GetOrgBillingInformation(string organizationId,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            return await client.GetOrgBillingInformationAsync(
                    new GetOrgBillingInformationRequest { OrgId = RequireOrganizationId(organizationId, nameof(organizationId)) },
                    deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }

        /// <summary>
        /// Charge an organization immediately. The caller must be an owner of the organization being charged. Poll
        /// the returned invoice with <see cref="GetInvoicesSummary"/>: its status is "payment_processing" while the
        /// payment is processed, then "paid" or "outstanding".
        /// </summary>
        /// <param name="organizationIdToCharge">The organization to charge.</param>
        /// <param name="subtotal">The subtotal in dollars.</param>
        /// <param name="tax">The tax in dollars, added to the subtotal.</param>
        /// <param name="description">A description of the charge shown on the invoice, at most 1000 characters.</param>
        /// <param name="organizationIdForBranding">The organization whose branding to use on the invoice and
        /// confirmation email.</param>
        /// <param name="disableConfirmationEmail">Do not send a confirmation email.</param>
        /// <param name="timeout">The timeout for the call.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>The ID of the invoice.</returns>
        public async ValueTask<string> ChargeOrganization(string organizationIdToCharge,
            double subtotal,
            double tax,
            string? description = null,
            string? organizationIdForBranding = null,
            bool disableConfirmationEmail = false,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            var request = new ChargeOrganizationRequest
            {
                OrgIdToCharge = RequireOrganizationId(organizationIdToCharge, nameof(organizationIdToCharge)),
                Subtotal = subtotal,
                Tax = tax,
                DisableConfirmationEmail = disableConfirmationEmail
            };
            if (description != null) request.Description = description;
            if (organizationIdForBranding != null) request.OrgIdForBranding = organizationIdForBranding;
            var response = await client.ChargeOrganizationAsync(request, deadline: timeout.ToDeadline(),
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            logger.LogDebug("Charged organization {OrganizationId}: invoice {InvoiceId}", organizationIdToCharge,
                response.InvoiceId);
            return response.InvoiceId;
        }
    }
}
