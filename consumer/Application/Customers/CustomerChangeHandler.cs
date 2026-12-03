using Cdc.Extensions;
using Cdc.Extensions.Application;
using CdcConsumer.Infrastructure.ReplicaDb;
using Microsoft.Extensions.Logging;

namespace CdcConsumer.Application.Customers;

public sealed class CustomerChangeHandler(ILogger<CustomerChangeHandler> logger, IReplicaCustomerStore replicaStore) : IChangeHandler<CustomerRecord>
{
    public async Task HandleAsync(ChangeEvent<CustomerRecord> changeEvent, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var applied = await replicaStore.ApplyAsync(changeEvent, cancellationToken);
        logger.LogInformation("Projection {Outcome} for {Operation} at {Topic}[{Partition}]@{Offset}.",
            applied ? "applied" : "duplicate-or-stale", changeEvent.Operation,
            changeEvent.Metadata.Topic, changeEvent.Metadata.Partition, changeEvent.Metadata.Offset);
    }
}
