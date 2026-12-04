using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cdc.Extensions;
using Cdc.Extensions.Application;
using Microsoft.AspNetCore.Http;

namespace CdcConsumer.Infrastructure.Http;

public static class HttpCdcIngress
{
    public static async Task<IResult> ReceiveAsync(HttpContext context, IChangeDispatcher dispatcher, string topic, string token)
    {
        var expected = Encoding.UTF8.GetBytes("Bearer " + token);
        var actual = Encoding.UTF8.GetBytes(context.Request.Headers.Authorization.ToString());
        if (!CryptographicOperations.FixedTimeEquals(expected, actual))
            return Results.Unauthorized();
        var ct = context.RequestAborted;
        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: ct);
        }
        catch (JsonException)
        {
            return Results.BadRequest();
        }
        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return Results.BadRequest();
            // Synthetic transport coordinates are diagnostic only. SourcePosition controls projection ordering.
            var message = new ConsumedMessage(topic, -1, -1, null, document.RootElement.GetRawText());
            try
            {
                await dispatcher.DispatchAsync(message, ct);
                return Results.NoContent();
            }
            catch (InvalidDataException)
            {
                return Results.BadRequest();
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                // Never acknowledge a failed projection. The sender owns retry and dead-letter policy.
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            }
        }
    }
}
