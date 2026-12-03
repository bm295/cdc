using Cdc.Extensions;
using CdcConsumer.Application.Customers;
using CdcConsumer.Infrastructure.ReplicaDb;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace CdcConsumer.Tests;

public sealed class CustomerChangeHandlerTests
{
    [Fact]
    public async Task HandleAsync_TruncateEvent_DelegatesToAtomicProjection()
    {
        var store = new RecordingReplicaCustomerStore();
        var handler = new CustomerChangeHandler(NullLogger<CustomerChangeHandler>.Instance, store);

        await handler.HandleAsync(
            new ChangeEvent<CustomerRecord>(
                new ChangeMetadata("mysql-server-1.inventory.customers", 0, 10, null),
                ChangeOperation.Truncate,
                null,
                null,
                new DebeziumSource { Database = "inventory", Table = "customers" },
                DateTimeOffset.FromUnixTimeMilliseconds(1710000001000))
            {
                SourcePosition = new CdcSourcePosition("mysql-bin", 1, 100, 0)
            },
            CancellationToken.None);

        Assert.Equal(1, store.ApplyCalls);
        Assert.Equal(ChangeOperation.Truncate, store.LastChange!.Operation);
        Assert.Equal(new CdcSourcePosition("mysql-bin", 1, 100, 0), store.LastChange.SourcePosition);
        Assert.Equal(0, store.TruncateCalls);
        Assert.Equal(0, store.UpsertCalls);
        Assert.Equal(0, store.DeleteCalls);
    }

    private sealed class RecordingReplicaCustomerStore : IReplicaCustomerStore
    {
        public int ApplyCalls { get; private set; }
        public ChangeEvent<CustomerRecord>? LastChange { get; private set; }

        public Task<bool> ApplyAsync(ChangeEvent<CustomerRecord> change, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ApplyCalls++;
            LastChange = change;
            return Task.FromResult(true);
        }

        public int DeleteCalls { get; private set; }
        public int TruncateCalls { get; private set; }
        public int UpsertCalls { get; private set; }

        public Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            DeleteCalls++;
            return Task.CompletedTask;
        }

        public Task TruncateAsync(CancellationToken cancellationToken)
        {
            TruncateCalls++;
            return Task.CompletedTask;
        }

        public Task UpsertAsync(CustomerRecord customer, CancellationToken cancellationToken)
        {
            UpsertCalls++;
            return Task.CompletedTask;
        }
    }
}
