using Cdc.Extensions;
using System.Globalization;
using CdcConsumer.Options;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace CdcConsumer.Infrastructure.ReplicaDb;

public sealed class MySqlReplicaCustomerStore : IReplicaCustomerStore
{
    private readonly string _connectionString;

    public MySqlReplicaCustomerStore(IOptions<ReplicaDbOptions> options)
    {
        _connectionString = options.Value.ConnectionString;
    }

    public async Task<bool> ApplyAsync(ChangeEvent<CustomerRecord> change, CancellationToken cancellationToken)
    {
        var position = change.SourcePosition ?? throw new InvalidDataException("Missing MySQL source position.");
        var truncate = change.Operation == ChangeOperation.Truncate;
        var delete = change.Operation == ChangeOperation.Delete;
        var customer = delete ? change.Before : change.After;
        if (!truncate && customer is null) throw new InvalidDataException("Missing customer payload.");
        if (!truncate && !delete && change.Operation is not (ChangeOperation.Create or ChangeOperation.Update or ChangeOperation.Read))
            throw new InvalidDataException("Unsupported projection operation.");
        var key = truncate ? "table" : customer!.Id.ToString(CultureInfo.InvariantCulture);
        await using var connection = new MySqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        async Task<CdcSourcePosition?> LockPosition(string entityKey)
        {
            await using var insert = new MySqlCommand("INSERT IGNORE INTO customers_projection_checkpoint (entity_key) VALUES (@key)", connection, transaction);
            insert.Parameters.AddWithValue("@key", entityKey);
            await insert.ExecuteNonQueryAsync(cancellationToken);
            await using var select = new MySqlCommand("SELECT binlog_prefix, file_number, log_offset, row_number FROM customers_projection_checkpoint WHERE entity_key=@key FOR UPDATE", connection, transaction);
            select.Parameters.AddWithValue("@key", entityKey);
            await using var reader = await select.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)) throw new InvalidDataException("Checkpoint missing.");
            return reader.IsDBNull(0) ? null : new CdcSourcePosition(reader.GetString(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3));
        }

        // Serialize table-wide operations with row operations, including first insert.
        var tablePosition = await LockPosition("table");
        var previous = truncate ? tablePosition : await LockPosition(key);
        if ((tablePosition != null && position.CompareTo(tablePosition) <= 0) ||
            (previous != null && position.CompareTo(previous) <= 0))
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }
        if (truncate)
        {
            // A late truncate must not delete newer rows. Reject for operator recovery.
            await using var check = new MySqlCommand("SELECT binlog_prefix, file_number, log_offset, row_number FROM customers_projection_checkpoint WHERE entity_key <> 'table' AND binlog_prefix IS NOT NULL", connection, transaction);
            await using var reader = await check.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                if (position.CompareTo(new CdcSourcePosition(reader.GetString(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3))) < 0)
                    throw new InvalidDataException("Late truncate requires reconciliation.");
        }
        var sql = truncate ? "DELETE FROM customers_replica" : delete ? "DELETE FROM customers_replica WHERE id=@id" :
            "INSERT INTO customers_replica (id, first_name, last_name, email) VALUES (@id,@firstName,@lastName,@email) ON DUPLICATE KEY UPDATE first_name=VALUES(first_name),last_name=VALUES(last_name),email=VALUES(email)";
        await using (var command = new MySqlCommand(sql, connection, transaction))
        {
            if (!truncate)
            {
                command.Parameters.AddWithValue("@id", customer!.Id);
                if (!delete)
                {
                    command.Parameters.AddWithValue("@firstName", customer.FirstName);
                    command.Parameters.AddWithValue("@lastName", customer.LastName);
                    command.Parameters.AddWithValue("@email", customer.Email);
                }
            }
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        await using (var checkpoint = new MySqlCommand("UPDATE customers_projection_checkpoint SET binlog_prefix=@prefix,file_number=@file,log_offset=@offset,row_number=@row WHERE entity_key=@key", connection, transaction))
        {
            checkpoint.Parameters.AddWithValue("@prefix", position.Prefix);
            checkpoint.Parameters.AddWithValue("@file", position.FileNumber);
            checkpoint.Parameters.AddWithValue("@offset", position.Offset);
            checkpoint.Parameters.AddWithValue("@row", position.Row);
            checkpoint.Parameters.AddWithValue("@key", key);
            await checkpoint.ExecuteNonQueryAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task UpsertAsync(CustomerRecord customer, CancellationToken cancellationToken)
    {
        await using var connection = new MySqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        const string sql = """
            INSERT INTO customers_replica (id, first_name, last_name, email)
            VALUES (@id, @firstName, @lastName, @email)
            ON DUPLICATE KEY UPDATE
                first_name = VALUES(first_name),
                last_name = VALUES(last_name),
                email = VALUES(email);
            """;

        await using var command = new MySqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", customer.Id);
        command.Parameters.AddWithValue("@firstName", customer.FirstName);
        command.Parameters.AddWithValue("@lastName", customer.LastName);
        command.Parameters.AddWithValue("@email", customer.Email);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var connection = new MySqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new MySqlCommand("DELETE FROM customers_replica WHERE id = @id;", connection);
        command.Parameters.AddWithValue("@id", id);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task TruncateAsync(CancellationToken cancellationToken)
    {
        await using var connection = new MySqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new MySqlCommand("TRUNCATE TABLE customers_replica;", connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
