namespace CdcConsumer.Infrastructure.ReplicaDb;

public interface IReplicaCustomerStore
{
    Task<bool> ApplyAsync(Cdc.Extensions.ChangeEvent<CustomerRecord> change, CancellationToken cancellationToken);
    Task UpsertAsync(CustomerRecord customer, CancellationToken cancellationToken);
    Task DeleteAsync(int id, CancellationToken cancellationToken);
    Task TruncateAsync(CancellationToken cancellationToken);
}
