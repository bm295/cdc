using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using CdcConsumer.Infrastructure.Http;
using Microsoft.Extensions.Configuration;
using Cdc.Extensions;
using Cdc.Extensions.Options;
using CdcConsumer;
using CdcConsumer.Application.Customers;
using CdcConsumer.Infrastructure.ReplicaDb;
using CdcConsumer.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var mode = Environment.GetEnvironmentVariable("CDC_TRANSPORT") ?? "kafka";
if (mode.Equals("http", StringComparison.OrdinalIgnoreCase))
{
    var web = WebApplication.CreateBuilder(args);
    var token = Environment.GetEnvironmentVariable("CDC_HTTP_TOKEN");
    if (string.IsNullOrWhiteSpace(token) || token.Length < 32)
        throw new InvalidOperationException("CDC_HTTP_TOKEN must contain at least 32 characters.");
    var topic = Environment.GetEnvironmentVariable("TOPIC")
        ?? web.Configuration["Kafka:Topic"] ?? "mysql-server-1.inventory.customers";
    web.Services.AddCdcCore().Subscribe<CustomerRecord, CustomerChangeHandler>(topic);
    ConfigureReplica(web.Services, web.Configuration);
    web.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 1024 * 1024);
    var app = web.Build();
    app.MapPost("/cdc/events", (HttpContext context, Cdc.Extensions.Application.IChangeDispatcher dispatcher) =>
        HttpCdcIngress.ReceiveAsync(context, dispatcher, topic, token));
    await app.RunAsync();
    return;
}
if (!mode.Equals("kafka", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("CDC_TRANSPORT must be kafka or http.");

var builder = Host.CreateApplicationBuilder(args);

// Keep the demo's existing Kafka configuration and legacy environment variables.
builder.Services.AddCdc(builder.Configuration.GetSection("Kafka"))
    .Subscribe<CustomerRecord, CustomerChangeHandler>(
        Environment.GetEnvironmentVariable("TOPIC")
        ?? builder.Configuration["Kafka:Topic"]
        ?? "mysql-server-1.inventory.customers");
builder.Services.PostConfigure<KafkaOptions>(options =>
{
    options.BootstrapServers = Environment.GetEnvironmentVariable("KAFKA_BOOTSTRAP_SERVERS") ?? options.BootstrapServers;
    options.GroupId = Environment.GetEnvironmentVariable("GROUP_ID") ?? options.GroupId;
    options.DeadLetterTopic = Environment.GetEnvironmentVariable("DLQ_TOPIC") ?? options.DeadLetterTopic;
});
ConfigureReplica(builder.Services, builder.Configuration);
await builder.Build().RunAsync();

static void ConfigureReplica(IServiceCollection services, IConfiguration configuration)
{
    services.AddOptions<ReplicaDbOptions>()
    .Bind(configuration.GetSection(ReplicaDbOptions.SectionName))
    .Validate(options => { options.Validate(); return true; })
    .ValidateOnStart();
    services.AddScoped<IReplicaCustomerStore, MySqlReplicaCustomerStore>();
}
