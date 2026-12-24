using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PocketPay.Application;
using PocketPay.Domain;
using PocketPay.Infrastructure;
using Testcontainers.MsSql;

namespace PocketPay.IntegrationTests;

public sealed class PaymentApi : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MsSqlContainer sqlServer =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2025-latest").Build();

    public Task InitializeAsync() => sqlServer.StartAsync();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var connection = new SqlConnectionStringBuilder(sqlServer.GetConnectionString())
        {
            InitialCatalog = "PocketPayTest"
        };
        builder.UseSetting("ConnectionStrings:PocketPay", connection.ConnectionString);
    }

    Task IAsyncLifetime.DisposeAsync() => DisposeAsync().AsTask();

    public override async ValueTask DisposeAsync()
    {
        try
        {
            await base.DisposeAsync();
        }
        finally
        {
            await sqlServer.DisposeAsync();
        }
    }
}

public sealed class PaymentApiTests(PaymentApi api) : IClassFixture<PaymentApi>, IDisposable
{
    private readonly HttpClient client = api.CreateClient();

    public void Dispose() => client.Dispose();

    private async Task<Guid> Create(decimal initialBalance, bool isVip = false)
    {
        var result = await client.PostAsJsonAsync("/api/wallets", new { initialBalance, isVip });
        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        var wallet = await result.Content.ReadFromJsonAsync<BalanceResponse>();
        Assert.Equal(initialBalance, wallet!.Balance);
        return wallet.Id;
    }

    private record BalanceResponse(Guid Id, decimal Balance);

    private async Task<decimal> Balance(Guid id) =>
        (await client.GetFromJsonAsync<BalanceResponse>($"/api/wallets/{id}/balance"))!.Balance;

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task QuoteAndTransferUseSameFee(bool vip, decimal fee)
    {
        var source = await Create(110, vip);
        var destination = await Create(5);
        var request = new TransferRequest(source, destination, 100);

        var preview = await client.PostAsJsonAsync("/api/transfer-fees", request);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var quote = await preview.Content.ReadFromJsonAsync<TransferQuote>();
        Assert.Equal(100 + fee, quote!.TotalAmount);
        Assert.Equal(110, await Balance(source));
        Assert.Equal(5, await Balance(destination));
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentDb>();
        Assert.False(await db.Transfers.AnyAsync(t => t.SourceWalletId == source));

        var result = await client.PostAsJsonAsync("/api/transfers", request);
        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        Assert.Equal(10 - fee, await Balance(source));
        Assert.Equal(105, await Balance(destination));
        var saved = await db.Transfers.SingleAsync(t => t.SourceWalletId == source);
        Assert.Equal(fee, saved.Fee);
        Assert.Equal(destination, saved.DestinationWalletId);
    }

    [Fact]
    public async Task BatchQuotesPreserveRequestOrderAndBalances()
    {
        var source = await Create(1000);
        var firstDestination = await Create(5);
        var secondDestination = await Create(10);
        TransferRequest[] requests =
        [
            new(source, firstDestination, 100),
            new(source, secondDestination, 200)
        ];

        using var result = await client.PostAsJsonAsync("/api/transfer-fees/batch", requests);

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var quotes = await result.Content.ReadFromJsonAsync<TransferQuote[]>();
        Assert.Equal(new[] { new TransferQuote(100, 1), new TransferQuote(200, 2) }, quotes);
        Assert.Equal(1000, await Balance(source));
        Assert.Equal(5, await Balance(firstDestination));
        Assert.Equal(10, await Balance(secondDestination));
    }

    [Fact]
    public async Task FailedTransferDoesNotChangeBalances()
    {
        var source = await Create(100);
        var destination = await Create(0);
        var result = await client.PostAsJsonAsync("/api/transfers", new TransferRequest(source, destination, 100));
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(100, await Balance(source));
        Assert.Equal(0, await Balance(destination));
    }

    [Fact]
    public async Task NegativeInitialBalanceReturnsBadRequest()
    {
        using var result = await client.PostAsJsonAsync("/api/wallets", new { initialBalance = -1 });
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }

    [Fact]
    public async Task SelfTransferReturnsBadRequestAndPreservesBalance()
    {
        var wallet = await Create(100);
        using var result = await client.PostAsJsonAsync("/api/transfers", new TransferRequest(wallet, wallet, 10));
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(100, await Balance(wallet));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(0.001)]
    public async Task InvalidTransferAmountReturnsBadRequest(decimal amount)
    {
        var source = await Create(100);
        var destination = await Create(0);
        using var result = await client.PostAsJsonAsync("/api/transfers", new TransferRequest(source, destination, amount));
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
    }

    [Fact]
    public async Task UnknownWalletReturnsNotFound()
    {
        var result = await client.GetAsync($"/api/wallets/{Guid.NewGuid()}/balance");
        Assert.Equal(HttpStatusCode.NotFound, result.StatusCode);
    }

    [Fact]
    public async Task StaleTransferRollsBackAllChanges()
    {
        var source = await Create(101);
        var destination = await Create(0);
        using var scope = api.Services.CreateScope();
        var payments = scope.ServiceProvider.GetRequiredService<Payments>();
        var request = new TransferRequest(source, destination, 100);
        await payments.QuoteAsync(request, default);
        var first = await client.PostAsJsonAsync("/api/transfers", request);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        await Assert.ThrowsAsync<BalanceChangedException>(() => payments.TransferAsync(request, default));
        Assert.Equal(0, await Balance(source));
        Assert.Equal(100, await Balance(destination));
    }
}
