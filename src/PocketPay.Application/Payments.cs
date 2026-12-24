using PocketPay.Domain;

namespace PocketPay.Application;

public interface IPaymentStore
{
    Task<Wallet?> FindAsync(Guid id, CancellationToken ct);
    void Add(Wallet wallet);
    void Add(Transfer transfer);
    Task SaveAsync(CancellationToken ct);
}

public sealed class WalletNotFoundException : Exception;
public sealed class BalanceChangedException(Exception cause)
    : Exception("Wallet changed during transfer. Retry with the current balance.", cause);

public sealed record TransferRequest(Guid SourceWalletId, Guid DestinationWalletId, decimal Amount);

public sealed class Payments(IPaymentStore store)
{
    private const int MaximumFeeQuotesPerBatch = 20;

    public async Task<Wallet> CreateAsync(decimal balance, bool isVip, CancellationToken ct)
    {
        var wallet = new Wallet(balance, isVip);
        store.Add(wallet);
        await store.SaveAsync(ct);
        return wallet;
    }

    public async Task<Wallet> GetAsync(Guid id, CancellationToken ct) =>
        await store.FindAsync(id, ct) ?? throw new WalletNotFoundException();

    public async Task<TransferQuote> QuoteAsync(TransferRequest request, CancellationToken ct)
    {
        var source = await GetAsync(request.SourceWalletId, ct);
        var destination = await GetAsync(request.DestinationWalletId, ct);
        return source.Quote(destination, request.Amount);
    }

    public async Task<IReadOnlyList<TransferQuote>> QuoteBatchAsync(
        IReadOnlyList<TransferRequest> requests, CancellationToken ct)
    {
        if (requests.Count == 0)
            throw new PaymentException("Provide at least one transfer to quote.");

        if (requests.Count > MaximumFeeQuotesPerBatch)
            throw new PaymentException($"Quote at most {MaximumFeeQuotesPerBatch} transfers at a time.");

        if (requests.Any(request => request is null))
            throw new PaymentException("Every item in a fee quote batch must be a transfer request.");

        var sourceId = requests[0].SourceWalletId;
        if (sourceId == Guid.Empty)
            throw new PaymentException("Provide a source wallet ID for the batch.");

        if (requests.Any(request => request.SourceWalletId != sourceId))
            throw new PaymentException("All transfers in a fee quote batch must use the same source wallet.");

        if (requests.Any(request => request.DestinationWalletId == Guid.Empty))
            throw new PaymentException("Provide a destination wallet ID for every transfer.");

        var source = await GetAsync(sourceId, ct);
        var quotes = new List<TransferQuote>(requests.Count);
        foreach (var request in requests)
        {
            var destination = await GetAsync(request.DestinationWalletId, ct);
            quotes.Add(source.Quote(destination, request.Amount));
        }

        return quotes;
    }

    public async Task<Transfer> TransferAsync(TransferRequest request, CancellationToken ct)
    {
        var source = await GetAsync(request.SourceWalletId, ct);
        var destination = await GetAsync(request.DestinationWalletId, ct);
        var transfer = source.TransferTo(destination, request.Amount);
        store.Add(transfer);
        await store.SaveAsync(ct);
        return transfer;
    }
}
