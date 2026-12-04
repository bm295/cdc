using Cdc.Extensions;
using Cdc.Extensions.Application;
using CdcConsumer.Infrastructure.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.Text;
using Xunit;

namespace CdcConsumer.Tests;

public sealed class TransportAgnosticTests
{
    [Fact]
    public void CoreDoesNotRegisterKafkaWorker()
    {
        var services = new ServiceCollection();
        services.AddCdcCore();
        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetRequiredService<IChangeDispatcher>());
        Assert.Empty(provider.GetServices<IHostedService>());
    }

    [Theory]
    [InlineData(false, 204)]
    [InlineData(true, 503)]
    public async Task HttpAcknowledgesOnlySuccessfulDispatch(bool fail, int status)
    {
        var context = new DefaultHttpContext();
        var token = new string('a', 32);
        context.Request.Headers["Authorization"] = "Bearer " + token;
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("{}"));
        var dispatcher = new RecordingDispatcher(fail);
        var result = await HttpCdcIngress.ReceiveAsync(context, dispatcher, "customers", token);
        Assert.Equal(status, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        Assert.Equal("customers", dispatcher.Message!.Topic);
    }

    [Fact]
    public async Task UnauthorizedRequestDoesNotDispatch()
    {
        var dispatcher = new RecordingDispatcher(false);
        var result = await HttpCdcIngress.ReceiveAsync(new DefaultHttpContext(), dispatcher, "customers", new string('a', 32));
        Assert.Equal(401, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        Assert.Null(dispatcher.Message);
    }

    private sealed class RecordingDispatcher(bool fail) : IChangeDispatcher
    {
        public ConsumedMessage? Message { get; private set; }
        public Task DispatchAsync(ConsumedMessage message, CancellationToken cancellationToken)
        {
            Message = message;
            return fail ? Task.FromException(new IOException("Database unavailable")) : Task.CompletedTask;
        }
    }
}
